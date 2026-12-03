using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Identity;

/// <summary>One business account. Every business record belongs to exactly one tenant.</summary>
public class Tenant : Entity, ITimestamped
{
    public string? BusinessName { get; set; }
    public string? Address { get; set; }
    public string? Pan { get; set; }
    public string? Gstin { get; set; }
    public string? UpiId { get; set; }
    public string? BankDetails { get; set; }
    public Guid? LogoFileId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class User : SoftDeletableEntity
{
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? DisplayName { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
}

public enum OtpChannel { Email, Sms }

/// <summary>Exists before anyone is signed in, so it has no tenant.</summary>
public class OtpChallenge : Entity
{
    public required string Identifier { get; set; }
    public OtpChannel Channel { get; set; }
    public required string CodeHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public string? Ip { get; set; }
}

public class RefreshToken : TenantEntity
{
    public Guid UserId { get; set; }
    public required string TokenHash { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public Guid? ReplacedById { get; set; }
}
