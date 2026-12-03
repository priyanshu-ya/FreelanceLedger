using FreelanceLedger.Api.Common;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Api.Middleware;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Invoices;

public static class InvoiceEndpoints
{
    private static readonly TimeSpan ShareLifetime = TimeSpan.FromDays(90);

    public static void MapInvoices(this IEndpointRouteBuilder api)
    {
        var invoices = api.MapGroup("/invoices").WithTags("Invoices");

        invoices.MapGet("", async (Guid? clientId, Guid? projectId, string? status, int? page, int? pageSize,
            AppDbContext db, InvoiceReader reader, TimeProvider clock, CancellationToken ct) =>
        {
            var query = db.Invoices.AsNoTracking();
            if (clientId is not null) query = query.Where(i => i.ClientId == clientId);
            if (projectId is not null) query = query.Where(i => i.ProjectId == projectId);
            var rows = query.OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.CreatedAt).WithPaid(db);
            // "pending" is not a status of its own: it covers sent and partly paid invoices that are not late.
            if (string.Equals(status, "pending", StringComparison.OrdinalIgnoreCase)) rows = rows.Pending(IndiaTime.Today(clock));
            else if (Rules.Filter<InvoiceStatus>(status) is { } wanted) rows = rows.WithStatus(wanted, IndiaTime.Today(clock));
            var result = await rows.ToPageAsync(page, pageSize, ct);
            var names = await ClientEndpoints.NamesAsync(db, result.Items.Select(r => r.Invoice.ClientId), ct);
            return new Page<InvoiceSummary>(result.Items.Select(r => new InvoiceSummary(
                    r.Invoice.Id, r.Invoice.Number, r.Invoice.ClientId, names[r.Invoice.ClientId], r.Invoice.IssueDate,
                    r.Invoice.DueDate, r.Invoice.Total, r.Paid, InvoiceReader.Balance(r), reader.Status(r))).ToList(),
                result.Total, result.PageNumber, result.PageSize);
        });

        invoices.MapGet("/{id:guid}", (Guid id, InvoiceReader reader, CancellationToken ct) => reader.ReadAsync(id, ct));

        invoices.MapPost("", async (InvoiceDraft body, InvoiceService service, InvoiceReader reader, CancellationToken ct) =>
        {
            var invoice = await service.CreateAsync(body, ct);
            return Results.Created($"/api/v1/invoices/{invoice.Id}", await reader.ReadAsync(invoice.Id, ct));
        }).Validate<InvoiceDraft>();

        invoices.MapPut("/{id:guid}", async (Guid id, InvoiceDraft body, InvoiceService service, InvoiceReader reader, CancellationToken ct) =>
        {
            await service.UpdateAsync(id, body, ct);
            return await reader.ReadAsync(id, ct);
        }).Validate<InvoiceDraft>();

        invoices.MapDelete("/{id:guid}", async (Guid id, InvoiceService service, CancellationToken ct) =>
        {
            await service.DeleteAsync(id, ct);
            return Results.NoContent();
        });

        invoices.MapPost("/{id:guid}/finalise", async (Guid id, InvoiceService service, InvoiceReader reader, CancellationToken ct) =>
        {
            await service.FinaliseAsync(id, ct);
            return await reader.ReadAsync(id, ct);
        });

        invoices.MapPost("/{id:guid}/void", async (Guid id, VoidRequest body, InvoiceService service, InvoiceReader reader, CancellationToken ct) =>
        {
            await service.VoidAsync(id, body.Reason, ct);
            return await reader.ReadAsync(id, ct);
        }).Validate<VoidRequest>();

        invoices.MapPost("/{id:guid}/duplicate", async (Guid id, InvoiceService service, InvoiceReader reader, CancellationToken ct) =>
        {
            var copy = await service.DuplicateAsync(id, ct);
            return Results.Created($"/api/v1/invoices/{copy.Id}", await reader.ReadAsync(copy.Id, ct));
        });

        invoices.MapGet("/{id:guid}/pdf", async (Guid id, InvoiceReader reader, CancellationToken ct) =>
            InvoiceReader.Pdf(await reader.PdfModelAsync(id, ct)));

        // Only the hash is stored, so creating a link replaces any earlier one.
        invoices.MapPost("/{id:guid}/share-link", async (Guid id, InvoiceService service, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var token = Secrets.NewToken();
            var now = clock.GetUtcNow();
            await service.LockedAsync(id, async invoice =>
            {
                if (invoice.State != InvoiceState.Sent) throw new DomainException("Issue the invoice before sharing it.");
                await RevokeAsync(db, id, now, ct);
                db.InvoiceShareLinks.Add(new InvoiceShareLink
                {
                    InvoiceId = id, TokenHash = Secrets.Hash(token), ExpiresAt = now + ShareLifetime,
                });
                return invoice;
            }, ct);
            return new ShareLinkDto(token, now + ShareLifetime);
        });

        invoices.MapDelete("/{id:guid}/share-link", async (Guid id, InvoiceReader reader, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            await reader.LoadAsync(id, ct);
            await RevokeAsync(db, id, clock.GetUtcNow(), ct);
            return Results.NoContent();
        });

        var shared = api.MapGroup("/public/invoices").WithTags("Public")
            .AllowAnonymous().RequireRateLimiting(RateLimits.Public);

        shared.MapGet("/{token}", async (string token, HttpContext http, AppDbContext db, ITenantContext tenant,
            InvoiceReader reader, TimeProvider clock, CancellationToken ct) =>
        {
            var model = await OpenAsync(token, db, tenant, reader, clock, ct);
            var i = model.Invoice;
            NoStore(http);
            return new SharedInvoiceDto(i.Number!, model.Seller, model.Client.Name, i.IssueDate, i.DueDate, model.Status,
                i.Subtotal, i.TaxLabel, i.TaxRate, i.TaxAmount, i.Total, model.Paid,
                model.Status == InvoiceStatus.Void ? 0 : Math.Max(0, i.Total - model.Paid), i.Notes, InvoiceReader.Lines(i));
        });

        shared.MapGet("/{token}/pdf", async (string token, HttpContext http, AppDbContext db, ITenantContext tenant,
            InvoiceReader reader, TimeProvider clock, CancellationToken ct) =>
        {
            var model = await OpenAsync(token, db, tenant, reader, clock, ct);
            NoStore(http);
            return InvoiceReader.Pdf(model);
        });
    }

    private static void NoStore(HttpContext http) => http.Response.Headers.CacheControl = "no-store";

    private static Task<int> RevokeAsync(AppDbContext db, Guid invoiceId, DateTimeOffset now, CancellationToken ct) =>
        db.InvoiceShareLinks.Where(l => l.InvoiceId == invoiceId && l.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.RevokedAt, now), ct);

    private static async Task<Infrastructure.Documents.InvoicePdfModel> OpenAsync(
        string token, AppDbContext db, ITenantContext tenant, InvoiceReader reader, TimeProvider clock, CancellationToken ct)
    {
        var hash = Secrets.Hash(token);
        var now = clock.GetUtcNow();
        var link = await db.InvoiceShareLinks.IgnoreQueryFilters([AppDbContext.TenantFilter])
            .FirstOrDefaultAsync(l => l.TokenHash == hash && l.RevokedAt == null && l.ExpiresAt > now, ct)
            ?? throw new NotFoundException("This link");
        tenant.Use(link.TenantId);
        var model = await reader.PdfModelAsync(link.InvoiceId, ct);
        link.LastViewedAt = now;
        await db.SaveChangesAsync(ct);
        return model;
    }
}
