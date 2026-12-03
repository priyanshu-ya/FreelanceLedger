using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Domain.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Identity;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace FreelanceLedger.Infrastructure.Auditing;

public sealed record AuditDraft(string Action, string EntityType, Guid EntityId, string? Before, string? After);

public static class AuditTrail
{
    public static readonly string Genesis = new('0', 64);

    private static readonly Dictionary<Type, string> Audited = new()
    {
        [typeof(Tenant)] = "account",
        [typeof(User)] = "user",
        [typeof(Client)] = "client",
        [typeof(Project)] = "project",
        [typeof(Milestone)] = "milestone",
        [typeof(Invoice)] = "invoice",
        [typeof(InvoiceLineItem)] = "invoice_line",
        [typeof(InvoiceShareLink)] = "invoice_share_link",
        [typeof(Payment)] = "payment",
        [typeof(PaymentVersion)] = "payment_version",
        [typeof(Receipt)] = "receipt",
        [typeof(StoredFile)] = "file",
        [typeof(ConfirmationToken)] = "confirmation_link",
        [typeof(PaymentConfirmation)] = "confirmation",
    };

    /// <summary>Secrets and bookkeeping that would add noise without meaning.</summary>
    private static readonly HashSet<string> Omitted = ["TokenHash", "VerifyCode", "TenantId", "CreatedAt", "UpdatedAt"];

    public static List<AuditDraft> Capture(ChangeTracker tracker)
    {
        var drafts = new List<AuditDraft>();
        foreach (var entry in tracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            if (!Audited.TryGetValue(entry.Metadata.ClrType, out var type)) continue;
            // Opening a shared invoice only stamps "last viewed".
            if (entry.Entity is InvoiceShareLink && entry.State == EntityState.Modified) continue;

            var added = entry.State == EntityState.Added;
            var properties = entry.Properties
                .Where(p => !Omitted.Contains(p.Metadata.Name) && (added || p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)))
                .OrderBy(p => p.Metadata.Name, StringComparer.Ordinal)
                .ToList();
            if (properties.Count == 0) continue;

            drafts.Add(new AuditDraft(
                $"{type}.{Verb(entry)}", type, ((Entity)entry.Entity).Id,
                added ? null : Serialise(properties, p => p.OriginalValue),
                Serialise(properties, p => p.CurrentValue)));
        }
        return drafts;
    }

    private static string Verb(EntityEntry entry)
    {
        if (entry.State == EntityState.Added) return "created";
        if (entry.Entity is ISoftDeletable { DeletedAt: not null } && entry.Property(nameof(ISoftDeletable.DeletedAt)).IsModified)
            return "deleted";
        if (entry.Entity is Payment { VoidedAt: not null }) return "voided";
        if (entry.Entity is Invoice invoice && entry.Property(nameof(Invoice.State)).IsModified)
        {
            if (invoice.State == InvoiceState.Sent) return "finalised";
            if (invoice.State == InvoiceState.Void) return "voided";
        }
        return "updated";
    }

    private static string Serialise(IEnumerable<PropertyEntry> properties, Func<PropertyEntry, object?> value) =>
        JsonSerializer.Serialize(properties.ToDictionary(
            p => JsonNamingPolicy.CamelCase.ConvertName(p.Metadata.Name),
            p => value(p) is Enum e ? e.ToString() : value(p)));

    /// <summary>Each entry's hash covers its content and the previous hash, so no entry can change unnoticed.</summary>
    public static string Hash(AuditEntry e) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(new object?[]
        {
            e.TenantId, e.Sequence, e.OccurredAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ"),
            e.ActorType.ToString(), e.ActorId, e.Action, e.EntityType, e.EntityId, e.Before, e.After,
            e.Ip, e.UserAgent, e.PreviousHash,
        }))));
}

public sealed record ChainCheck(bool Intact, long Entries, long? BrokenAt);

public static class AuditVerification
{
    public static async Task<ChainCheck> VerifyAsync(IQueryable<AuditEntry> entries, CancellationToken ct)
    {
        var previous = AuditTrail.Genesis;
        long count = 0;
        await foreach (var entry in entries.AsNoTracking().OrderBy(e => e.Sequence).AsAsyncEnumerable().WithCancellation(ct))
        {
            count++;
            if (entry.Sequence != count || entry.PreviousHash != previous || entry.Hash != AuditTrail.Hash(entry))
                return new(false, count, entry.Sequence);
            previous = entry.Hash;
        }
        return new(true, count, null);
    }
}
