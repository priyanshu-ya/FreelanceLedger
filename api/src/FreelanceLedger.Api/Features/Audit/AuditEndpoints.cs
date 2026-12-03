using FreelanceLedger.Api.Common;
using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Infrastructure.Auditing;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Audit;

public sealed record AuditDto(
    long Sequence, DateTimeOffset OccurredAt, ActorType ActorType, string Action, string EntityType, Guid EntityId,
    string? Before, string? After, string? Ip, string Hash);

public static class AuditEndpoints
{
    public static void MapAudit(this IEndpointRouteBuilder api)
    {
        var audit = api.MapGroup("/audit").WithTags("Audit");

        audit.MapGet("", (string? entityType, Guid? entityId, int? page, int? pageSize, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.AuditEntries.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(entityType)) query = query.Where(e => e.EntityType == entityType);
            if (entityId is not null) query = query.Where(e => e.EntityId == entityId);
            return query.OrderByDescending(e => e.Sequence)
                .Select(e => new AuditDto(e.Sequence, e.OccurredAt, e.ActorType, e.Action, e.EntityType, e.EntityId,
                    e.Before, e.After, e.Ip, e.Hash))
                .ToPageAsync(page, pageSize, ct);
        });

        audit.MapGet("/verify", (AppDbContext db, CancellationToken ct) => AuditVerification.VerifyAsync(db.AuditEntries, ct));
    }
}
