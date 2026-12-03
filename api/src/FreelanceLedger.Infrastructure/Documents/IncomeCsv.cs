using System.Globalization;
using System.Text;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Reports;

namespace FreelanceLedger.Infrastructure.Documents;

public static class IncomeCsv
{
    /// <summary>One row per counted payment, so columns can be summed in a spreadsheet.</summary>
    public static byte[] Render(IncomeStatement statement)
    {
        var csv = new StringBuilder();
        Row(csv, "Date", "Receipt number", "Revision", "Client", "Mode", "Reference", "For",
            "Amount (INR)", "TDS (INR)", "Gross (INR)", "Confirmation", "Confirmed at (IST)");
        foreach (var r in statement.Rows)
            Row(csv, r.PaidOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), r.ReceiptNumber,
                r.Revision.ToString(CultureInfo.InvariantCulture), Text(r.ClientName), ReceiptDocument.ModeName(r.Mode),
                Text(r.Reference), Text(r.For), Number(r.Amount), Number(r.TdsAmount), Number(r.Amount + r.TdsAmount),
                r.ConfirmedAt is null ? "Not confirmed" : "Confirmed by client",
                r.ConfirmedAt is { } at ? IndiaTime.ToIndia(at).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "");

        // The byte order mark makes spreadsheet programs read names in Indian scripts correctly.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    /// <summary>Stops a spreadsheet from running typed text as a formula.</summary>
    public static string Text(string? value) =>
        value is { Length: > 0 } && "=+-@\t\r\n".Contains(value[0]) ? "'" + value : value ?? "";

    private static string Number(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Row(StringBuilder csv, params string[] cells) =>
        csv.AppendJoin(',', cells.Select(Quote)).Append("\r\n");

    private static string Quote(string cell) =>
        cell.IndexOfAny([',', '"', '\r', '\n']) < 0 ? cell : "\"" + cell.Replace("\"", "\"\"") + "\"";
}
