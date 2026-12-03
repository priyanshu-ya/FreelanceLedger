using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Reports;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Dashboard;

public sealed record MonthReceived(string Month, decimal Received, decimal Confirmed);

public sealed record Owed(int Count, decimal Amount);

/// <param name="Pending">Open balances on issued invoices that are not yet past their due date.</param>
public sealed record DashboardDto(MonthReceived ThisMonth, Owed Pending, Owed Overdue, IReadOnlyList<MonthReceived> Months);

public static class DashboardEndpoints
{
    public const int MonthsShown = 6;

    public static void MapDashboard(this IEndpointRouteBuilder api)
    {
        api.MapGet("/dashboard", async (AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var today = IndiaTime.Today(clock);
            var first = ReportPeriod.Month(today).From.AddMonths(1 - MonthsShown);
            var last = ReportPeriod.Month(today).To;
            var received = await db.Current().AsNoTracking()
                .Where(x => x.Payment.VoidedAt == null && x.Version.PaidOn >= first && x.Version.PaidOn <= last)
                .Select(x => new
                {
                    x.Version.PaidOn,
                    x.Version.Amount,
                    Confirmed = db.PaymentConfirmations.Any(c => c.PaymentVersionId == x.Version.Id),
                })
                .ToListAsync(ct);

            var months = Enumerable.Range(0, MonthsShown).Select(offset =>
            {
                var month = ReportPeriod.Month(first.AddMonths(offset));
                var rows = received.Where(r => r.PaidOn >= month.From && r.PaidOn <= month.To).ToList();
                return new MonthReceived(month.Key, rows.Sum(r => r.Amount), rows.Where(r => r.Confirmed).Sum(r => r.Amount));
            }).ToList();

            var invoices = db.Invoices.AsNoTracking().WithPaid(db);
            async Task<Owed> SumAsync(IQueryable<InvoiceWithPaid> rows)
            {
                var balances = await rows.Select(x => x.Invoice.Total - x.Paid).ToListAsync(ct);
                return new(balances.Count, balances.Sum());
            }

            return new DashboardDto(months[^1],
                await SumAsync(invoices.Pending(today)),
                await SumAsync(invoices.WithStatus(InvoiceStatus.Overdue, today)),
                months);
        }).WithTags("Dashboard");
    }
}
