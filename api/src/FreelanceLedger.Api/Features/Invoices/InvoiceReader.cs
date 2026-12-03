using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Infrastructure.Documents;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Invoices;

public sealed class InvoiceReader(AppDbContext db, TimeProvider clock)
{
    public async Task<InvoiceWithPaid> LoadAsync(Guid id, CancellationToken ct)
    {
        var row = await db.Invoices.AsNoTracking().Where(i => i.Id == id).WithPaid(db).SingleOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Invoice");
        row.Invoice.LineItems = await db.InvoiceLineItems.AsNoTracking()
            .Where(l => l.InvoiceId == id).OrderBy(l => l.Position).ToListAsync(ct);
        return row;
    }

    public InvoiceStatus Status(InvoiceWithPaid row) => InvoiceRules.Status(
        row.Invoice.State, row.Invoice.Total, row.Paid, row.Invoice.DueDate, IndiaTime.Today(clock));

    public static decimal Balance(InvoiceWithPaid row) =>
        row.Invoice.State == InvoiceState.Void ? 0 : Math.Max(0, row.Invoice.Total - row.Paid);

    public static IReadOnlyList<LineDto> Lines(Invoice invoice) =>
        invoice.LineItems.OrderBy(l => l.Position).Select(l => new LineDto(l.Description, l.Quantity, l.Rate, l.Amount)).ToList();

    public async Task<InvoiceDto> ReadAsync(Guid id, CancellationToken ct)
    {
        var row = await LoadAsync(id, ct);
        var i = row.Invoice;
        var names = await ClientEndpoints.NamesAsync(db, [i.ClientId], ct);
        var now = clock.GetUtcNow();
        var shared = await db.InvoiceShareLinks.AnyAsync(l => l.InvoiceId == id && l.RevokedAt == null && l.ExpiresAt > now, ct);
        return new(i.Id, i.Number, i.ClientId, names[i.ClientId], i.ProjectId, i.MilestoneId, i.IssueDate, i.DueDate,
            Status(row), i.Subtotal, i.TaxLabel, i.TaxRate, i.TaxAmount, i.Total, row.Paid, Balance(row), i.Notes,
            i.VoidReason, i.FinalisedAt, shared, Lines(i));
    }

    /// <summary>Issued invoices use their frozen details; a draft previews the current ones.</summary>
    public async Task<InvoicePdfModel> PdfModelAsync(Guid id, CancellationToken ct)
    {
        var row = await LoadAsync(id, ct);
        var i = row.Invoice;
        SellerSnapshot seller;
        ClientSnapshot client;
        if (i.SellerSnapshot is not null && i.ClientSnapshot is not null)
        {
            seller = InvoiceService.Read<SellerSnapshot>(i.SellerSnapshot);
            client = InvoiceService.Read<ClientSnapshot>(i.ClientSnapshot);
        }
        else
        {
            var t = await db.Tenants.AsNoTracking().SingleAsync(ct);
            var owner = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).FirstAsync(ct);
            seller = new(t.BusinessName ?? owner.DisplayName ?? "Your name", t.Address, t.Pan, t.Gstin, t.UpiId,
                t.BankDetails, owner.Email, owner.Phone);
            var names = await ClientEndpoints.NamesAsync(db, [i.ClientId], ct);
            client = new(names[i.ClientId], null, null);
        }
        return new(i, seller, client, row.Paid, Status(row));
    }

    public static IResult Pdf(InvoicePdfModel model)
    {
        var name = model.Invoice.Number?.Replace('/', '-') ?? "draft";
        return Results.File(InvoiceDocument.Render(model), "application/pdf", $"invoice-{name}.pdf");
    }
}
