using System.Net;
using System.Net.Http.Json;
using FreelanceLedger.Api.Features.Auth;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FreelanceLedger.IntegrationTests;

public class AuthTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private static Task<HttpResponseMessage> Request(HttpClient c, string id) =>
        c.PostAsJsonAsync("/api/v1/auth/otp/request", new OtpRequest(id));

    private static Task<HttpResponseMessage> Verify(HttpClient c, string id, string code) =>
        c.PostAsJsonAsync("/api/v1/auth/otp/verify", new OtpVerify(id, code));

    private static string Wrong(string code) => code == "000000" ? "000001" : "000000";

    [Fact]
    public async Task Signing_in_again_returns_the_same_account()
    {
        var email = NewEmail();
        var (_, first) = await api.SignInAsync(email);
        var (_, second) = await api.SignInAsync(email.ToUpperInvariant().ToLowerInvariant());
        Assert.Equal((first.UserId, first.TenantId), (second.UserId, second.TenantId));
    }

    [Fact]
    public async Task A_code_works_only_once()
    {
        var client = api.CreateClient();
        var email = NewEmail();
        await Request(client, email);
        var code = api.Otp.Codes[email];

        Assert.Equal(HttpStatusCode.OK, (await Verify(client, email, code)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Verify(client, email, code)).StatusCode);
    }

    [Fact]
    public async Task Too_many_wrong_guesses_burn_the_code()
    {
        var client = api.CreateClient();
        var email = NewEmail();
        await Request(client, email);
        var code = api.Otp.Codes[email];

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Verify(client, email, Wrong(code))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Verify(client, email, code)).StatusCode);
    }

    [Fact]
    public async Task Codes_for_one_address_are_limited()
    {
        var client = api.CreateClient();
        var email = NewEmail();
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.Accepted, (await Request(client, email)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await Request(client, email)).StatusCode);
    }

    [Fact]
    public async Task Invalid_input_is_reported_per_field()
    {
        var response = await Request(api.CreateClient(), "not-an-address");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Identifier", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Refresh_rotates_the_cookie_and_sign_out_ends_it()
    {
        var client = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var email = NewEmail();
        await Request(client, email);
        var signedIn = await Verify(client, email, api.Otp.Codes[email]);
        var header = signedIn.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        var first = header.Split(';')[0];

        var refreshed = await Send(client, "/api/v1/auth/refresh", first);
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var second = refreshed.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        Assert.NotEqual(first, second);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(client, "/api/v1/auth/refresh", first)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, "/api/v1/auth/logout", second)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(client, "/api/v1/auth/refresh", second)).StatusCode);
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", cookie);
        return client.SendAsync(request);
    }
}

public sealed class TightRateLimitFactory : ApiFactory
{
    protected override int OtpRateLimit => 2;
}

public class RateLimitTests(TightRateLimitFactory api) : IClassFixture<TightRateLimitFactory>
{
    [Fact]
    public async Task Otp_endpoints_are_limited_per_network_address()
    {
        var client = api.CreateClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await client.PostAsJsonAsync("/api/v1/auth/otp/request",
                new OtpRequest($"{Guid.NewGuid():N}@example.com"))).StatusCode);

        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.TooManyRequests], statuses);
    }
}
