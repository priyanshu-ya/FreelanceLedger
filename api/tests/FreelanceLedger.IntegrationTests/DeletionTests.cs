using System.Net;
using System.Net.Http.Json;
using FreelanceLedger.Api.Features.Invoices;
using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Api.Features.Projects;
using FreelanceLedger.Domain.Projects;
using static FreelanceLedger.IntegrationTests.Api;

namespace FreelanceLedger.IntegrationTests;

/// <summary>Deleting something must never leave a record that can no longer be edited or copied.</summary>
public class DeletionTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static async Task<(ProjectDto Project, Guid Milestone)> ProjectAsync(
        HttpClient http, Guid client, ProjectStatus status = ProjectStatus.Active)
    {
        var project = await (await http.PostAsJsonAsync("/api/v1/projects",
            new ProjectInput(client, "Redesign", BillingType.Fixed, 5000, status, null), Json)).ReadAsync<ProjectDto>();
        var with = await (await http.PostAsJsonAsync($"/api/v1/projects/{project.Id}/milestones",
            new MilestoneInput("Wireframes", 2000, null), Json)).ReadAsync<ProjectDto>();
        return (with, with.Milestones[0].Id);
    }

    [Fact]
    public async Task A_deleted_clients_payment_can_still_be_corrected()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var (_, milestone) = await ProjectAsync(http, client, ProjectStatus.Completed);
        var payment = await http.RecordAsync(Pay.New(client, 500, milestone: milestone));
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync($"/api/v1/clients/{client}")).StatusCode);

        var targets = await (await http.GetAsync($"/api/v1/payments/targets?clientId={client}")).ReadAsync<List<PaymentTarget>>();
        Assert.Contains(targets, t => t.MilestoneId == milestone);

        var edited = await (await http.PostAsJsonAsync($"/api/v1/payments/{payment.Id}/versions", Pay.Edit(payment, 600), Json))
            .ReadAsync<PaymentDto>();
        Assert.Equal(600, edited.Current.Amount);

        var stranger = await api.NamedAccountAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/payments/targets?clientId={client}")).StatusCode);
    }

    [Fact]
    public async Task Deleting_work_unlinks_drafts_but_keeps_what_was_paid_for()
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;

        var (drafted, draftMilestone) = await ProjectAsync(http, client);
        var draft = await http.NewDraftAsync(Draft(client) with { MilestoneId = draftMilestone });
        var issued = await http.NewDraftAsync(Draft(client) with { MilestoneId = draftMilestone });
        await http.FinaliseAsync(issued.Id);
        var project = $"/api/v1/projects/{drafted.Id}";

        await (await http.DeleteAsync($"{project}/milestones/{draftMilestone}")).ReadAsync<ProjectDto>();
        var unlinked = await http.InvoiceAsync(draft.Id);
        Assert.Null(unlinked.MilestoneId);
        Assert.Equal(drafted.Id, unlinked.ProjectId);

        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync(project)).StatusCode);
        Assert.Null((await http.InvoiceAsync(draft.Id)).ProjectId);
        var resaved = await http.PutAsJsonAsync($"/api/v1/invoices/{draft.Id}", Draft(client), Json);
        Assert.Equal(HttpStatusCode.OK, resaved.StatusCode);

        // The issued invoice keeps its record, and a copy of it drops the dead link.
        Assert.Equal(drafted.Id, (await http.InvoiceAsync(issued.Id)).ProjectId);
        var copy = await (await http.PostAsync($"/api/v1/invoices/{issued.Id}/duplicate", null)).ReadAsync<InvoiceDto>();
        Assert.Null(copy.ProjectId);
        Assert.Null(copy.MilestoneId);

        var (paid, paidMilestone) = await ProjectAsync(http, client);
        await http.RecordAsync(Pay.New(client, 100, milestone: paidMilestone));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.DeleteAsync($"/api/v1/projects/{paid.Id}")).StatusCode);
    }
}
