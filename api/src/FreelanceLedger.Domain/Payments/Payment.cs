using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Payments;

public enum PaymentMode { Cash, Upi, Bank, Cheque }

/// <summary>The identity of a payment. Its facts live in append-only versions.</summary>
public class Payment : TenantEntity, IUndeletable
{
    public Guid ClientId { get; set; }
    public Guid ClientRequestId { get; set; }
    public int CurrentVersionNo { get; set; }
    public DateTimeOffset? VoidedAt { get; set; }
    public Guid? VoidedBy { get; set; }
    public string? VoidReason { get; set; }
    public List<PaymentVersion> Versions { get; set; } = [];
}

public class PaymentVersion : Entity, ITenantOwned, IAppendOnly
{
    public Guid TenantId { get; set; }
    public Guid PaymentId { get; set; }
    public int VersionNo { get; set; }
    public decimal Amount { get; set; }
    public decimal TdsAmount { get; set; }
    public DateOnly PaidOn { get; set; }
    public PaymentMode Mode { get; set; }
    public string? Reference { get; set; }
    public Guid? InvoiceId { get; set; }
    public Guid? MilestoneId { get; set; }
    public string? Notes { get; set; }
    public Guid? ProofFileId { get; set; }
    public string? EditReason { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class StoredFile : SoftDeletableEntity
{
    public required string StorageKey { get; set; }
    public required string OriginalName { get; set; }
    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    public required string Sha256 { get; set; }
}

public class Receipt : Entity, ITenantOwned, IAppendOnly
{
    public Guid TenantId { get; set; }
    public Guid PaymentId { get; set; }
    public required string Number { get; set; }
    public required string FinancialYear { get; set; }
    public int Sequence { get; set; }
    public DateTimeOffset IssuedAt { get; set; }
    public required string VerifyCode { get; set; }
    /// <summary>Who the receipt is from and to, as they were when it was issued.</summary>
    public required string SellerSnapshot { get; set; }
    public required string ClientSnapshot { get; set; }
}

public enum TokenPurpose { PaymentConfirmation }

public class ConfirmationToken : TenantEntity
{
    public Guid PaymentVersionId { get; set; }
    public required string TokenHash { get; set; }
    public TokenPurpose Purpose { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public class PaymentConfirmation : Entity, ITenantOwned, IAppendOnly
{
    public Guid TenantId { get; set; }
    public Guid PaymentVersionId { get; set; }
    public Guid TokenId { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}
