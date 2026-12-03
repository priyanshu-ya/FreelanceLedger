namespace FreelanceLedger.Domain.Common;

/// <summary>INR amounts, always two decimals, halves rounded away from zero.</summary>
public static class Money
{
    public const decimal Max = 999_999_999_999.99m;

    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
