using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FreelanceLedger.Api.Features.Audit;
using FreelanceLedger.Api.Features.Files;
using FreelanceLedger.Api.Features.Invoices;
using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Api.Features.Projects;
using FreelanceLedger.Api.Features.Public;
using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Infrastructure.Auditing;
using FreelanceLedger.Infrastructure.Payments;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static FreelanceLedger.IntegrationTests.Api;

namespace FreelanceLedger.IntegrationTests;

internal static class Pay
{
    public static readonly DateOnly Today = IndiaTime.Today(TimeProvider.System);

    public static NewPayment New(Guid client, decimal amount, Guid? invoice = null, Guid? milestone = null) => new(
        client, Guid.NewGuid(), amount, 0, Today, PaymentMode.Cash, null, invoice, milestone, null, null);

    public static PaymentEdit Edit(PaymentDto p, decimal amount, string reason = "Counted again") => new(
        p.Current.VersionNo, reason, amount, p.Current.TdsAmount, p.Current.PaidOn, p.Current.Mode, p.Current.Reference,
        p.Current.InvoiceId, p.Current.MilestoneId, p.Current.Notes, p.Current.ProofFileId);

    public static Task<HttpResponseMessage> Send(this HttpClient http, NewPayment body) =>
        http.PostAsJsonAsync("/api/v1/payments", body, Json);

    public static async Task<PaymentDto> RecordAsync(this HttpClient http, NewPayment body) =>
        await (await http.Send(body)).ReadAsync<PaymentDto>();

    public static async Task<PaymentDto> PaymentAsync(this HttpClient http, Guid id) =>
        await (await http.GetAsync($"/api/v1/payments/{id}")).ReadAsync<PaymentDto>();

    public static async Task<InvoiceDto> InvoiceAsync(this HttpClient http, Guid id) =>
        await (await http.GetAsync($"/api/v1/invoices/{id}")).ReadAsync<InvoiceDto>();

    public static async Task<string> LinkAsync(this HttpClient http, Guid payment) =>
        (await (await http.PostAsync($"/api/v1/payments/{payment}/confirmation-link", null)).ReadAsync<ConfirmationLinkDto>()).Token;

    public static Task<HttpResponseMessage> Confirm(this HttpClient visitor, string token) =>
        visitor.PostAsync($"/api/v1/public/confirmations/{token}/confirm", null);

    public static async Task<(HttpClient Http, Guid Client, InvoiceDto Invoice)> IssuedAsync(this ApiFactory api, decimal total = 1000)
    {
        var http = await api.NamedAccountAsync();
        var client = (await http.NewClientAsync()).Id;
        var draft = await http.NewDraftAsync(Draft(client, Today.ToString("yyyy-MM-dd"), total));
        return (http, client, await http.FinaliseAsync(draft.Id));
    }
}

public class PaymentTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Partial_payments_move_an_invoice_to_paid_and_no_further()
    {
        var (http, client, invoice) = await api.IssuedAsync();

        var first = await http.RecordAsync(Pay.New(client, 400, invoice.Id));
        var after = await http.InvoiceAsync(invoice.Id);
        Assert.Equal((InvoiceStatus.Partial, 400m, 600m), (after.Status, after.Paid, after.Balance));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.Send(Pay.New(client, 600.01m, invoice.Id))).StatusCode);
        var second = await http.RecordAsync(Pay.New(client, 540, invoice.Id) with { TdsAmount = 60, Mode = PaymentMode.Upi });
        Assert.Equal(InvoiceStatus.Paid, (await http.InvoiceAsync(invoice.Id)).Status);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.Send(Pay.New(client, 1, invoice.Id))).StatusCode);

        var year = FinancialYear.Of(Pay.Today).Label;
        Assert.Equal([$"RCT/{year}/001", $"RCT/{year}/002"], new[] { first.ReceiptNumber, second.ReceiptNumber });
    }

    [Fact]
    public async Task Simultaneous_payments_cannot_overpay_an_invoice()
    {
        var (http, client, invoice) = await api.IssuedAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => http.Send(Pay.New(client, 600, invoice.Id))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(600m, (await http.InvoiceAsync(invoice.Id)).Paid);
    }

    [Fact]
    public async Task A_payment_sent_twice_is_recorded_once()
    {
        var (http, client, _) = await api.IssuedAsync();
        var body = Pay.New(client, 250);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => http.Send(body)));
        var ids = new List<Guid>();
        foreach (var response in responses) ids.Add((await response.ReadAsync<PaymentDto>()).Id);

        Assert.Single(ids.Distinct());
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        var next = await http.RecordAsync(Pay.New(client, 1));
        Assert.EndsWith("/002", next.ReceiptNumber);
    }

    [Fact]
    public async Task Editing_adds_a_version_and_keeps_the_history()
    {
        var (http, client, invoice) = await api.IssuedAsync();
        var payment = await http.RecordAsync(Pay.New(client, 1000, invoice.Id));
        var versions = $"/api/v1/payments/{payment.Id}/versions";

        Assert.Equal(HttpStatusCode.BadRequest,
            (await http.PostAsJsonAsync(versions, Pay.Edit(payment, 900, " "), Json)).StatusCode);
        // The amount being replaced does not count against the new one.
        var edited = await (await http.PostAsJsonAsync(versions, Pay.Edit(payment, 900), Json)).ReadAsync<PaymentDto>();

        Assert.Equal(payment.ReceiptNumber, edited.ReceiptNumber);
        Assert.Equal([900m, 1000m], edited.History.Select(v => v.Amount));
        Assert.Equal("Counted again", edited.Current.EditReason);
        Assert.Equal(900m, (await http.InvoiceAsync(invoice.Id)).Paid);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(versions, Pay.Edit(payment, 800), Json)).StatusCode);
    }

    [Fact]
    public async Task Voiding_needs_a_reason_frees_the_invoice_and_is_final()
    {
        var (http, client, invoice) = await api.IssuedAsync();
        var payment = await http.RecordAsync(Pay.New(client, 1000, invoice.Id));
        var path = $"/api/v1/payments/{payment.Id}";
        var invoiceVoid = $"/api/v1/invoices/{invoice.Id}/void";

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await http.PostAsJsonAsync(invoiceVoid, new VoidRequest("x"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(path + "/void", new VoidPayment(""))).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.DeleteAsync(path)).StatusCode);

        var voided = await (await http.PostAsJsonAsync(path + "/void", new VoidPayment("Cheque bounced"))).ReadAsync<PaymentDto>();

        Assert.Equal((PaymentState.Void, "Cheque bounced"), (voided.State, voided.VoidReason));
        Assert.Equal(0m, (await http.InvoiceAsync(invoice.Id)).Paid);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await http.PostAsJsonAsync(path + "/versions", Pay.Edit(voided, 5), Json)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await http.PostAsJsonAsync(invoiceVoid, new VoidRequest("Cancelled"))).StatusCode);
    }

    [Fact]
    public async Task Payments_go_only_where_they_may()
    {
        var (http, client, invoice) = await api.IssuedAsync();
        var other = (await http.NewClientAsync("Someone else")).Id;
        var draft = await http.NewDraftAsync(Draft(client));

        var refused = new[]
        {
            Pay.New(other, 10, invoice.Id),
            Pay.New(client, 10, draft.Id),
            Pay.New(client, 10) with { PaidOn = Pay.Today.AddDays(1) },
        };
        foreach (var body in refused)
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.Send(body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.Send(Pay.New(client, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.Send(Pay.New(client, 1.005m))).StatusCode);
    }

    [Fact]
    public async Task Milestones_take_payments_until_an_invoice_covers_them()
    {
        var (http, client, _) = await api.IssuedAsync();
        var input = new ProjectInput(client, "Site", BillingType.Fixed, 5000, ProjectStatus.Active, null);
        var project = await (await http.PostAsJsonAsync("/api/v1/projects", input, Json)).ReadAsync<ProjectDto>();
        var path = $"/api/v1/projects/{project.Id}/milestones";
        project = await (await http.PostAsJsonAsync(path, new MilestoneInput("Advance", 2000, null))).ReadAsync<ProjectDto>();
        var milestone = project.Milestones[0].Id;

        await http.RecordAsync(Pay.New(client, 1500, milestone: milestone));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.Send(Pay.New(client, 600, milestone: milestone))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.DeleteAsync($"{path}/{milestone}")).StatusCode);
        var targets = await (await http.GetAsync($"/api/v1/payments/targets?clientId={client}")).ReadAsync<List<PaymentTarget>>();
        Assert.Equal(500m, Assert.Single(targets, t => t.MilestoneId == milestone).Open);

        await http.FinaliseAsync((await http.NewDraftAsync(Draft(client) with { MilestoneId = milestone })).Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.Send(Pay.New(client, 100, milestone: milestone))).StatusCode);
    }

    [Fact]
    public async Task Large_cash_receipts_carry_a_warning()
    {
        var (http, client, _) = await api.IssuedAsync();
        Assert.Empty((await http.RecordAsync(Pay.New(client, 150_000))).Warnings);
        Assert.NotEmpty((await http.RecordAsync(Pay.New(client, 50_000))).Warnings);
    }

    [Fact]
    public async Task Photos_are_checked_stored_and_private()
    {
        var (http, client, _) = await api.IssuedAsync();
        var (stranger, strangerClient, _) = await api.IssuedAsync();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        static MultipartFormDataContent Form(byte[] bytes, string name)
        {
            var part = new ByteArrayContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return new MultipartFormDataContent { { part, "file", name } };
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await http.PostAsync("/api/v1/files", Form("<script>"u8.ToArray(), "x.png"))).StatusCode);
        var file = await (await http.PostAsync("/api/v1/files", Form(png, "..\\..\\note.png"))).ReadAsync<FileDto>();
        var payment = await http.RecordAsync(Pay.New(client, 10) with { ProofFileId = file.Id });

        Assert.Equal(file.Id, payment.Current.ProofFileId);
        Assert.Equal(png, await http.GetByteArrayAsync($"/api/v1/files/{file.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/v1/files/{file.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await stranger.Send(Pay.New(strangerClient, 10) with { ProofFileId = file.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateClient().GetAsync($"/api/v1/files/{file.Id}")).StatusCode);
    }

    [Fact]
    public async Task Nothing_about_a_payment_is_reachable_from_another_account()
    {
        var (owner, client, invoice) = await api.IssuedAsync();
        var (other, otherClient, _) = await api.IssuedAsync();
        var payment = await owner.RecordAsync(Pay.New(client, 100, invoice.Id));
        var path = $"/api/v1/payments/{payment.Id}";

        var attempts = new Func<Task<HttpResponseMessage>>[]
        {
            () => other.GetAsync(path),
            () => other.GetAsync(path + "/receipt/pdf"),
            () => other.PostAsync(path + "/confirmation-link", null),
            () => other.PostAsJsonAsync(path + "/versions", Pay.Edit(payment, 1), Json),
            () => other.PostAsJsonAsync(path + "/void", new VoidPayment("x")),
            () => other.GetAsync($"/api/v1/payments/targets?clientId={client}"),
            () => other.Send(Pay.New(client, 1)),
            () => other.Send(Pay.New(otherClient, 1, invoice.Id)),
        };
        for (var i = 0; i < attempts.Length; i++)
        {
            var status = (await attempts[i]()).StatusCode;
            Assert.True(status == HttpStatusCode.NotFound, $"Attempt {i} returned {(int)status}.");
        }
        Assert.Contains("\"total\":0", await other.GetStringAsync($"/api/v1/payments?invoiceId={invoice.Id}"));
        Assert.Contains("\"total\":0", await other.GetStringAsync($"/api/v1/audit?entityId={payment.Id}"));
        Assert.Equal(100m, (await owner.PaymentAsync(payment.Id)).Current.Amount);
    }
}

public class ConfirmationTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private async Task<(HttpClient Http, Guid Tenant, PaymentDto Payment)> PaidAsync()
    {
        var (http, token) = await api.SignInAsync();
        await http.PutAsJsonAsync("/api/v1/me", new { displayName = "Asha" });
        var client = (await http.NewClientAsync()).Id;
        return (http, token.TenantId, await http.RecordAsync(Pay.New(client, 5000)));
    }

    private static async Task<VerificationView> VerifyAsync(ApiFactory api, Guid tenant, Guid payment)
    {
        var code = await api.AsTenantAsync(tenant, db => db.Receipts.Where(r => r.PaymentId == payment).Select(r => r.VerifyCode).SingleAsync());
        return await (await api.CreateClient().GetAsync($"/api/v1/public/verify/{code}")).ReadAsync<VerificationView>();
    }

    [Fact]
    public async Task A_client_confirms_once_and_only_by_choosing_to()
    {
        var (http, tenant, payment) = await PaidAsync();
        var token = await http.LinkAsync(payment.Id);
        var visitor = api.CreateClient();
        visitor.DefaultRequestHeaders.UserAgent.ParseAdd("ClientPhone/1.0");

        var seen = await (await visitor.GetAsync($"/api/v1/public/confirmations/{token}")).ReadAsync<ConfirmationView>();
        Assert.Null(seen.ConfirmedAt);
        Assert.Equal((5000m, "Asha"), (seen.Amount, seen.SellerName));
        Assert.Equal(PaymentState.Unconfirmed, (await http.PaymentAsync(payment.Id)).State);

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => visitor.Confirm(token)));
        Assert.Single(results, r => r.IsSuccessStatusCode);

        var confirmed = await http.PaymentAsync(payment.Id);
        Assert.Equal((PaymentState.Confirmed, "ClientPhone/1.0"), (confirmed.State, confirmed.Confirmation!.UserAgent));
        Assert.NotNull((await VerifyAsync(api, tenant, payment.Id)).ConfirmedAt);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await http.PostAsync($"/api/v1/payments/{payment.Id}/confirmation-link", null)).StatusCode);

        var pdf = await http.GetByteArrayAsync($"/api/v1/payments/{payment.Id}/receipt/pdf");
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);

        var audit = await (await http.GetAsync("/api/v1/audit?entityType=confirmation")).ReadAsync<FreelanceLedger.Api.Common.Page<AuditDto>>();
        Assert.Equal(ActorType.Client, Assert.Single(audit.Items).ActorType);
    }

    [Fact]
    public async Task Editing_removes_the_badge_and_old_links_die()
    {
        var (http, tenant, payment) = await PaidAsync();
        var used = await http.LinkAsync(payment.Id);
        var visitor = api.CreateClient();
        await (await visitor.Confirm(used)).ReadAsync<ConfirmationView>();

        var edited = await (await http.PostAsJsonAsync($"/api/v1/payments/{payment.Id}/versions", Pay.Edit(payment, 9000), Json))
            .ReadAsync<PaymentDto>();

        Assert.Equal(PaymentState.Unconfirmed, edited.State);
        Assert.NotNull(edited.History.Single(v => v.VersionNo == 1).ConfirmedAt);
        var verification = await VerifyAsync(api, tenant, payment.Id);
        Assert.Equal((2, 9000m, (DateTimeOffset?)null), (verification.Revision, verification.Amount, verification.ConfirmedAt));
        // The old link still only ever speaks about what was actually confirmed: it no longer applies.
        var stale = await visitor.Confirm(used);
        Assert.False(stale.IsSuccessStatusCode);
    }

    [Fact]
    public async Task Links_expire_and_are_replaced_or_withdrawn()
    {
        var (http, tenant, payment) = await PaidAsync();
        var visitor = api.CreateClient();
        Task<HttpResponseMessage> Look(string t) => visitor.GetAsync($"/api/v1/public/confirmations/{t}");

        var first = await http.LinkAsync(payment.Id);
        var second = await http.LinkAsync(payment.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await Look(first)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Look(second)).StatusCode);

        await api.AsTenantAsync(tenant, async db =>
        {
            var live = await db.ConfirmationTokens.SingleAsync(t => t.RevokedAt == null);
            live.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            return await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.NotFound, (await Look(second)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.Confirm(second)).StatusCode);

        var third = await http.LinkAsync(payment.Id);
        await http.PostAsJsonAsync($"/api/v1/payments/{payment.Id}/void", new VoidPayment("Entered twice"));
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.Confirm(third)).StatusCode);
        Assert.True((await VerifyAsync(api, tenant, payment.Id)).IsVoid);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.Confirm("made-up")).StatusCode);
    }
}

public class AuditTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task The_chain_stays_intact_under_load_and_exposes_tampering()
    {
        var (http, token) = await api.SignInAsync();
        var client = (await http.NewClientAsync()).Id;
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => http.RecordAsync(Pay.New(client, 10))));
        Task<ChainCheck> Check() => api.AsTenantAsync(token.TenantId, db => AuditVerification.VerifyAsync(db.AuditEntries, default));

        var before = await Check();
        Assert.True(before.Intact, $"Broken at {before.BrokenAt}");
        Assert.True(before.Entries > 20);

        await Assert.ThrowsAsync<PostgresException>(() => api.AsTenantAsync(token.TenantId,
            db => db.Database.ExecuteSqlRawAsync("UPDATE audit_log SET action = 'x'")));

        // Even someone with enough database rights to switch the guard off leaves a trace.
        await api.AsTenantAsync(token.TenantId, db => db.Database.ExecuteSqlRawAsync($"""
            ALTER TABLE audit_log DISABLE TRIGGER audit_log_append_only;
            UPDATE audit_log SET after = replace(after, '10', '99') WHERE tenant_id = '{token.TenantId}' AND action = 'payment_version.created';
            ALTER TABLE audit_log ENABLE TRIGGER audit_log_append_only;
            """));
        Assert.False((await Check()).Intact);
    }
}
