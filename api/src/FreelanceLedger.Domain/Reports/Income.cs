using System.Globalization;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;

namespace FreelanceLedger.Domain.Reports;

/// <summary>A calendar month or an Indian financial year.</summary>
public sealed record ReportPeriod(string Key, string Title, DateOnly From, DateOnly To)
{
    public static ReportPeriod Month(DateOnly anyDay)
    {
        var first = new DateOnly(anyDay.Year, anyDay.Month, 1);
        return new(first.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            first.ToString("MMMM yyyy", CultureInfo.InvariantCulture), first, first.AddMonths(1).AddDays(-1));
    }

    public static ReportPeriod Year(FinancialYear year) => new(year.Label, "Financial year " + year.Label, year.Start, year.End);

    public static ReportPeriod Parse(string? month, string? fy)
    {
        var hasMonth = !string.IsNullOrWhiteSpace(month);
        if (hasMonth == !string.IsNullOrWhiteSpace(fy)) throw new DomainException("Choose either a month or a financial year.");
        if (!hasMonth)
            return FinancialYear.TryParse(fy, out var year) ? Year(year) : throw new DomainException("A financial year looks like 2026-27.");
        return DateOnly.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
               && day.Year is >= 2000 and <= 2100
            ? Month(day)
            : throw new DomainException("A month looks like 2026-11.");
    }

    public IEnumerable<ReportPeriod> Months()
    {
        for (var month = From; month <= To; month = month.AddMonths(1)) yield return Month(month);
    }
}

/// <summary>One payment that counts, in its current version.</summary>
public sealed record IncomeRow(
    DateOnly PaidOn, string ReceiptNumber, int Revision, string ClientName, PaymentMode Mode, string? Reference,
    string? For, decimal Amount, decimal TdsAmount, DateTimeOffset? ConfirmedAt);

public sealed record Totals(int Count, decimal Amount, decimal Tds, decimal Gross, int ConfirmedCount, decimal ConfirmedAmount)
{
    public static Totals Of(IEnumerable<IncomeRow> rows)
    {
        var list = rows.ToList();
        var confirmed = list.Where(r => r.ConfirmedAt is not null).ToList();
        var amount = list.Sum(r => r.Amount);
        var tds = list.Sum(r => r.TdsAmount);
        return new(list.Count, amount, tds, amount + tds, confirmed.Count, confirmed.Sum(r => r.Amount));
    }
}

public sealed record ModeTotals(PaymentMode Mode, Totals Totals);

public sealed record MonthTotals(string Month, string Title, Totals Totals);

/// <summary>Income on the date money was received. Voided payments are listed but never counted.</summary>
public sealed record IncomeStatement(
    ReportPeriod Period, Totals Totals, IReadOnlyList<ModeTotals> ByMode, IReadOnlyList<MonthTotals> ByMonth,
    IReadOnlyList<IncomeRow> Rows, IReadOnlyList<string> VoidedReceipts)
{
    public static IncomeStatement Build(ReportPeriod period, IEnumerable<IncomeRow> rows, IEnumerable<string> voidedReceipts)
    {
        var list = rows.Where(r => r.PaidOn >= period.From && r.PaidOn <= period.To)
            .OrderBy(r => r.PaidOn).ThenBy(r => r.ReceiptNumber, StringComparer.Ordinal).ToList();
        return new(period, Totals.Of(list),
            Enum.GetValues<PaymentMode>().Select(m => new ModeTotals(m, Totals.Of(list.Where(r => r.Mode == m)))).ToList(),
            period.Months().Select(m => new MonthTotals(m.Key, m.Title,
                Totals.Of(list.Where(r => r.PaidOn >= m.From && r.PaidOn <= m.To)))).ToList(),
            list, voidedReceipts.Order(StringComparer.Ordinal).ToList());
    }
}
