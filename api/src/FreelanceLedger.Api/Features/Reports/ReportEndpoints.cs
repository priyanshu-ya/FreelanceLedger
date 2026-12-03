using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Reports;
using FreelanceLedger.Infrastructure.Documents;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Reports;

public static class ReportEndpoints
{
    public static void MapReports(this IEndpointRouteBuilder api)
    {
        api.MapGet("/reports/income", async (string? month, string? fy, string? format, HttpContext http,
            AppDbContext db, PaymentReader reader, TimeProvider clock, CancellationToken ct) =>
        {
            var period = ReportPeriod.Parse(month, fy);
            var statement = await BuildAsync(period, db, reader, ct);
            http.Response.Headers.CacheControl = "private, no-store";
            var file = "income-" + period.Key;
            switch (format?.ToLowerInvariant() ?? "json")
            {
                case "json": return Results.Ok(statement);
                case "csv": return Results.File(IncomeCsv.Render(statement), "text/csv; charset=utf-8", file + ".csv");
                case "pdf":
                    var model = new StatementPdfModel(statement, await SellerAsync(db, ct), clock.GetUtcNow(),
                        period.To >= IndiaTime.Today(clock));
                    return Results.File(IncomeStatementDocument.Render(model), "application/pdf", file + ".pdf");
                default: throw new DomainException("The format is json, pdf or csv.");
            }
        }).WithTags("Reports");
    }

    private static async Task<IncomeStatement> BuildAsync(ReportPeriod period, AppDbContext db, PaymentReader reader, CancellationToken ct)
    {
        // One query for payments and their receipts and confirmations, so the figures belong to one moment.
        var found = await (
            from x in db.Current().AsNoTracking()
            where x.Version.PaidOn >= period.From && x.Version.PaidOn <= period.To
            join r in db.Receipts on x.Payment.Id equals r.PaymentId
            select new
            {
                x.Version,
                x.Payment.VoidedAt,
                r.Number,
                r.ClientSnapshot,
                ConfirmedAt = db.PaymentConfirmations.Where(c => c.PaymentVersionId == x.Version.Id)
                    .Select(c => (DateTimeOffset?)c.ConfirmedAt).FirstOrDefault(),
            }).ToListAsync(ct);

        var live = found.Where(f => f.VoidedAt is null).ToList();
        var labels = await reader.LabelsAsync(live.Select(f => f.Version).ToList(), ct);
        var rows = live.Select(f => new IncomeRow(
            f.Version.PaidOn, f.Number, f.Version.VersionNo, InvoiceService.Read<ClientSnapshot>(f.ClientSnapshot).Name,
            f.Version.Mode, f.Version.Reference, labels[f.Version.Id], f.Version.Amount, f.Version.TdsAmount, f.ConfirmedAt));
        return IncomeStatement.Build(period, rows, found.Where(f => f.VoidedAt is not null).Select(f => f.Number));
    }

    private static async Task<SellerSnapshot> SellerAsync(AppDbContext db, CancellationToken ct)
    {
        var t = await db.Tenants.AsNoTracking().SingleAsync(ct);
        var owner = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).FirstAsync(ct);
        return new(t.BusinessName ?? owner.DisplayName ?? owner.Email ?? owner.Phone!, t.Address, t.Pan, t.Gstin,
            t.UpiId, t.BankDetails, owner.Email, owner.Phone);
    }
}
