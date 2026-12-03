using FreelanceLedger.Domain.Audit;

namespace FreelanceLedger.Infrastructure.Auditing;

/// <summary>Who is making the current change, for the audit log.</summary>
public sealed class Actor
{
    public ActorType Type { get; set; } = ActorType.System;
    public Guid? Id { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
}
