using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FreelanceLedger.Api.Features.Auth;
using FreelanceLedger.Domain.Identity;
using FreelanceLedger.Infrastructure.Notifications;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace FreelanceLedger.IntegrationTests;

public sealed class CapturingOtpSender : IOtpSender
{
    public ConcurrentDictionary<string, string> Codes { get; } = new();
    public bool Supports(OtpChannel channel) => true;

    public Task SendAsync(LoginIdentifier to, string code, TimeSpan validFor, CancellationToken ct)
    {
        Codes[to.Value] = code;
        return Task.CompletedTask;
    }
}

/// <summary>Runs the real API against a throwaway PostgreSQL database.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string _connection = TestDatabase();

    private readonly string _uploads = Directory.CreateTempSubdirectory("fl_test_").FullName;

    public CapturingOtpSender Otp { get; } = new();

    protected virtual int OtpRateLimit => 10_000;

    private static string TestDatabase()
    {
        var server = Environment.GetEnvironmentVariable("FL_TEST_DB")
                     ?? Environment.GetEnvironmentVariable("FL_DB")
                     ?? throw new InvalidOperationException("Set FL_TEST_DB (or FL_DB) to a PostgreSQL login that can create databases.");
        return new NpgsqlConnectionStringBuilder(server) { Database = "fl_test_" + Guid.NewGuid().ToString("N") }.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = _connection,
            ["RateLimits:otp"] = OtpRateLimit.ToString(),
            ["RateLimits:public"] = "10000",
            ["Storage:Path"] = _uploads,
            ["Serilog:MinimumLevel:Default"] = "Warning",
        }));
        builder.ConfigureTestServices(services => services.AddSingleton<IOtpSender>(Otp));
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var name = db.Database.GetDbConnection().Database;
        if (!name.StartsWith("fl_test_")) throw new InvalidOperationException("Tests must not run against " + name);
        await db.Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        await base.DisposeAsync();
        Directory.Delete(_uploads, recursive: true);
    }

    public async Task<(HttpClient Client, TokenResponse Token)> SignInAsync(string? email = null)
    {
        email ??= $"{Guid.NewGuid():N}@example.com";
        var client = CreateClient();
        (await client.PostAsJsonAsync("/api/v1/auth/otp/request", new OtpRequest(email))).EnsureSuccessStatusCode();
        var response = await client.PostAsJsonAsync("/api/v1/auth/otp/verify", new OtpVerify(email, Otp.Codes[email]));
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<TokenResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        return (client, token);
    }

    /// <summary>A database context bound to one tenant, as a request would be.</summary>
    public async Task<T> AsTenantAsync<T>(Guid? tenantId, Func<AppDbContext, Task<T>> work)
    {
        using var scope = Services.CreateScope();
        if (tenantId is { } id) scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(id);
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
