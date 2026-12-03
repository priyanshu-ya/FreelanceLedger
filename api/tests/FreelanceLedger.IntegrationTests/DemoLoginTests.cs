using System.Net;
using System.Net.Http.Json;
using FreelanceLedger.Api.Features.Auth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace FreelanceLedger.IntegrationTests;

public sealed class DemoFactory : ApiFactory
{
    public const string Login = "demo@example.com";
    public const string Code = "246810";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:DemoLogin"] = Login,
            ["Auth:DemoCode"] = Code,
        }));
    }
}

public class DemoLoginTests(DemoFactory api) : IClassFixture<DemoFactory>
{
    [Fact]
    public async Task The_fixed_code_works_for_the_demo_login_only()
    {
        var http = api.CreateClient();
        (await http.PostAsJsonAsync("/api/v1/auth/otp/request", new OtpRequest(DemoFactory.Login))).EnsureSuccessStatusCode();
        Assert.False(api.Otp.Codes.ContainsKey(DemoFactory.Login));
        var demo = await http.PostAsJsonAsync("/api/v1/auth/otp/verify", new OtpVerify(DemoFactory.Login, DemoFactory.Code));
        Assert.Equal(HttpStatusCode.OK, demo.StatusCode);

        const string other = "someone@example.com";
        (await http.PostAsJsonAsync("/api/v1/auth/otp/request", new OtpRequest(other))).EnsureSuccessStatusCode();
        Assert.True(api.Otp.Codes.ContainsKey(other));
        if (api.Otp.Codes[other] == DemoFactory.Code) return; // one chance in a million
        var refused = await http.PostAsJsonAsync("/api/v1/auth/otp/verify", new OtpVerify(other, DemoFactory.Code));
        Assert.False(refused.IsSuccessStatusCode);
    }
}
