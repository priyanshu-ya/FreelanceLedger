using System.Reflection;
using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Domain.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Identity;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FreelanceLedger.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant, TimeProvider clock, Actor actor)
    : DbContext(options)
{
    public const string TenantFilter = "Tenant";
    public const string SoftDeleteFilter = "SoftDelete";

    /// <summary>Empty when no tenant is bound, which matches no rows.</summary>
    public Guid CurrentTenantId => tenant.TenantId ?? Guid.Empty;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();
    public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Milestone> Milestones => Set<Milestone>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLineItem> InvoiceLineItems => Set<InvoiceLineItem>();
    public DbSet<InvoiceShareLink> InvoiceShareLinks => Set<InvoiceShareLink>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentVersion> PaymentVersions => Set<PaymentVersion>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ConfirmationToken> ConfirmationTokens => Set<ConfirmationToken>();
    public DbSet<PaymentConfirmation> PaymentConfirmations => Set<PaymentConfirmation>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(18, 2);
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        ModelMapping.Apply(model);

        // The filters reference CurrentTenantId on this instance, so EF re-reads it for every query.
        foreach (var type in model.Model.GetEntityTypes().Select(e => e.ClrType).ToList())
        {
            if (typeof(ITenantOwned).IsAssignableFrom(type)) Invoke(nameof(AddTenantFilter), type, model);
            if (typeof(ISoftDeletable).IsAssignableFrom(type)) Invoke(nameof(AddSoftDeleteFilter), type, model);
        }
        model.Entity<Tenant>().HasQueryFilter(TenantFilter, t => t.Id == CurrentTenantId);
    }

    private void Invoke(string method, Type type, ModelBuilder model) =>
        typeof(AppDbContext).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(type).Invoke(this, [model]);

    private void AddTenantFilter<T>(ModelBuilder model) where T : class, ITenantOwned =>
        model.Entity<T>().HasQueryFilter(TenantFilter, e => e.TenantId == CurrentTenantId);

    private void AddSoftDeleteFilter<T>(ModelBuilder model) where T : class, ISoftDeletable =>
        model.Entity<T>().HasQueryFilter(SoftDeleteFilter, e => e.DeletedAt == null);

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync, which writes the audit log.");

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        ApplyRules();
        var changes = AuditTrail.Capture(ChangeTracker);
        if (changes.Count == 0) return await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);

        // The change and its audit entries are written together or not at all.
        await using var own = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(ct) : null;
        await this.LockLedgerAsync(ct);
        await AppendAsync(changes, ct);
        var written = await base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
        if (own is not null) await own.CommitAsync(ct);
        return written;
    }

    private async Task AppendAsync(IReadOnlyList<AuditDraft> changes, CancellationToken ct)
    {
        var last = await AuditEntries.AsNoTracking().OrderByDescending(e => e.Sequence)
            .Select(e => new { e.Sequence, e.Hash }).FirstOrDefaultAsync(ct);
        var sequence = last?.Sequence ?? 0;
        var previous = last?.Hash ?? AuditTrail.Genesis;
        var now = clock.GetUtcNow();
        now = new DateTimeOffset(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, now.Offset); // database precision

        foreach (var change in changes)
        {
            var entry = new AuditEntry
            {
                TenantId = CurrentTenantId,
                Sequence = ++sequence,
                OccurredAt = now,
                ActorType = actor.Type,
                ActorId = actor.Id,
                Action = change.Action,
                EntityType = change.EntityType,
                EntityId = change.EntityId,
                Before = change.Before,
                After = change.After,
                Ip = actor.Ip,
                UserAgent = actor.UserAgent,
                PreviousHash = previous,
                Hash = "",
            };
            entry.Hash = previous = AuditTrail.Hash(entry);
            AuditEntries.Add(entry);
        }
    }

    private void ApplyRules()
    {
        var now = clock.GetUtcNow();
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Unchanged or EntityState.Detached) continue;
            GuardTenant(entry);
            GuardImmutability(entry);

            if (entry.State == EntityState.Deleted && entry.Entity is ISoftDeletable soft)
            {
                entry.State = EntityState.Modified;
                soft.DeletedAt = now;
            }

            if (entry.Entity is ITimestamped stamped)
            {
                if (entry.State == EntityState.Added) stamped.CreatedAt = now;
                stamped.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Added && entry.Entity is PaymentVersion version)
            {
                version.CreatedAt = now;
            }
        }
    }

    private void GuardTenant(EntityEntry entry)
    {
        if (entry.Entity is Tenant t)
        {
            if (tenant.TenantId != t.Id) throw new TenantViolationException("Cannot write another tenant's account.");
            return;
        }
        if (entry.Entity is not ITenantOwned owned) return;

        var current = tenant.TenantId ?? throw new TenantViolationException("No tenant is bound to this scope.");
        var property = entry.Property(nameof(ITenantOwned.TenantId));
        if (entry.State == EntityState.Added && owned.TenantId == Guid.Empty)
        {
            property.CurrentValue = current;
            return;
        }
        if (owned.TenantId != current || (entry.State != EntityState.Added && (Guid)property.OriginalValue! != current))
            throw new TenantViolationException($"Cross-tenant write to {entry.Metadata.ClrType.Name} was blocked.");
    }

    private static void GuardImmutability(EntityEntry entry)
    {
        if (entry.Entity is IAppendOnly && entry.State != EntityState.Added)
            throw new DomainException($"{entry.Metadata.ClrType.Name} records cannot be changed or deleted.");
        if (entry.Entity is IUndeletable && entry.State == EntityState.Deleted)
            throw new DomainException($"{entry.Metadata.ClrType.Name} records cannot be deleted. Void them instead.");
    }
}
