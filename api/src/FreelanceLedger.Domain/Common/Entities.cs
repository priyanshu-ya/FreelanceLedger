namespace FreelanceLedger.Domain.Common;

public interface ITenantOwned
{
    Guid TenantId { get; set; }
}

public interface ISoftDeletable
{
    DateTimeOffset? DeletedAt { get; set; }
}

public interface ITimestamped
{
    DateTimeOffset CreatedAt { get; set; }
    DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Rows that may be inserted but never changed or removed.</summary>
public interface IAppendOnly;

/// <summary>Rows that may change but must never be removed.</summary>
public interface IUndeletable;

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
}

public abstract class TenantEntity : Entity, ITenantOwned, ITimestamped
{
    public Guid TenantId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public abstract class SoftDeletableEntity : TenantEntity, ISoftDeletable
{
    public DateTimeOffset? DeletedAt { get; set; }
}
