using FluentValidation;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Api.Middleware;
using FreelanceLedger.Domain.Identity;
using FreelanceLedger.Infrastructure.Auth;

namespace FreelanceLedger.Api.Features.Auth;

public sealed record OtpRequest(string Identifier);

public sealed record OtpVerify(string Identifier, string Code);

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt, Guid UserId, Guid TenantId);

public sealed class OtpRequestValidator : AbstractValidator<OtpRequest>
{
    public OtpRequestValidator() => RuleFor(x => x.Identifier)
        .Must(v => LoginIdentifier.TryParse(v, out _)).WithMessage("Enter a valid email address or mobile number.");
}

public sealed class OtpVerifyValidator : AbstractValidator<OtpVerify>
{
    public OtpVerifyValidator()
    {
        RuleFor(x => x.Identifier)
            .Must(v => LoginIdentifier.TryParse(v, out _)).WithMessage("Enter a valid email address or mobile number.");
        RuleFor(x => x.Code).NotNull().Matches(@"^\d{6}$").WithMessage("Enter the 6-digit code.");
    }
}

public static class AuthEndpoints
{
    public const string RefreshCookie = "fl_refresh";
    private const string CookiePath = "/api/v1/auth";

    public static void MapAuth(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth").AllowAnonymous();

        auth.MapPost("/otp/request", async (OtpRequest body, AuthService service, HttpContext http, CancellationToken ct) =>
        {
            await service.RequestCodeAsync(body.Identifier, http.Connection.RemoteIpAddress?.ToString(), ct);
            return Results.Accepted();
        }).Validate<OtpRequest>().RequireRateLimiting(RateLimits.Otp);

        auth.MapPost("/otp/verify", async (OtpVerify body, AuthService service, HttpContext http, CancellationToken ct) =>
            SignedIn(http, await service.VerifyCodeAsync(body.Identifier, body.Code, ct)))
            .Validate<OtpVerify>().RequireRateLimiting(RateLimits.Otp);

        auth.MapPost("/refresh", async (AuthService service, HttpContext http, CancellationToken ct) =>
        {
            var token = http.Request.Cookies[RefreshCookie];
            var session = token is null ? null : await service.RefreshAsync(token, ct);
            return session is null ? Results.Unauthorized() : SignedIn(http, session);
        }).RequireRateLimiting(RateLimits.Public);

        auth.MapPost("/logout", async (AuthService service, HttpContext http, CancellationToken ct) =>
        {
            if (http.Request.Cookies[RefreshCookie] is { } token) await service.SignOutAsync(token, ct);
            http.Response.Cookies.Delete(RefreshCookie, new CookieOptions { Path = CookiePath });
            return Results.NoContent();
        });
    }

    private static IResult SignedIn(HttpContext http, Session session)
    {
        var environment = http.RequestServices.GetRequiredService<IHostEnvironment>();
        var config = http.RequestServices.GetRequiredService<IConfiguration>();
        http.Response.Cookies.Append(RefreshCookie, session.RefreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = config.GetValue("Auth:SecureCookie", !environment.IsDevelopment()),
            SameSite = SameSiteMode.Strict,
            Path = CookiePath,
            Expires = session.RefreshExpiresAt,
        });
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new TokenResponse(session.AccessToken, session.AccessExpiresAt, session.UserId, session.TenantId));
    }
}
