using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Api.Middleware;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Public;

/// <summary>What the client is asked to confirm. No notes, photos or internal ids.</summary>
public sealed record ConfirmationView(
    string ReceiptNumber, string SellerName, string ClientName, decimal Amount, decimal TdsAmount, DateOnly PaidOn,
    PaymentMode Mode, string? For, DateTimeOffset? ConfirmedAt);

public sealed record VerificationView(
    string ReceiptNumber, int Revision, string SellerName, string ClientName, decimal Amount, decimal TdsAmount,
    DateOnly PaidOn, PaymentMode Mode, bool IsVoid, DateTimeOffset? VoidedAt, DateTimeOffset? ConfirmedAt);

public static class PublicReceiptEndpoints
{
    private const string Unusable = "This link";

    public static void MapPublicReceipts(this IEndpointRouteBuilder api)
    {
        var open = api.MapGroup("/public").WithTags("Public").AllowAnonymous().RequireRateLimiting(RateLimits.Public)
            .AddEndpointFilter(async (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            });

        // Reading never confirms anything, so link previews in chat apps are harmless.
        open.MapGet("/confirmations/{token}", async (string token, AppDbContext db, ITenantContext tenant,
            PaymentReader reader, TimeProvider clock, CancellationToken ct) =>
        {
            var link = await ResolveAsync(token, db, tenant, ct);
            return await ViewAsync(await CheckAsync(link, db, clock, ct), db, reader, ct);
        });

        open.MapPost("/confirmations/{token}/confirm", async (string token, HttpContext http, AppDbContext db,
            ITenantContext tenant, PaymentService service, PaymentReader reader, TimeProvider clock, CancellationToken ct) =>
        {
            var link = await ResolveAsync(token, db, tenant, ct);
            var row = await service.LockedAsync(async () =>
            {
                // Read again under the lock: the link may have just been used or the payment edited.
                var fresh = await db.ConfirmationTokens.SingleAsync(t => t.Id == link.Id, ct);
                var current = await CheckAsync(fresh, db, clock, ct);
                if (fresh.UsedAt is not null) throw new DomainException("This payment has already been confirmed.");

                var now = clock.GetUtcNow();
                fresh.UsedAt = now;
                var agent = http.Request.Headers.UserAgent.ToString();
                db.PaymentConfirmations.Add(new PaymentConfirmation
                {
                    PaymentVersionId = fresh.PaymentVersionId,
                    TokenId = fresh.Id,
                    ConfirmedAt = now,
                    Ip = http.Connection.RemoteIpAddress?.ToString(),
                    UserAgent = agent.Length > 500 ? agent[..500] : agent,
                });
                await db.SaveChangesAsync(ct);
                return current;
            }, ct);
            return await ViewAsync(row, db, reader, ct);
        });

        open.MapGet("/verify/{code}", async (string code, AppDbContext db, ITenantContext tenant, CancellationToken ct) =>
        {
            var receipt = await db.Receipts.IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking()
                .FirstOrDefaultAsync(r => r.VerifyCode == code, ct) ?? throw new NotFoundException("Receipt");
            tenant.Use(receipt.TenantId);
            var row = await db.Current().AsNoTracking().SingleAsync(x => x.Payment.Id == receipt.PaymentId, ct);
            var v = row.Version;
            return new VerificationView(receipt.Number, v.VersionNo,
                InvoiceService.Read<SellerSnapshot>(receipt.SellerSnapshot).Name,
                InvoiceService.Read<ClientSnapshot>(receipt.ClientSnapshot).Name,
                v.Amount, v.TdsAmount, v.PaidOn, v.Mode, row.Payment.VoidedAt is not null, row.Payment.VoidedAt,
                await ConfirmedAtAsync(db, v.Id, ct));
        });
    }

    private static async Task<ConfirmationToken> ResolveAsync(string token, AppDbContext db, ITenantContext tenant, CancellationToken ct)
    {
        var hash = Secrets.Hash(token);
        var link = await db.ConfirmationTokens.IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking()
                       .FirstOrDefaultAsync(t => t.TokenHash == hash && t.Purpose == TokenPurpose.PaymentConfirmation, ct)
                   ?? throw new NotFoundException(Unusable);
        tenant.Use(link.TenantId);
        return link;
    }

    /// <summary>A link is good while unrevoked, unexpired (or already used) and still about the current version.</summary>
    private static async Task<CurrentPayment> CheckAsync(ConfirmationToken link, AppDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (link.RevokedAt is not null || (link.UsedAt is null && link.ExpiresAt <= clock.GetUtcNow()))
            throw new NotFoundException(Unusable);
        return await db.Current().AsNoTracking()
                   .FirstOrDefaultAsync(x => x.Version.Id == link.PaymentVersionId && x.Payment.VoidedAt == null, ct)
               ?? throw new NotFoundException(Unusable);
    }

    private static Task<DateTimeOffset?> ConfirmedAtAsync(AppDbContext db, Guid versionId, CancellationToken ct) =>
        db.PaymentConfirmations.Where(c => c.PaymentVersionId == versionId)
            .Select(c => (DateTimeOffset?)c.ConfirmedAt).FirstOrDefaultAsync(ct);

    private static async Task<ConfirmationView> ViewAsync(CurrentPayment row, AppDbContext db, PaymentReader reader, CancellationToken ct)
    {
        var receipt = await db.Receipts.AsNoTracking().SingleAsync(r => r.PaymentId == row.Payment.Id, ct);
        var labels = await reader.LabelsAsync([row.Version], ct);
        var v = row.Version;
        return new(receipt.Number,
            InvoiceService.Read<SellerSnapshot>(receipt.SellerSnapshot).Name,
            InvoiceService.Read<ClientSnapshot>(receipt.ClientSnapshot).Name,
            v.Amount, v.TdsAmount, v.PaidOn, v.Mode, labels[v.Id], await ConfirmedAtAsync(db, v.Id, ct));
    }
}
