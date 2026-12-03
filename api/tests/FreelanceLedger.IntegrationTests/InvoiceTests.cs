using System.Net;
using System.Net.Http.Json;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Api.Features.Invoices;
using FreelanceLedger.Api.Features.Projects;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Infrastructure.Invoices;
using static FreelanceLedger.IntegrationTests.Api;

namespace FreelanceLedger.IntegrationTests;

public class InvoiceNumberingTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static async Task<string> IssueAsync(HttpClient http, Guid client, string date = "2026-12-01") =>
        (await http.FinaliseAsync((await http.NewDraftAsync(Draft(client, date))).Id)).Number!;

    [Fact]
    public async Task Numbers_run_per_financial_year_and_per_account()
    {
        var first = await api.NamedAccountAsync();
        var second = await api.NamedAccountAsync();
        var a = (await first.NewClientAsync()).Id;
        var b = (await second.NewClientAsync()).Id;

        Assert.Equal("2026-27/001", await IssueAsync(first, a, "2027-03-31"));
        Assert.Equal("2027-28/001", await IssueAsync(first, a, "2027-04-01"));
        Assert.Equal("2026-27/002", await IssueAsync(first, a, "2026-04-01"));
        Assert.Equal("2026-27/001", await IssueAsync(second, b));
    }

    [Fact]
    public async Task Simultaneous_issuing_gives_unique_numbers_without_gaps()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var drafts = new List<Guid>();
        for (var i = 0; i < 20; i++) drafts.Add((await http.NewDraftAsync(Draft(client))).Id);

        var issued = await Task.WhenAll(drafts.Select(id => http.FinaliseAsync(id)));

        Assert.Equal(Enumerable.Range(1, 20).Select(n => $"2026-27/{n:000}"), issued.Select(i => i.Number!).Order());
    }

    [Fact]
    public async Task Issuing_one_draft_twice_at_once_uses_one_number()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var draft = (await http.NewDraftAsync(Draft(client))).Id;

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => http.PostAsync($"/api/v1/invoices/{draft}/finalise", null)));

        Assert.Single(responses, r => r.IsSuccessStatusCode);
        Assert.Equal("2026-27/002", await IssueAsync(http, client));
    }

    [Fact]
    public async Task Deleted_drafts_and_failed_attempts_leave_no_gap()
    {
        var (anonymous, _) = await api.SignInAsync(); // no business name yet, so issuing fails
        var client = (await anonymous.NewClientAsync()).Id;
        var draft = (await anonymous.NewDraftAsync(Draft(client))).Id;
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await anonymous.PostAsync($"/api/v1/invoices/{draft}/finalise", null)).StatusCode);

        await anonymous.PutAsJsonAsync("/api/v1/me", new { displayName = "Asha" });
        var scrap = (await anonymous.NewDraftAsync(Draft(client))).Id;
        Assert.Equal(HttpStatusCode.NoContent, (await anonymous.DeleteAsync($"/api/v1/invoices/{scrap}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/v1/invoices/{scrap}")).StatusCode);

        Assert.Equal("2026-27/001", (await anonymous.FinaliseAsync(draft)).Number);
    }
}

public class InvoiceLifecycleTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_draft_can_be_edited_and_an_issued_invoice_cannot()
    {
        var http = await api.NamedAccountAsync();
        var client = await http.NewClientAsync("Before");
        var draft = await http.NewDraftAsync(Draft(client.Id));
        var changed = Draft(client.Id) with
        {
            TaxLabel = "GST", TaxRate = 18,
            Lines = [new LineDraft("Research", 2, 500), new LineDraft("Mockups", 3, 700)],
        };

        var edited = await (await http.PutAsJsonAsync($"/api/v1/invoices/{draft.Id}", changed, Json)).ReadAsync<InvoiceDto>();
        Assert.Equal(["Research", "Mockups"], edited.Lines.Select(l => l.Description));
        Assert.Equal((3100m, 558m, 3658m, InvoiceStatus.Draft), (edited.Subtotal, edited.TaxAmount, edited.Total, edited.Status));

        await http.FinaliseAsync(draft.Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await http.PutAsJsonAsync($"/api/v1/invoices/{draft.Id}", changed, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.DeleteAsync($"/api/v1/invoices/{draft.Id}")).StatusCode);
    }

    [Fact]
    public async Task Voiding_needs_a_reason_and_a_copy_starts_as_a_draft()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var issued = await http.FinaliseAsync((await http.NewDraftAsync(Draft(client))).Id);
        var path = $"/api/v1/invoices/{issued.Id}";

        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(path + "/void", new VoidRequest(" "))).StatusCode);
        var voided = await (await http.PostAsJsonAsync(path + "/void", new VoidRequest("Wrong amount"))).ReadAsync<InvoiceDto>();
        Assert.Equal((InvoiceStatus.Void, issued.Number, 0m), (voided.Status, voided.Number, voided.Balance));

        var copy = await (await http.PostAsync(path + "/duplicate", null)).ReadAsync<InvoiceDto>();
        Assert.Equal((InvoiceStatus.Draft, (string?)null, issued.Total), (copy.Status, copy.Number, copy.Total));
    }

    [Fact]
    public async Task An_issued_invoice_keeps_the_details_it_was_issued_with()
    {
        var http = await api.NamedAccountAsync();
        var client = await http.NewClientAsync("Original name");
        var issued = await http.FinaliseAsync((await http.NewDraftAsync(Draft(client.Id))).Id);
        await http.PutAsJsonAsync($"/api/v1/clients/{client.Id}", new ClientInput("Renamed", null, null, null, null));

        var link = await (await http.PostAsync($"/api/v1/invoices/{issued.Id}/share-link", null)).ReadAsync<ShareLinkDto>();
        var seen = await (await api.CreateClient().GetAsync($"/api/v1/public/invoices/{link.Token}")).ReadAsync<SharedInvoiceDto>();

        Assert.Equal(("Original name", "Asha Designs"), (seen.ClientName, seen.Seller.Name));
    }

    [Fact]
    public async Task Invoices_can_be_filtered_by_every_status()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var today = IndiaTime.Today(TimeProvider.System);
        var current = Draft(client) with { IssueDate = today, DueDate = today.AddDays(5) };
        var late = Draft(client) with { IssueDate = today.AddDays(-20), DueDate = today.AddDays(-5) };

        var draft = (await http.NewDraftAsync(current)).Id;
        var sent = (await http.FinaliseAsync((await http.NewDraftAsync(current)).Id)).Id;
        var overdue = (await http.FinaliseAsync((await http.NewDraftAsync(late)).Id)).Id;
        var voided = (await http.FinaliseAsync((await http.NewDraftAsync(current)).Id)).Id;
        await http.PostAsJsonAsync($"/api/v1/invoices/{voided}/void", new VoidRequest("Mistake"));

        var expected = new Dictionary<string, Guid?>
        {
            ["draft"] = draft, ["sent"] = sent, ["overdue"] = overdue, ["void"] = voided, ["partial"] = null, ["paid"] = null,
        };
        foreach (var (status, id) in expected)
        {
            var page = await (await http.GetAsync($"/api/v1/invoices?status={status}")).ReadAsync<Page<InvoiceSummary>>();
            Assert.Equal(id is null ? [] : [id.Value], page.Items.Select(i => i.Id));
        }
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.GetAsync("/api/v1/invoices?status=7")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/v1/projects?status=onHold")).StatusCode);
    }

    [Fact]
    public async Task Share_links_stop_working_when_replaced_or_revoked()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync("आशा स्टूडियो")).Id;
        var draft = await http.NewDraftAsync(Draft(client));
        var path = $"/api/v1/invoices/{draft.Id}";
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.PostAsync(path + "/share-link", null)).StatusCode);
        await http.FinaliseAsync(draft.Id);
        var visitor = api.CreateClient();

        var old = await (await http.PostAsync(path + "/share-link", null)).ReadAsync<ShareLinkDto>();
        var current = await (await http.PostAsync(path + "/share-link", null)).ReadAsync<ShareLinkDto>();
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/v1/public/invoices/{old.Token}")).StatusCode);

        var pdf = await visitor.GetAsync($"/api/v1/public/invoices/{current.Token}/pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        await http.DeleteAsync(path + "/share-link");
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/v1/public/invoices/{current.Token}")).StatusCode);
    }

    [Fact]
    public async Task Projects_and_milestones_can_be_managed_and_removed()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var input = new ProjectInput(client, "App redesign", BillingType.Fixed, 90_000, ProjectStatus.Active, null);
        var project = await (await http.PostAsJsonAsync("/api/v1/projects", input, Json)).ReadAsync<ProjectDto>();
        var path = $"/api/v1/projects/{project.Id}";

        var with = await (await http.PostAsJsonAsync(path + "/milestones", new MilestoneInput("Wireframes", 30_000, null)))
            .ReadAsync<ProjectDto>();
        var milestone = Assert.Single(with.Milestones);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.DeleteAsync($"/api/v1/clients/{client}")).StatusCode);

        var invoice = await http.NewDraftAsync(Draft(client) with { MilestoneId = milestone.Id });
        Assert.Equal(project.Id, invoice.ProjectId);

        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync($"/api/v1/invoices/{invoice.Id}")).StatusCode);
    }

    [Fact]
    public async Task Nothing_belonging_to_another_account_is_reachable()
    {
        var owner = await api.NamedAccountAsync();
        var other = await api.NamedAccountAsync();
        var client = (await owner.NewClientAsync()).Id;
        var projectInput = new ProjectInput(client, "Private", BillingType.Hourly, 1, ProjectStatus.Planned, null);
        var project = await (await owner.PostAsJsonAsync("/api/v1/projects", projectInput, Json)).ReadAsync<ProjectDto>();
        var invoice = (await owner.NewDraftAsync(Draft(client))).Id;
        var clientInput = new ClientInput("Mine now", null, null, null, null);

        var attempts = new Func<Task<HttpResponseMessage>>[]
        {
            () => other.GetAsync($"/api/v1/clients/{client}"),
            () => other.PutAsJsonAsync($"/api/v1/clients/{client}", clientInput),
            () => other.DeleteAsync($"/api/v1/clients/{client}"),
            () => other.GetAsync($"/api/v1/projects/{project.Id}"),
            () => other.PutAsJsonAsync($"/api/v1/projects/{project.Id}", projectInput, Json),
            () => other.DeleteAsync($"/api/v1/projects/{project.Id}"),
            () => other.PostAsJsonAsync($"/api/v1/projects/{project.Id}/milestones", new MilestoneInput("x", 1, null)),
            () => other.PostAsJsonAsync("/api/v1/projects", projectInput, Json),
            () => other.GetAsync($"/api/v1/invoices/{invoice}"),
            () => other.GetAsync($"/api/v1/invoices/{invoice}/pdf"),
            () => other.PutAsJsonAsync($"/api/v1/invoices/{invoice}", Draft(client), Json),
            () => other.DeleteAsync($"/api/v1/invoices/{invoice}"),
            () => other.PostAsync($"/api/v1/invoices/{invoice}/finalise", null),
            () => other.PostAsJsonAsync($"/api/v1/invoices/{invoice}/void", new VoidRequest("x")),
            () => other.PostAsync($"/api/v1/invoices/{invoice}/duplicate", null),
            () => other.PostAsync($"/api/v1/invoices/{invoice}/share-link", null),
            () => other.DeleteAsync($"/api/v1/invoices/{invoice}/share-link"),
            () => other.PostAsJsonAsync("/api/v1/invoices", Draft(client), Json),
        };
        for (var i = 0; i < attempts.Length; i++)
        {
            var status = (await attempts[i]()).StatusCode;
            Assert.True(status == HttpStatusCode.NotFound, $"Attempt {i} returned {(int)status}.");
        }

        Assert.Contains("\"total\":0", await other.GetStringAsync("/api/v1/invoices"));
        Assert.Contains("\"total\":0", await other.GetStringAsync("/api/v1/clients"));
        Assert.Contains("\"total\":0", await other.GetStringAsync($"/api/v1/projects?clientId={client}"));
        Assert.Equal("Studio Nine", (await (await owner.GetAsync($"/api/v1/clients/{client}")).ReadAsync<ClientDto>()).Name);
    }
}
