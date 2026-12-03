namespace FreelanceLedger.Infrastructure.Persistence;

public interface ITenantContext
{
    Guid? TenantId { get; }

    /// <summary>Binds the current scope to a tenant. It cannot be moved to another one afterwards.</summary>
    void Use(Guid tenantId);
}

public sealed class TenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }

    public void Use(Guid tenantId)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("Tenant id is empty.", nameof(tenantId));
        if (TenantId is { } current && current != tenantId)
            throw new TenantViolationException("This request is already bound to another tenant.");
        TenantId = tenantId;
    }
}

public sealed class TenantViolationException(string message) : InvalidOperationException(message);
