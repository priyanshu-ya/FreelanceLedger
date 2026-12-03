using System.Security.Claims;
using System.Text;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Identity;
using FreelanceLedger.Infrastructure.Notifications;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FreelanceLedger.Infrastructure.Auth;

public sealed record Session(
    string AccessToken, DateTimeOffset AccessExpiresAt,
    string RefreshToken, DateTimeOffset RefreshExpiresAt,
    Guid UserId, Guid TenantId);

public sealed class AuthService(
    AppDbContext db, ITenantContext tenant, IOtpSender sender, TimeProvider clock, IOptions<AuthOptions> options)
{
    public const string TenantClaim = "tid";
    private const string InvalidCode = "That code is wrong or has expired. Request a new one.";

    /// <summary>Concurrent refreshes within this window are treated as a race, not as token theft.</summary>
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    private AuthOptions Options => options.Value;

    public async Task RequestCodeAsync(string input, string? ip, CancellationToken ct)
    {
        var id = LoginIdentifier.Parse(input);
        var demo = Options.DemoLogin.Length > 0 && LoginIdentifier.Parse(Options.DemoLogin).Value == id.Value;
        if (!demo && !sender.Supports(id.Channel))
            throw new DomainException("Codes by SMS are not available yet. Sign in with your email address.");

        var now = clock.GetUtcNow();
        var since = now.AddMinutes(-Options.OtpWindowMinutes);
        var recent = await db.OtpChallenges.CountAsync(c => c.Identifier == id.Value && c.CreatedAt > since, ct);
        if (recent >= Options.OtpMaxRequestsPerWindow)
            throw new TooManyRequestsException("Too many codes requested. Wait a few minutes and try again.");

        await db.OtpChallenges.Where(c => c.Identifier == id.Value && c.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAt, now), ct);

        var code = demo ? Options.DemoCode : Secrets.NewOtpCode();
        db.OtpChallenges.Add(new OtpChallenge
        {
            Identifier = id.Value,
            Channel = id.Channel,
            CodeHash = Secrets.KeyedHash(Options.SigningKey, id.Value + ":" + code),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(Options.OtpMinutes),
            Ip = ip,
        });
        await db.SaveChangesAsync(ct);
        if (!demo) await sender.SendAsync(id, code, TimeSpan.FromMinutes(Options.OtpMinutes), ct);
    }

    public async Task<Session> VerifyCodeAsync(string input, string code, CancellationToken ct)
    {
        var id = LoginIdentifier.Parse(input);
        var now = clock.GetUtcNow();
        var challenge = await db.OtpChallenges.AsNoTracking()
            .Where(c => c.Identifier == id.Value && c.ConsumedAt == null && c.ExpiresAt > now)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct) ?? throw new DomainException(InvalidCode);

        // Count the attempt in the database before checking it, so parallel guesses cannot exceed the limit.
        var counted = await db.OtpChallenges
            .Where(c => c.Id == challenge.Id && c.ConsumedAt == null && c.Attempts < Options.OtpMaxAttempts)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Attempts, c => c.Attempts + 1), ct);
        var hash = Secrets.KeyedHash(Options.SigningKey, id.Value + ":" + code);
        if (counted == 0 || !Secrets.Matches(challenge.CodeHash, hash)) throw new DomainException(InvalidCode);

        var consumed = await db.OtpChallenges.Where(c => c.Id == challenge.Id && c.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumedAt, now), ct);
        if (consumed == 0) throw new DomainException(InvalidCode);

        var users = db.Users.IgnoreQueryFilters([AppDbContext.TenantFilter, AppDbContext.SoftDeleteFilter]);
        var user = id.Channel == OtpChannel.Email
            ? await users.FirstOrDefaultAsync(u => u.Email == id.Value, ct)
            : await users.FirstOrDefaultAsync(u => u.Phone == id.Value, ct);

        if (user is null)
        {
            var account = new Tenant();
            tenant.Use(account.Id);
            db.Tenants.Add(account);
            user = new User
            {
                TenantId = account.Id,
                Email = id.Channel == OtpChannel.Email ? id.Value : null,
                Phone = id.Channel == OtpChannel.Sms ? id.Value : null,
            };
            db.Users.Add(user);
        }
        else
        {
            if (user.DeletedAt is not null) throw new DomainException("This account has been closed.");
            tenant.Use(user.TenantId);
        }
        user.LastLoginAt = now;

        var (session, _) = Issue(user);
        await db.SaveChangesAsync(ct);
        return session;
    }

    /// <summary>Exchanges a refresh token for a new session. Returns null if it cannot be used.</summary>
    public async Task<Session?> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var stored = await FindAsync(refreshToken, ct);
        var now = clock.GetUtcNow();
        if (stored is null || stored.ExpiresAt <= now) return null;
        tenant.Use(stored.TenantId);

        if (stored.RevokedAt is { } revokedAt)
        {
            // A rotated token coming back later means someone kept a copy: end every session.
            if (stored.ReplacedById is not null && now - revokedAt > ReuseGrace)
                await db.RefreshTokens.Where(t => t.UserId == stored.UserId && t.RevokedAt == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
            return null;
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId, ct);
        if (user is null) return null;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (session, replacement) = Issue(user);
        var rotated = await db.RefreshTokens.Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedById, replacement.Id), ct);
        if (rotated == 0) return null;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return session;
    }

    public async Task SignOutAsync(string refreshToken, CancellationToken ct)
    {
        var stored = await FindAsync(refreshToken, ct);
        if (stored is null) return;
        tenant.Use(stored.TenantId);
        var now = clock.GetUtcNow();
        await db.RefreshTokens.Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private Task<RefreshToken?> FindAsync(string refreshToken, CancellationToken ct)
    {
        var hash = Secrets.Hash(refreshToken);
        return db.RefreshTokens.IgnoreQueryFilters([AppDbContext.TenantFilter]).AsNoTracking()
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
    }

    private (Session, RefreshToken) Issue(User user)
    {
        var now = clock.GetUtcNow();
        var accessExpires = now.AddMinutes(Options.AccessTokenMinutes);
        var access = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Options.Issuer,
            Audience = Options.Issuer,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(TenantClaim, user.TenantId.ToString()),
            ]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = accessExpires.UtcDateTime,
            SigningCredentials = new SigningCredentials(SigningKey(Options), SecurityAlgorithms.HmacSha256),
        });

        var raw = Secrets.NewToken();
        var refresh = new RefreshToken
        {
            TenantId = user.TenantId,
            UserId = user.Id,
            TokenHash = Secrets.Hash(raw),
            ExpiresAt = now.AddDays(Options.RefreshTokenDays),
        };
        db.RefreshTokens.Add(refresh);
        return (new Session(access, accessExpires, raw, refresh.ExpiresAt, user.Id, user.TenantId), refresh);
    }

    public static SymmetricSecurityKey SigningKey(AuthOptions options) => new(Encoding.UTF8.GetBytes(options.SigningKey));
}
