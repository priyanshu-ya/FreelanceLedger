using FluentValidation;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Infrastructure.Invoices;

namespace FreelanceLedger.Api.Features.Invoices;

public sealed record VoidRequest(string Reason);

public sealed record InvoiceSummary(
    Guid Id, string? Number, Guid ClientId, string ClientName, DateOnly IssueDate, DateOnly DueDate,
    decimal Total, decimal Paid, decimal Balance, InvoiceStatus Status);

public sealed record LineDto(string Description, decimal Quantity, decimal Rate, decimal Amount);

public sealed record InvoiceDto(
    Guid Id, string? Number, Guid ClientId, string ClientName, Guid? ProjectId, Guid? MilestoneId,
    DateOnly IssueDate, DateOnly DueDate, InvoiceStatus Status, decimal Subtotal, string? TaxLabel, decimal? TaxRate,
    decimal TaxAmount, decimal Total, decimal Paid, decimal Balance, string? Notes, string? VoidReason,
    DateTimeOffset? FinalisedAt, bool HasShareLink, IReadOnlyList<LineDto> Lines);

public sealed record ShareLinkDto(string Token, DateTimeOffset ExpiresAt);

/// <summary>What anyone holding a share link may see. No internal ids.</summary>
public sealed record SharedInvoiceDto(
    string Number, SellerSnapshot Seller, string ClientName, DateOnly IssueDate, DateOnly DueDate,
    InvoiceStatus Status, decimal Subtotal, string? TaxLabel, decimal? TaxRate, decimal TaxAmount,
    decimal Total, decimal Paid, decimal Balance, string? Notes, IReadOnlyList<LineDto> Lines);

public sealed class InvoiceDraftValidator : AbstractValidator<InvoiceDraft>
{
    public InvoiceDraftValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty().WithMessage("Choose a client.");
        RuleFor(x => x.IssueDate).BusinessDate();
        RuleFor(x => x.DueDate).BusinessDate()
            .GreaterThanOrEqualTo(x => x.IssueDate).WithMessage("The due date cannot be before the issue date.");
        RuleFor(x => x.TaxRate).InclusiveBetween(0, 100).PrecisionScale(5, 2, true);
        RuleFor(x => x.TaxLabel).NotEmpty().When(x => x.TaxRate is > 0).WithMessage("Name the tax, for example GST.");
        RuleFor(x => x.TaxLabel).MaximumLength(50);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Add at least one line.")
            .Must(l => l is null || l.Count <= 100).WithMessage("An invoice can have at most 100 lines.");
        RuleForEach(x => x.Lines).NotNull().SetValidator(new LineValidator());
    }

    private sealed class LineValidator : AbstractValidator<LineDraft>
    {
        public LineValidator()
        {
            RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
            RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(999_999).PrecisionScale(10, 2, true);
            RuleFor(x => x.Rate).Amount();
        }
    }
}

public sealed class VoidRequestValidator : AbstractValidator<VoidRequest>
{
    public VoidRequestValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500).WithMessage("Say why (up to 500 characters).");
}
