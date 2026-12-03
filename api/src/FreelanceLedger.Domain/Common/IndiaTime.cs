namespace FreelanceLedger.Domain.Common;

/// <summary>Timestamps are stored in UTC; business dates are calendar dates in India.</summary>
public static class IndiaTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");

    public static DateTimeOffset ToIndia(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Zone);

    public static DateOnly Today(TimeProvider clock) =>
        DateOnly.FromDateTime(ToIndia(clock.GetUtcNow()).DateTime);
}
