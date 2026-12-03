namespace FreelanceLedger.Domain.Common;

/// <summary>Indian financial year: 1 April to 31 March.</summary>
public readonly record struct FinancialYear(int StartYear)
{
    public string Label => $"{StartYear}-{(StartYear + 1) % 100:00}";
    public DateOnly Start => new(StartYear, 4, 1);
    public DateOnly End => new(StartYear + 1, 3, 31);

    public static FinancialYear Of(DateOnly date) => new(date.Month >= 4 ? date.Year : date.Year - 1);

    public static bool TryParse(string? label, out FinancialYear year)
    {
        year = default;
        if (label is not { Length: 7 } || label[4] != '-') return false;
        if (!int.TryParse(label.AsSpan(0, 4), out var start) || start is < 2000 or > 2999) return false;
        var candidate = new FinancialYear(start);
        if (candidate.Label != label) return false;
        year = candidate;
        return true;
    }

    public override string ToString() => Label;
}
