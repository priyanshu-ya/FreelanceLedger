using FluentValidation;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Payments;

namespace FreelanceLedger.Api.Features.Payments;

public enum PaymentState { Unconfirmed, Confirmed, Void }

public sealed record PaymentSummary(
    Guid Id, string ReceiptNumber, Guid ClientId, string ClientName, decimal Amount, decimal TdsAmount,
    DateOnly PaidOn, PaymentMode Mode, string? InvoiceNumber, PaymentState State);

public sealed record VersionDto(
    int VersionNo, decimal Amount, decimal TdsAmount, DateOnly PaidOn, PaymentMode Mode, string? Reference,
    Guid? InvoiceId, Guid? MilestoneId, string? For, string? Notes, Guid? ProofFileId, string? EditReason,
    DateTimeOffset CreatedAt, DateTimeOffset? ConfirmedAt);

public sealed record ConfirmationDto(DateTimeOffset ConfirmedAt, string? Ip, string? UserAgent);

public sealed record PaymentDto(
    Guid Id, string ReceiptNumber, Guid ClientId, string ClientName, string? ClientPhone, PaymentState State,
    DateTimeOffset? VoidedAt, string? VoidReason, VersionDto Current, ConfirmationDto? Confirmation,
    DateTimeOffset? LinkExpiresAt, IReadOnlyList<string> Warnings, IReadOnlyList<VersionDto> History);

/// <summary>Something a payment can be recorded against, with what is still open on it.</summary>
public sealed record PaymentTarget(Guid? InvoiceId, Guid? MilestoneId, string Label, decimal Open);

public sealed record VoidPayment(string Reason);

public sealed record ConfirmationLinkDto(string Token, DateTimeOffset ExpiresAt);

public abstract class PaymentFactsValidator<T> : AbstractValidator<T> where T : IPaymentFacts
{
    protected PaymentFactsValidator()
    {
        RuleFor(x => x.Amount).Amount().GreaterThan(0);
        RuleFor(x => x.TdsAmount).Amount();
        RuleFor(x => x.PaidOn).BusinessDate();
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.Reference).MaximumLength(100);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.MilestoneId).Null().When(x => x.InvoiceId is not null)
            .WithMessage("Choose an invoice or a milestone, not both.");
    }
}

public sealed class NewPaymentValidator : PaymentFactsValidator<NewPayment>
{
    public NewPaymentValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty().WithMessage("Choose a client.");
        RuleFor(x => x.ClientRequestId).NotEmpty();
    }
}

public sealed class PaymentEditValidator : PaymentFactsValidator<PaymentEdit>
{
    public PaymentEditValidator()
    {
        RuleFor(x => x.BaseVersion).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).WithMessage("Say what changed and why.");
    }
}

public sealed class VoidPaymentValidator : AbstractValidator<VoidPayment>
{
    public VoidPaymentValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).WithMessage("Say why (up to 500 characters).");
}
