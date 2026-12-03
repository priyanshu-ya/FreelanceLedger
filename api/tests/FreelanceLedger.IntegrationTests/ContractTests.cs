using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using FreelanceLedger.Api.Common;
using FreelanceLedger.Api.Features.Audit;
using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Api.Features.Dashboard;
using FreelanceLedger.Api.Features.Invoices;
using FreelanceLedger.Api.Features.Payments;
using FreelanceLedger.Api.Features.Profile;
using FreelanceLedger.Api.Features.Projects;
using FreelanceLedger.Api.Features.Public;
using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Projects;
using FreelanceLedger.Domain.Reports;
using FreelanceLedger.Infrastructure.Auditing;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Payments;

namespace FreelanceLedger.IntegrationTests;

/// <summary>
/// The web app's types are written by hand. These tests fail when they stop matching the API: a field added,
/// removed or renamed, a change in what may be null, or a new enum value. They need no database.
/// </summary>
public partial class ContractTests
{
    private static readonly Dictionary<string, Type[]> Shapes = new()
    {
        ["Page"] = [typeof(Page<string>)],
        ["Profile"] = [typeof(ProfileDto)],
        ["ClientInput"] = [typeof(ClientInput)],
        ["Client"] = [typeof(ClientDto)],
        ["ProjectInput"] = [typeof(ProjectInput)],
        ["MilestoneInput"] = [typeof(MilestoneInput)],
        ["Milestone"] = [typeof(MilestoneDto)],
        ["Project"] = [typeof(ProjectDto)],
        ["LineInput"] = [typeof(LineDraft)],
        ["Line"] = [typeof(LineDto)],
        ["InvoiceDraft"] = [typeof(InvoiceDraft)],
        ["InvoiceSummary"] = [typeof(InvoiceSummary)],
        ["Invoice"] = [typeof(InvoiceDto)],
        ["ShareLink"] = [typeof(ShareLinkDto), typeof(ConfirmationLinkDto)],
        ["SharedInvoice"] = [typeof(SharedInvoiceDto)],
        ["Seller"] = [typeof(SellerSnapshot)],
        ["PaymentFacts"] = [typeof(IPaymentFacts)],
        ["NewPayment"] = [typeof(NewPayment)],
        ["PaymentEdit"] = [typeof(PaymentEdit)],
        ["PaymentSummary"] = [typeof(PaymentSummary)],
        ["PaymentVersion"] = [typeof(VersionDto)],
        ["Payment"] = [typeof(PaymentDto)],
        ["Confirmation"] = [typeof(ConfirmationDto)],
        ["PaymentTarget"] = [typeof(PaymentTarget)],
        ["ConfirmationView"] = [typeof(ConfirmationView)],
        ["VerificationView"] = [typeof(VerificationView)],
        ["AuditEntry"] = [typeof(AuditDto)],
        ["MonthReceived"] = [typeof(MonthReceived)],
        ["Owed"] = [typeof(Owed)],
        ["Dashboard"] = [typeof(DashboardDto)],
        ["Totals"] = [typeof(Totals)],
        ["Period"] = [typeof(ReportPeriod)],
        ["ModeTotals"] = [typeof(ModeTotals)],
        ["MonthTotals"] = [typeof(MonthTotals)],
        ["IncomeRow"] = [typeof(IncomeRow)],
        ["IncomeStatement"] = [typeof(IncomeStatement)],
        ["ChainCheck"] = [typeof(ChainCheck)],
    };

    private static readonly string Models = ReadModels();

    [Fact]
    public void Every_web_type_is_checked()
    {
        var declared = Interfaces().Keys.Order();
        Assert.Equal(Shapes.Keys.Order(), declared);
    }

    [Fact]
    public void Web_types_have_the_same_fields_as_the_api()
    {
        var web = Interfaces();
        var differences = new List<string>();
        foreach (var (name, types) in Shapes)
            foreach (var type in types)
            {
                var expected = Fields(type);
                var actual = web.GetValueOrDefault(name) ?? [];
                differences.AddRange(expected.Except(actual).Select(f => $"{type.Name} has '{f}' but web {name} does not"));
                differences.AddRange(actual.Except(expected).Select(f => $"web {name} has '{f}' but {type.Name} does not"));
            }
        Assert.True(differences.Count == 0, string.Join(Environment.NewLine, differences));
    }

    [Theory]
    [InlineData("billingTypes", typeof(BillingType))]
    [InlineData("projectStatuses", typeof(ProjectStatus))]
    [InlineData("invoiceStatuses", typeof(InvoiceStatus))]
    [InlineData("paymentModes", typeof(PaymentMode))]
    public void Web_choices_match_the_api_enums(string constant, Type type)
    {
        var body = Regex.Match(Models, $@"export const {constant} = \{{(.*?)\}} as const;", RegexOptions.Singleline).Groups[1].Value;
        var keys = Regex.Matches(body, @"(\w+):").Select(m => m.Groups[1].Value);
        Assert.Equal(Names(type), keys.Order());
    }

    [Theory]
    [InlineData(@"PaymentState = ([^;]+);", typeof(PaymentState))]
    [InlineData(@"actorType: ([^;]+);", typeof(ActorType))]
    public void Web_unions_match_the_api_enums(string pattern, Type type)
    {
        var values = Regex.Matches(Regex.Match(Models, pattern).Groups[1].Value, @"'(\w+)'").Select(m => m.Groups[1].Value);
        Assert.Equal(Names(type), values.Order());
    }

    private static IEnumerable<string> Names(Type type) =>
        Enum.GetNames(type).Select(JsonNamingPolicy.CamelCase.ConvertName).Order();

    /// <summary>"name" or "name?" (may be null), spelled as the JSON spells them.</summary>
    private static List<string> Fields(Type type)
    {
        var nullability = new NullabilityInfoContext();
        var inherited = type.IsInterface ? type.GetInterfaces().SelectMany(i => i.GetProperties()) : [];
        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Concat(inherited)
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)
                         + (nullability.Create(p).ReadState == NullabilityState.Nullable ? "?" : ""))
            .ToList();
    }

    private static Dictionary<string, List<string>> Interfaces()
    {
        var found = new Dictionary<string, List<string>>();
        foreach (Match m in Interface().Matches(Models))
        {
            var fields = m.Groups["body"].Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => line.Split(':', 2))
                .Select(parts => parts[0].Trim() + (parts[1].Contains("| null") ? "?" : ""));
            var parent = m.Groups["parent"].Value;
            found[m.Groups["name"].Value] = (parent.Length > 0 ? found[parent] : []).Concat(fields).ToList();
        }
        return found;
    }

    private static string ReadModels()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var file = Path.Combine(folder.FullName, "web", "src", "app", "core", "models.ts");
            if (File.Exists(file)) return File.ReadAllText(file);
        }
        throw new FileNotFoundException("web/src/app/core/models.ts was not found above the test folder.");
    }

    [GeneratedRegex(@"export interface (?<name>\w+)(?:<\w+>)?(?: extends (?<parent>\w+))? \{(?<body>[^{}]*)\}")]
    private static partial Regex Interface();
}
