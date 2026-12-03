using FluentValidation;
using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Api.Common;

public static class Rules
{
    public static IRuleBuilderOptions<T, decimal> Amount<T>(this IRuleBuilder<T, decimal> rule) => rule
        .InclusiveBetween(0, Money.Max)
        .Must(v => decimal.Round(v, 2) == v).WithMessage("Use at most two decimal places.");

    public static IRuleBuilderOptions<T, DateOnly> BusinessDate<T>(this IRuleBuilder<T, DateOnly> rule) => rule
        .InclusiveBetween(new DateOnly(2000, 1, 1), new DateOnly(2100, 12, 31)).WithMessage("Enter a valid date.");

    /// <summary>Query string enums, spelled the way the JSON spells them (any case).</summary>
    public static T? Filter<T>(string? value) where T : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new DomainException($"'{value}' is not a known filter.");
    }

    public static string? Clean(this string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
