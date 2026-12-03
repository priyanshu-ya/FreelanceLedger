using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Audit;

public enum ActorType { User, Client, System }

public class AuditEntry : ITenantOwned, IAppendOnly
{
    public long Id { get; set; }
    public Guid TenantId { get; set; }
    public long Sequence { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public ActorType ActorType { get; set; }
    public Guid? ActorId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public Guid EntityId { get; set; }
    public string? Before { get; set; }
    public string? After { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public required string PreviousHash { get; set; }
    public required string Hash { get; set; }
}
