using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FreelanceLedger.Api.Features.Profile;
using FreelanceLedger.Domain.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FreelanceLedger.IntegrationTests;

public class TenantIsolationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<(Guid Tenant, Guid User)> NewAccountAsync()
    {
        var (_, token) = await api.SignInAsync();
        return (token.TenantId, token.UserId);
    }

    private Task<Client> AddClientAsync(Guid tenant, string name = "Studio Nine") => api.AsTenantAsync(tenant, async db =>
    {
        var client = new Client { Name = name };
        db.Clients.Add(client);
        await db.SaveChangesAsync();
        return client;
    });

    [Fact]
    public async Task Records_are_stamped_with_the_current_tenant_and_hidden_from_others()
    {
        var a = await NewAccountAsync();
        var b = await NewAccountAsync();
        var client = await AddClientAsync(a.Tenant);

        Assert.Equal(a.Tenant, client.TenantId);
        Assert.True(await api.AsTenantAsync(a.Tenant, db => db.Clients.AnyAsync(c => c.Id == client.Id)));
        Assert.False(await api.AsTenantAsync(b.Tenant, db => db.Clients.AnyAsync(c => c.Id == client.Id)));
        Assert.Null(await api.AsTenantAsync(b.Tenant, async db => await db.Clients.FindAsync(client.Id)));
    }

    [Fact]
    public async Task Without_a_tenant_nothing_is_readable_or_writable()
    {
        var a = await NewAccountAsync();
        await AddClientAsync(a.Tenant);

        Assert.Equal(0, await api.AsTenantAsync(null, db => db.Clients.CountAsync()));
        await Assert.ThrowsAsync<TenantViolationException>(() => api.AsTenantAsync(null, async db =>
        {
            db.Clients.Add(new Client { Name = "Nobody" });
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task Another_tenants_row_cannot_be_changed_even_if_it_is_obtained()
    {
        var a = await NewAccountAsync();
        var b = await NewAccountAsync();
        var client = await AddClientAsync(a.Tenant);

        await Assert.ThrowsAsync<TenantViolationException>(() => api.AsTenantAsync(b.Tenant, async db =>
        {
            db.Attach(client);
            client.Name = "Taken over";
            return await db.SaveChangesAsync();
        }));
        await Assert.ThrowsAsync<TenantViolationException>(() => api.AsTenantAsync(b.Tenant, async db =>
        {
            db.Clients.Add(new Client { TenantId = a.Tenant, Name = "Planted" });
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task The_database_rejects_links_between_tenants()
    {
        var a = await NewAccountAsync();
        var b = await NewAccountAsync();
        var client = await AddClientAsync(a.Tenant);

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => api.AsTenantAsync(b.Tenant, async db =>
        {
            db.Projects.Add(new Project { ClientId = client.Id, Title = "Borrowed client" });
            return await db.SaveChangesAsync();
        }));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)error.InnerException!).SqlState);
    }

    [Fact]
    public async Task Deleting_a_client_only_marks_it()
    {
        var a = await NewAccountAsync();
        var client = await AddClientAsync(a.Tenant);

        await api.AsTenantAsync(a.Tenant, async db =>
        {
            db.Remove(await db.Clients.SingleAsync(c => c.Id == client.Id));
            return await db.SaveChangesAsync();
        });

        Assert.False(await api.AsTenantAsync(a.Tenant, db => db.Clients.AnyAsync(c => c.Id == client.Id)));
        var kept = await api.AsTenantAsync(a.Tenant, db =>
            db.Clients.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).SingleAsync(c => c.Id == client.Id));
        Assert.NotNull(kept.DeletedAt);
    }

    [Fact]
    public async Task Payment_history_cannot_be_rewritten_or_removed()
    {
        var a = await NewAccountAsync();
        var client = await AddClientAsync(a.Tenant);
        var payment = await api.AsTenantAsync(a.Tenant, async db =>
        {
            var p = new Payment { ClientId = client.Id, ClientRequestId = Guid.NewGuid(), CurrentVersionNo = 1 };
            p.Versions.Add(new PaymentVersion
            {
                VersionNo = 1, Amount = 5000m, PaidOn = new DateOnly(2026, 12, 1), Mode = PaymentMode.Cash, CreatedBy = a.User,
            });
            db.Payments.Add(p);
            await db.SaveChangesAsync();
            return p;
        });

        await Assert.ThrowsAsync<DomainException>(() => api.AsTenantAsync(a.Tenant, async db =>
        {
            db.Remove(await db.Payments.SingleAsync(p => p.Id == payment.Id));
            return await db.SaveChangesAsync();
        }));

        // Going around the application: the database refuses as well.
        foreach (var sql in new[]
                 {
                     "UPDATE payment_versions SET amount = 1 WHERE payment_id = {0}",
                     "DELETE FROM payment_versions WHERE payment_id = {0}",
                     "DELETE FROM payments WHERE id = {0}",
                     "UPDATE payments SET voided_at = now() WHERE id = {0}",
                 })
        {
            await Assert.ThrowsAsync<PostgresException>(() =>
                api.AsTenantAsync(a.Tenant, db => db.Database.ExecuteSqlRawAsync(sql, payment.Id)));
        }

        var amount = await api.AsTenantAsync(a.Tenant, db =>
            db.PaymentVersions.Where(v => v.PaymentId == payment.Id).Select(v => v.Amount).SingleAsync());
        Assert.Equal(5000m, amount);
    }

    [Fact]
    public async Task Each_account_sees_only_its_own_profile()
    {
        var (first, _) = await api.SignInAsync();
        var (second, _) = await api.SignInAsync();
        var update = new ProfileUpdate("Asha", "Asha Designs", null, "abcde1234f", null, "asha@upi", null);

        var saved = await first.PutAsJsonAsync("/api/v1/me", update);
        saved.EnsureSuccessStatusCode();

        var mine = await first.GetFromJsonAsync<ProfileDto>("/api/v1/me");
        var theirs = await second.GetFromJsonAsync<ProfileDto>("/api/v1/me");
        Assert.Equal(("Asha Designs", "ABCDE1234F"), (mine!.BusinessName, mine.Pan));
        Assert.Null(theirs!.BusinessName);
    }

    [Fact]
    public async Task Requests_without_a_valid_token_are_refused()
    {
        var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me")).StatusCode);

        var (client, token) = await api.SignInAsync();
        var parts = token.AccessToken.Split('.');
        var forged = $"{parts[0]}.{parts[1]}.{new string('A', parts[2].Length)}";
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", forged);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me")).StatusCode);
    }
}
