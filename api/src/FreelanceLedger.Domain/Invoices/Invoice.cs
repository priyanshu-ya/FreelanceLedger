using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Invoices;

/// <summary>Stored lifecycle. Partial, paid and overdue are derived from payments.</summary>
public enum InvoiceState { Draft, Sent, Void }

public class Invoice : SoftDeletableEntity
{
    public Guid ClientId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? MilestoneId { get; set; }
    public string? Number { get; set; }
    public string? FinancialYear { get; set; }
    public int? Sequence { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly DueDate { get; set; }
    public InvoiceState State { get; set; }
    public decimal Subtotal { get; set; }
    public string? TaxLabel { get; set; }
    public decimal? TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Total { get; set; }
    public string? Notes { get; set; }
    public string? SellerSnapshot { get; set; }
    public string? ClientSnapshot { get; set; }
    public DateTimeOffset? FinalisedAt { get; set; }
    public DateTimeOffset? VoidedAt { get; set; }
    public string? VoidReason { get; set; }
    public List<InvoiceLineItem> LineItems { get; set; } = [];
}

public class InvoiceLineItem : SoftDeletableEntity
{
    public Guid InvoiceId { get; set; }
    public required string Description { get; set; }
    public decimal Quantity { get; set; }
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public int Position { get; set; }
}

public class InvoiceShareLink : TenantEntity
{
    public Guid InvoiceId { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset? LastViewedAt { get; set; }
}

public enum SequenceKind { Invoice, Receipt }

public class NumberSequence : ITenantOwned
{
    public Guid TenantId { get; set; }
    public SequenceKind Kind { get; set; }
    public required string FinancialYear { get; set; }
    public int LastValue { get; set; }
}
