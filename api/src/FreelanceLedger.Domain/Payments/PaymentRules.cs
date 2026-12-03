using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Payments;

/// <summary>
/// Section 269ST of the Income-tax Act, 1961 restricts receiving Rs 2,00,000 or more in cash from one person
/// in a day, in a single transaction, or for one event. This warns; it does not block or give tax advice.
/// </summary>
public static class CashLimit
{
    public const decimal Threshold = 200_000m;

    public static IReadOnlyList<string> Warnings(PaymentMode mode, decimal sameDay, decimal sameWork)
    {
        if (mode != PaymentMode.Cash) return [];
        var warnings = new List<string>();
        if (sameDay >= Threshold)
            warnings.Add("Cash from this client on this date is Rs 2,00,000 or more.");
        if (sameWork >= Threshold)
            warnings.Add("Cash against this invoice or milestone is Rs 2,00,000 or more.");
        if (warnings.Count > 0)
            warnings.Add("Receiving this much in cash can attract a penalty equal to the amount (section 269ST). Check with a CA.");
        return warnings;
    }
}

public static class PaymentRules
{
    /// <summary>Money plus tax deducted by the client may not exceed what is still owed.</summary>
    public static void RequireWithin(decimal amount, decimal tds, decimal open, string what)
    {
        if (amount + tds > open)
            throw new DomainException(open <= 0
                ? $"This {what} is already fully paid."
                : $"That is more than the open amount on this {what} (Rs {open:0.00}).");
    }
}
