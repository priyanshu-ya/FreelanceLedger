using System.Text;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Reports;
using FreelanceLedger.Infrastructure.Documents;

namespace FreelanceLedger.UnitTests;

public class IncomeReportTests
{
    private static IncomeRow Row(string date, decimal amount, PaymentMode mode = PaymentMode.Cash, decimal tds = 0,
        bool confirmed = false, string client = "Studio Nine", string? reference = null) => new(
        DateOnly.Parse(date), "RCT/2026-27/001", 1, client, mode, reference, null, amount, tds,
        confirmed ? new DateTimeOffset(2026, 11, 30, 20, 0, 0, TimeSpan.Zero) : null);

    [Theory]
    [InlineData("2026-11", null, "2026-11-01", "2026-11-30")]
    [InlineData("2028-02", null, "2028-02-01", "2028-02-29")]
    [InlineData(null, "2026-27", "2026-04-01", "2027-03-31")]
    public void A_period_is_a_month_or_a_financial_year(string? month, string? fy, string from, string to)
    {
        var period = ReportPeriod.Parse(month, fy);
        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(to)), (period.From, period.To));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("2026-11", "2026-27")]
    [InlineData("2026-13", null)]
    [InlineData("november", null)]
    [InlineData(null, "2026-28")]
    public void Anything_else_is_refused(string? month, string? fy) =>
        Assert.Throws<DomainException>(() => ReportPeriod.Parse(month, fy));

    [Fact]
    public void A_year_statement_splits_by_mode_month_and_confirmation()
    {
        var statement = IncomeStatement.Build(ReportPeriod.Parse(null, "2026-27"),
        [
            Row("2026-03-31", 999), // previous year
            Row("2026-04-01", 100.10m, confirmed: true),
            Row("2026-04-30", 200.20m, PaymentMode.Upi, tds: 20),
            Row("2027-03-31", 300, PaymentMode.Upi, confirmed: true),
            Row("2027-04-01", 999), // next year
        ], []);

        Assert.Equal(new Totals(3, 600.30m, 20, 620.30m, 2, 400.10m), statement.Totals);
        Assert.Equal(4, statement.ByMode.Count);
        Assert.Equal(new Totals(2, 500.20m, 20, 520.20m, 1, 300), statement.ByMode.Single(m => m.Mode == PaymentMode.Upi).Totals);
        Assert.Equal(12, statement.ByMonth.Count);
        Assert.Equal(("2026-04", 300.30m), (statement.ByMonth[0].Month, statement.ByMonth[0].Totals.Amount));
        Assert.Equal(300m, statement.ByMonth[11].Totals.Amount);
        Assert.Equal(statement.Totals.Amount, statement.ByMonth.Sum(m => m.Totals.Amount));
    }

    [Fact]
    public void The_csv_quotes_text_and_never_hands_a_spreadsheet_a_formula()
    {
        var statement = IncomeStatement.Build(ReportPeriod.Parse("2026-11", null),
        [
            Row("2026-11-05", 1234.5m, client: "Rao, \"R\" & Co", reference: "=HYPERLINK(\"x\")", confirmed: true),
        ], []);

        var bytes = IncomeCsv.Render(statement);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        // 20:00 UTC on 30 November is already 1 December in India.
        Assert.Equal("2026-11-05,RCT/2026-27/001,1,\"Rao, \"\"R\"\" & Co\",Cash,\"'=HYPERLINK(\"\"x\"\")\",,1234.50,0.00,1234.50,Confirmed by client,2026-12-01 01:30", lines[1]);
    }

    [Theory]
    [InlineData("+91 98765", "'+91 98765")]
    [InlineData("-1", "'-1")]
    [InlineData("@cmd", "'@cmd")]
    [InlineData("\tx", "'\tx")]
    [InlineData("UTR 42", "UTR 42")]
    [InlineData(null, "")]
    public void Formula_starts_are_escaped(string? typed, string written) => Assert.Equal(written, IncomeCsv.Text(typed));
}
