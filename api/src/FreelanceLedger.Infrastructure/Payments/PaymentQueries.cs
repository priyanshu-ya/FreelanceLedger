using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Infrastructure.Payments;

public sealed class CurrentPayment
{
    public required Payment Payment { get; init; }
    public required PaymentVersion Version { get; init; }
}

public static class PaymentQueries
{
    /// <summary>Each payment with the version that currently counts. Includes voided payments.</summary>
    public static IQueryable<CurrentPayment> Current(this AppDbContext db) =>
        from p in db.Payments
        join v in db.PaymentVersions on new { Id = p.Id, No = p.CurrentVersionNo } equals new { Id = v.PaymentId, No = v.VersionNo }
        select new CurrentPayment { Payment = p, Version = v };

    /// <summary>Money (plus TDS) already counted against an invoice or milestone by other live payments.</summary>
    public static async Task<decimal> SettledAsync(AppDbContext db, Guid? invoiceId, Guid? milestoneId, Guid? except, CancellationToken ct)
    {
        var live = db.Current().Where(x => x.Payment.VoidedAt == null && x.Payment.Id != except);
        live = invoiceId is not null
            ? live.Where(x => x.Version.InvoiceId == invoiceId)
            : live.Where(x => x.Version.MilestoneId == milestoneId);
        return await live.SumAsync(x => (decimal?)(x.Version.Amount + x.Version.TdsAmount), ct) ?? 0m;
    }

    /// <summary>The issued invoice that covers a milestone, if there is one.</summary>
    public static Task<Invoice?> MilestoneInvoiceAsync(AppDbContext db, Guid milestoneId, CancellationToken ct) =>
        db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.MilestoneId == milestoneId && i.State == InvoiceState.Sent, ct);
}
