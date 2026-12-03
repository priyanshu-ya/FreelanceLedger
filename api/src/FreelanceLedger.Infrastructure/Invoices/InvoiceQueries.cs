using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Infrastructure.Invoices;

public sealed class InvoiceWithPaid
{
    public required Invoice Invoice { get; init; }
    public decimal Paid { get; init; }
}

public static class InvoiceQueries
{
    /// <summary>Money counted against invoices: the current version of each payment that is not void, plus TDS.</summary>
    public static IQueryable<InvoiceWithPaid> WithPaid(this IQueryable<Invoice> invoices, AppDbContext db) =>
        invoices.Select(i => new InvoiceWithPaid
        {
            Invoice = i,
            Paid = db.PaymentVersions
                .Where(v => v.InvoiceId == i.Id && db.Payments.Any(p =>
                    p.Id == v.PaymentId && p.VoidedAt == null && p.CurrentVersionNo == v.VersionNo))
                .Sum(v => (decimal?)(v.Amount + v.TdsAmount)) ?? 0m,
        });

    public static async Task<decimal> PaidAsync(AppDbContext db, Guid invoiceId, CancellationToken ct) =>
        await db.Invoices.Where(i => i.Id == invoiceId).WithPaid(db).Select(x => x.Paid).SingleOrDefaultAsync(ct);

    /// <summary>Issued invoices with something still to be paid.</summary>
    public static IQueryable<InvoiceWithPaid> Open(this IQueryable<InvoiceWithPaid> rows) =>
        rows.Where(x => x.Invoice.State == InvoiceState.Sent && x.Paid < x.Invoice.Total);

    /// <summary>Open and not yet late, whether or not part of it has been paid.</summary>
    public static IQueryable<InvoiceWithPaid> Pending(this IQueryable<InvoiceWithPaid> rows, DateOnly today) =>
        rows.Open().Where(x => x.Invoice.DueDate >= today);

    public static IQueryable<InvoiceWithPaid> WithStatus(this IQueryable<InvoiceWithPaid> rows, InvoiceStatus status, DateOnly today) =>
        status switch
        {
            InvoiceStatus.Draft => rows.Where(x => x.Invoice.State == InvoiceState.Draft),
            InvoiceStatus.Void => rows.Where(x => x.Invoice.State == InvoiceState.Void),
            InvoiceStatus.Paid => rows.Where(x => x.Invoice.State == InvoiceState.Sent && x.Paid >= x.Invoice.Total),
            InvoiceStatus.Overdue => rows.Open().Where(x => x.Invoice.DueDate < today),
            InvoiceStatus.Partial => rows.Where(x =>
                x.Invoice.State == InvoiceState.Sent && x.Paid > 0 && x.Paid < x.Invoice.Total && x.Invoice.DueDate >= today),
            _ => rows.Where(x => x.Invoice.State == InvoiceState.Sent && x.Paid == 0 && x.Invoice.DueDate >= today),
        };
}
