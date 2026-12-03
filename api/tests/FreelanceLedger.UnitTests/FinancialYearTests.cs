using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.UnitTests;

public class FinancialYearTests
{
    [Theory]
    [InlineData("2026-04-01", "2026-27")]
    [InlineData("2027-03-31", "2026-27")]
    [InlineData("2027-04-01", "2027-28")]
    [InlineData("2099-12-31", "2099-00")]
    public void Year_runs_from_april_to_march(string date, string label) =>
        Assert.Equal(label, FinancialYear.Of(DateOnly.Parse(date)).Label);

    [Theory]
    [InlineData("2026-27", true)]
    [InlineData("2026-28", false)]
    [InlineData("26-27", false)]
    [InlineData(null, false)]
    public void Only_well_formed_labels_parse(string? label, bool valid) =>
        Assert.Equal(valid, FinancialYear.TryParse(label, out _));

    [Fact]
    public void Today_is_the_indian_calendar_date()
    {
        // 31 March, 19:00 UTC is already 1 April in India.
        var clock = new FixedClock(new DateTimeOffset(2027, 3, 31, 19, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2027, 4, 1), IndiaTime.Today(clock));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
