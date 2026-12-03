using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Api.Features.Invoices;
using FreelanceLedger.Api.Features.Profile;
using FreelanceLedger.Infrastructure.Invoices;

namespace FreelanceLedger.IntegrationTests;

public static class Api
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static async Task<HttpClient> NamedAccountAsync(this ApiFactory api)
    {
        var (client, _) = await api.SignInAsync();
        await (await client.PutAsJsonAsync("/api/v1/me",
            new ProfileUpdate("Asha", "Asha Designs", "Pune", null, null, "asha@upi", null))).ReadAsync<ProfileDto>();
        return client;
    }

    public static async Task<ClientDto> NewClientAsync(this HttpClient http, string name = "Studio Nine") =>
        await (await http.PostAsJsonAsync("/api/v1/clients", new ClientInput(name, null, null, null, null))).ReadAsync<ClientDto>();

    public static InvoiceDraft Draft(Guid clientId, string issued = "2026-12-01", decimal rate = 1000m) => new(
        clientId, null, null, DateOnly.Parse(issued), DateOnly.Parse(issued).AddDays(15), null, null, null,
        [new LineDraft("Design work", 1, rate)]);

    public static async Task<InvoiceDto> NewDraftAsync(this HttpClient http, InvoiceDraft draft) =>
        await (await http.PostAsJsonAsync("/api/v1/invoices", draft, Json)).ReadAsync<InvoiceDto>();

    public static async Task<InvoiceDto> FinaliseAsync(this HttpClient http, Guid id) =>
        await (await http.PostAsync($"/api/v1/invoices/{id}/finalise", null)).ReadAsync<InvoiceDto>();
}
