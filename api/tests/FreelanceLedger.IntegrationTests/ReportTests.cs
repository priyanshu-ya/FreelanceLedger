using System.Net;
using System.Net.Http.Json;
using System.Text;
using FreelanceLedger.Api.Features.Dashboard;
using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Reports;
using static FreelanceLedger.IntegrationTests.Api;

namespace FreelanceLedger.IntegrationTests;

public class ReportTests(ApiFactory api) : IClassFixture<ApiFactory>
{
    private static readonly DateOnly ThisMonth = new(Pay.Today.Year, Pay.Today.Month, 1);
    private static string Key(DateOnly day) => day.ToString("yyyy-MM");

    private static async Task<DashboardDto> DashboardAsync(HttpClient http) =>
        await (await http.GetAsync("/api/v1/dashboard")).ReadAsync<DashboardDto>();

    private static async Task<IncomeStatement> StatementAsync(HttpClient http, string query) =>
        await (await http.GetAsync("/api/v1/reports/income?" + query)).ReadAsync<IncomeStatement>();

    private async Task<(HttpClient Http, Guid Client, PaymentDto Confirmed, PaymentDto Voided)> SeedAsync()
    {
        var (http, client, invoice) = await api.IssuedAsync(10_000);
        // A second invoice that fell due long ago.
        var late = await http.NewDraftAsync(Draft(client, Pay.Today.AddDays(-60).ToString("yyyy-MM-dd"), 700));
        await http.FinaliseAsync(late.Id);
        // A draft is owed by nobody.
        await http.NewDraftAsync(Draft(client, Pay.Today.ToString("yyyy-MM-dd"), 5000));

        var confirmed = await http.RecordAsync(Pay.New(client, 4000, invoice.Id) with { TdsAmount = 400, Mode = PaymentMode.Upi });
        var token = await http.LinkAsync(confirmed.Id);
        (await api.CreateClient().Confirm(token)).EnsureSuccessStatusCode();
        await http.RecordAsync(Pay.New(client, 1500));
        await http.RecordAsync(Pay.New(client, 300) with { PaidOn = ThisMonth.AddDays(-1) });
        await http.RecordAsync(Pay.New(client, 9000) with { PaidOn = ThisMonth.AddMonths(-7) });
        var voided = await http.RecordAsync(Pay.New(client, 800));
        (await http.PostAsJsonAsync($"/api/v1/payments/{voided.Id}/void", new { reason = "Typed twice" })).EnsureSuccessStatusCode();
        return (http, client, confirmed, voided);
    }

    [Fact]
    public async Task The_dashboard_adds_up_what_was_received_and_what_is_owed()
    {
        var (http, _, _, _) = await SeedAsync();

        var dashboard = await DashboardAsync(http);

        Assert.Equal(new MonthReceived(Key(ThisMonth), 5500, 4000), dashboard.ThisMonth);
        Assert.Equal(new Owed(1, 5600), dashboard.Pending); // 10000 less 4000 received and 400 TDS
        Assert.Equal(new Owed(1, 700), dashboard.Overdue);
        // The dashboard's tiles open these lists, so they must agree.
        var pending = await (await http.GetAsync("/api/v1/invoices?status=pending")).ReadAsync<FreelanceLedger.Api.Common.Page<FreelanceLedger.Api.Features.Invoices.InvoiceSummary>>();
        Assert.Equal((1, 5600m), (pending.Total, pending.Items.Sum(i => i.Balance)));
        Assert.Equal(Enumerable.Range(-5, 6).Select(i => Key(ThisMonth.AddMonths(i))), dashboard.Months.Select(m => m.Month));
        Assert.Equal(300, dashboard.Months[4].Received);
        Assert.Equal(5800, dashboard.Months.Sum(m => m.Received)); // the seven-month-old one is outside
    }

    [Fact]
    public async Task A_statement_counts_current_versions_and_lists_voided_receipts()
    {
        var (http, _, confirmed, voided) = await SeedAsync();

        var statement = await StatementAsync(http, "month=" + Key(ThisMonth));

        Assert.Equal(new Totals(2, 5500, 400, 5900, 1, 4000), statement.Totals);
        Assert.Equal([voided.ReceiptNumber], statement.VoidedReceipts);
        Assert.Equal("Studio Nine", statement.Rows[0].ClientName);
        Assert.Equal(4000, statement.ByMode.Single(m => m.Mode == PaymentMode.Upi).Totals.Amount);

        // An edit replaces the figure and drops the confirmation, without counting both versions.
        (await http.PostAsJsonAsync($"/api/v1/payments/{confirmed.Id}/versions", Pay.Edit(confirmed, 4100), Json))
            .EnsureSuccessStatusCode();
        var after = await StatementAsync(http, "month=" + Key(ThisMonth));
        Assert.Equal(new Totals(2, 5600, 400, 6000, 0, 0), after.Totals);

        var year = await StatementAsync(http, "fy=" + FinancialYear.Of(Pay.Today).Label);
        Assert.Equal(12, year.ByMonth.Count);
        Assert.Equal(year.Totals.Amount, year.ByMonth.Sum(m => m.Totals.Amount));
    }

    [Fact]
    public async Task A_statement_downloads_as_pdf_and_csv()
    {
        var (http, _, confirmed, voided) = await SeedAsync();
        var query = "/api/v1/reports/income?month=" + Key(ThisMonth) + "&format=";

        var pdf = await http.GetAsync(query + "pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]));

        var csv = await http.GetAsync(query + "csv");
        Assert.Equal($"income-{Key(ThisMonth)}.csv", csv.Content.Headers.ContentDisposition!.FileName);
        var text = await csv.Content.ReadAsStringAsync();
        Assert.Contains(confirmed.ReceiptNumber, text);
        Assert.Contains("Confirmed by client", text);
        Assert.DoesNotContain(voided.ReceiptNumber, text);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.GetAsync(query + "xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await http.GetAsync("/api/v1/reports/income")).StatusCode);
    }

    [Fact]
    public async Task Reports_and_dashboard_never_include_another_accounts_money()
    {
        await SeedAsync();
        var other = await api.NamedAccountAsync();

        var dashboard = await DashboardAsync(other);
        Assert.Equal((0m, new Owed(0, 0), new Owed(0, 0)), (dashboard.Months.Sum(m => m.Received), dashboard.Pending, dashboard.Overdue));
        var statement = await StatementAsync(other, "fy=" + FinancialYear.Of(Pay.Today).Label);
        Assert.Empty(statement.Rows);
        Assert.Empty(statement.VoidedReceipts);

        var anonymous = api.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/reports/income?fy=2026-27")).StatusCode);
    }
}
