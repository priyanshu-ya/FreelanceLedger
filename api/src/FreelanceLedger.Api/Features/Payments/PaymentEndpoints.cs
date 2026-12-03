using System.Security.Claims;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Documents;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Payments;

public static class PaymentEndpoints
{
    public static void MapPayments(this IEndpointRouteBuilder api)
    {
        var payments = api.MapGroup("/payments").WithTags("Payments");

        payments.MapGet("", async (Guid? clientId, Guid? invoiceId, DateOnly? from, DateOnly? to, int? page, int? pageSize,
            AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Current().AsNoTracking();
            if (clientId is not null) query = query.Where(x => x.Payment.ClientId == clientId);
            if (invoiceId is not null) query = query.Where(x => x.Version.InvoiceId == invoiceId);
            if (from is not null) query = query.Where(x => x.Version.PaidOn >= from);
            if (to is not null) query = query.Where(x => x.Version.PaidOn <= to);
            var result = await query.OrderByDescending(x => x.Version.PaidOn).ThenByDescending(x => x.Payment.CreatedAt)
                .ToPageAsync(page, pageSize, ct);

            var ids = result.Items.Select(x => x.Payment.Id).ToList();
            var versionIds = result.Items.Select(x => x.Version.Id).ToList();
            var receipts = await db.Receipts.Where(r => ids.Contains(r.PaymentId)).ToDictionaryAsync(r => r.PaymentId, r => r.Number, ct);
            var confirmed = (await db.PaymentConfirmations.Where(c => versionIds.Contains(c.PaymentVersionId))
                .Select(c => c.PaymentVersionId).ToListAsync(ct)).ToHashSet();
            var names = await ClientEndpoints.NamesAsync(db, result.Items.Select(x => x.Payment.ClientId), ct);
            var invoiceIds = result.Items.Select(x => x.Version.InvoiceId).OfType<Guid>().ToList();
            var numbers = await db.Invoices.Where(i => invoiceIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number, ct);

            return new Page<PaymentSummary>(result.Items.Select(x => new PaymentSummary(
                    x.Payment.Id, receipts[x.Payment.Id], x.Payment.ClientId, names[x.Payment.ClientId], x.Version.Amount,
                    x.Version.TdsAmount, x.Version.PaidOn, x.Version.Mode,
                    x.Version.InvoiceId is { } i ? numbers.GetValueOrDefault(i) : null,
                    PaymentReader.State(x.Payment.VoidedAt, confirmed.Contains(x.Version.Id)))).ToList(),
                result.Total, result.PageNumber, result.PageSize);
        });

        payments.MapGet("/targets", (Guid clientId, PaymentReader reader, CancellationToken ct) => reader.TargetsAsync(clientId, ct));

        payments.MapGet("/{id:guid}", (Guid id, PaymentReader reader, CancellationToken ct) => reader.ReadAsync(id, ct));

        payments.MapPost("", async (NewPayment body, ClaimsPrincipal user, PaymentService service, PaymentReader reader, CancellationToken ct) =>
        {
            var (payment, created) = await service.CreateAsync(body, user.UserId(), ct);
            var dto = await reader.ReadAsync(payment.Id, ct);
            return created ? Results.Created($"/api/v1/payments/{payment.Id}", dto) : Results.Ok(dto);
        }).Validate<NewPayment>();

        payments.MapPost("/{id:guid}/versions", async (Guid id, PaymentEdit body, ClaimsPrincipal user, PaymentService service,
            PaymentReader reader, CancellationToken ct) =>
        {
            await service.EditAsync(id, body, user.UserId(), ct);
            return await reader.ReadAsync(id, ct);
        }).Validate<PaymentEdit>();

        payments.MapPost("/{id:guid}/void", async (Guid id, VoidPayment body, ClaimsPrincipal user, PaymentService service,
            PaymentReader reader, CancellationToken ct) =>
        {
            await service.VoidAsync(id, body.Reason, user.UserId(), ct);
            return await reader.ReadAsync(id, ct);
        }).Validate<VoidPayment>();

        payments.MapGet("/{id:guid}/receipt/pdf", async (Guid id, PaymentReader reader, CancellationToken ct) =>
        {
            var model = await reader.ReceiptAsync(id, ct);
            return Results.File(ReceiptDocument.Render(model), "application/pdf", $"receipt-{model.Number.Replace('/', '-')}.pdf");
        });

        payments.MapPost("/{id:guid}/confirmation-link", async (Guid id, PaymentService service, AppDbContext db,
            TimeProvider clock, IConfiguration config, CancellationToken ct) =>
        {
            var token = Secrets.NewToken();
            var expires = clock.GetUtcNow().AddDays(config.GetValue("Confirmation:ExpiryDays", 7));
            await service.LockedAsync(async () =>
            {
                var row = await db.Current().AsNoTracking().FirstOrDefaultAsync(x => x.Payment.Id == id, ct)
                          ?? throw new NotFoundException("Payment");
                if (row.Payment.VoidedAt is not null) throw new DomainException("This payment is void.");
                if (await db.PaymentConfirmations.AnyAsync(c => c.PaymentVersionId == row.Version.Id, ct))
                    throw new DomainException("Your client has already confirmed this payment.");

                // Only the newest link works.
                var open = await db.ConfirmationTokens
                    .Where(t => t.PaymentVersionId == row.Version.Id && t.UsedAt == null && t.RevokedAt == null)
                    .ToListAsync(ct);
                foreach (var old in open) old.RevokedAt = clock.GetUtcNow();
                db.ConfirmationTokens.Add(new ConfirmationToken
                {
                    PaymentVersionId = row.Version.Id,
                    TokenHash = Secrets.Hash(token),
                    Purpose = TokenPurpose.PaymentConfirmation,
                    ExpiresAt = expires,
                });
                return await db.SaveChangesAsync(ct);
            }, ct);
            return new ConfirmationLinkDto(token, expires);
        });
    }
}
