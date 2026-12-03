using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace FreelanceLedger.Api.Middleware;

public static class RateLimits
{
    public const string Otp = "otp";
    public const string Public = "public";

    public static IServiceCollection AddRateLimits(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, _) =>
            {
                var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.TryWriteAsync(new()
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = { Status = 429, Detail = "Too many requests. Wait a few minutes and try again." },
                });
            };
            PerAddress(options, Otp, defaultLimit: 10, TimeSpan.FromMinutes(10));
            PerAddress(options, Public, defaultLimit: 30, TimeSpan.FromMinutes(1));
        });

    private static void PerAddress(RateLimiterOptions options, string policy, int defaultLimit, TimeSpan window) =>
        options.AddPolicy(policy, context =>
        {
            var config = context.RequestServices.GetRequiredService<IConfiguration>();
            var limit = config.GetValue($"RateLimits:{policy}", defaultLimit);
            return RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 });
        });
}
