using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FluentValidation;
using FreelanceLedger.Api.Features.Audit;
using FreelanceLedger.Api.Features.Auth;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Api.Features.Dashboard;
using FreelanceLedger.Api.Features.Files;
using FreelanceLedger.Api.Features.Invoices;
using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Api.Features.Projects;
using FreelanceLedger.Api.Features.Public;
using FreelanceLedger.Api.Features.Reports;
using FreelanceLedger.Api.Features.Profile;
using FreelanceLedger.Api.Middleware;
using FreelanceLedger.Infrastructure;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Notifications;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

builder.Host.UseSerilog((context, log) => log
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

services.AddInfrastructure();
services.AddScoped<InvoiceReader>();
services.AddScoped<PaymentReader>();
services.AddProblemDetails();
services.AddExceptionHandler<ErrorHandler>();
services.AddValidatorsFromAssemblyContaining<Program>();
services.AddRateLimits();
services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.Section));

services.AddOptions<AuthOptions>()
    .BindConfiguration(AuthOptions.Section)
    .PostConfigure<IHostEnvironment>((options, environment) =>
    {
        // Development convenience: a random key per run. Everywhere else it must be provided.
        if (options.SigningKey.Length == 0 && environment.IsDevelopment())
            options.SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
    })
    .Validate(o => o.SigningKey.Length >= 32, "Auth__SigningKey must be set and at least 32 characters long.")
    .Validate(o => o.DemoLogin.Length == 0 ? o.DemoCode.Length == 0 : o.DemoCode.Length == 6 && o.DemoCode.All(char.IsAsciiDigit),
        "Set both Auth__DemoLogin and Auth__DemoCode (6 digits), or neither.")
    .ValidateOnStart();

services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthOptions>>((jwt, auth) =>
    {
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = auth.Value.Issuer,
            ValidAudience = auth.Value.Issuer,
            IssuerSigningKey = AuthService.SigningKey(auth.Value),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.Sub,
        };
    });

// Every endpoint needs a signed-in user with a tenant unless it explicitly allows anonymous access.
services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder()
    .RequireAuthenticatedUser()
    .RequireClaim(AuthService.TenantClaim)
    .RequireClaim(JwtRegisteredClaimNames.Sub)
    .Build());

// Client IP addresses are only taken from headers set by a proxy we trust.
if (builder.Configuration["ForwardedHeaders:TrustedNetwork"] is { Length: > 0 } network)
{
    services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    });
}

var app = builder.Build();

if (!Uri.TryCreate(app.Configuration["App:PublicUrl"], UriKind.Absolute, out _))
    throw new InvalidOperationException("App__PublicUrl must be the web address of the app; it is printed on receipts.");

if (app.Configuration["Otp:Delivery"] == "console" && !app.Environment.IsDevelopment()
    && !app.Configuration.GetValue<bool>("Otp:AllowConsole"))
    throw new InvalidOperationException("Console OTP delivery would write sign-in codes to the log. Configure SMTP.");

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

app.UseForwardedHeaders();
app.UseSerilogRequestLogging(options =>
{
    // Public link tokens are credentials, so they are masked before anything is logged.
    options.GetMessageTemplateProperties = (context, path, elapsed, status) =>
    [
        new LogEventProperty("RequestMethod", new ScalarValue(context.Request.Method)),
        new LogEventProperty("RequestPath", new ScalarValue(PathMask.Apply(context.Request.Path))),
        new LogEventProperty("StatusCode", new ScalarValue(status)),
        new LogEventProperty("Elapsed", new ScalarValue(elapsed)),
    ];
});
app.UseExceptionHandler();
app.UseStatusCodePages();

// A single-container deployment puts the built web app in wwwroot; otherwise nginx or the dev server serves it.
var servesWeb = File.Exists(Path.Combine(app.Environment.ContentRootPath, "wwwroot", "index.html"));
if (servesWeb)
{
    // The same headers as web/security-headers.conf.
    app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; " +
                                        "object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        return next(context);
    });
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantBinding>();
app.UseAuthorization();

var api = app.MapGroup("/api/v1");
api.MapAuth();
api.MapProfile();
api.MapClients();
api.MapProjects();
api.MapInvoices();
api.MapPayments();
api.MapFiles();
api.MapPublicReceipts();
api.MapAudit();
api.MapReports();
api.MapDashboard();
api.MapGet("/health", async (AppDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ok" })
        : Results.Problem("The database is unreachable.", statusCode: 503)).AllowAnonymous();

if (servesWeb)
{
    app.MapFallback("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
    app.MapFallbackToFile("index.html").AllowAnonymous();
}

app.Run();

internal static partial class PathMask
{
    public static string Apply(PathString path) => Token().Replace(path.Value ?? "", "$1***");

    [GeneratedRegex("(/public/[a-z]+/)[^/]+")]
    private static partial Regex Token();
}

public partial class Program;
