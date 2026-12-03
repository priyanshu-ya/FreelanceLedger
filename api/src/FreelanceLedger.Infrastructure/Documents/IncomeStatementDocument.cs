using System.Globalization;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Reports;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FreelanceLedger.Infrastructure.Documents;

public sealed record StatementPdfModel(IncomeStatement Statement, SellerSnapshot Seller, DateTimeOffset GeneratedAt, bool PeriodOpen);

public static class IncomeStatementDocument
{
    private const string Ink = "#1C1B1A";
    private const string Muted = "#6F6A63";
    private const string Rule = "#E5E1DA";

    private sealed record Column(string Title, float Width, bool Right = false);

    public static byte[] Render(StatementPdfModel model) => Document.Create(document => document.Page(page =>
    {
        var s = model.Statement;
        page.Size(PageSizes.A4);
        page.Margin(34);
        page.DefaultTextStyle(t => t.FontSize(9).FontColor(Ink).LineHeight(1.3f));

        page.Header().PaddingBottom(14).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text("INCOME STATEMENT").FontSize(8).LetterSpacing(0.2f).Bold().FontColor("#4338CA");
                c.Item().Text(s.Period.Title).FontSize(17).Bold();
                c.Item().Text($"{PdfFormat.Date(s.Period.From)} to {PdfFormat.Date(s.Period.To)}"
                              + (model.PeriodOpen ? " (period not yet over)" : "")).FontColor(Muted);
            });
            row.ConstantItem(210).Column(c =>
            {
                c.Item().AlignRight().Text(model.Seller.Name).FontSize(12).SemiBold();
                if (model.Seller.Address is not null) c.Item().AlignRight().Text(model.Seller.Address).FontColor(Muted);
                if (model.Seller.Pan is not null) c.Item().AlignRight().Text("PAN " + model.Seller.Pan).FontColor(Muted);
                if (model.Seller.Gstin is not null) c.Item().AlignRight().Text("GSTIN " + model.Seller.Gstin).FontColor(Muted);
            });
        });

        page.Content().Column(content =>
        {
            content.Spacing(14);
            content.Item().Row(row =>
            {
                row.Spacing(8);
                Figure(row, "Money received", PdfFormat.Rupees(s.Totals.Amount), $"{s.Totals.Count} payments");
                Figure(row, "TDS deducted by clients", PdfFormat.Rupees(s.Totals.Tds), "");
                Figure(row, "Gross income", PdfFormat.Rupees(s.Totals.Gross), "received + TDS");
                Figure(row, "Confirmed by clients", PdfFormat.Rupees(s.Totals.ConfirmedAmount),
                    $"{s.Totals.ConfirmedCount} of {s.Totals.Count} payments");
            });

            Table(content, "By payment mode",
                [new("Mode", 2), new("Payments", 1, true), new("Received", 1.5f, true), new("TDS", 1.2f, true), new("Confirmed", 1.5f, true)],
                s.ByMode.Where(m => m.Totals.Count > 0).Select(m => new[]
                {
                    ReceiptDocument.ModeName(m.Mode), Count(m.Totals), PdfFormat.Rupees(m.Totals.Amount),
                    PdfFormat.Rupees(m.Totals.Tds), PdfFormat.Rupees(m.Totals.ConfirmedAmount),
                }));

            if (s.ByMonth.Count > 1)
                Table(content, "By month",
                    [new("Month", 2), new("Payments", 1, true), new("Received", 1.5f, true), new("TDS", 1.2f, true), new("Confirmed", 1.5f, true)],
                    s.ByMonth.Select(m => new[]
                    {
                        m.Title, Count(m.Totals), PdfFormat.Rupees(m.Totals.Amount),
                        PdfFormat.Rupees(m.Totals.Tds), PdfFormat.Rupees(m.Totals.ConfirmedAmount),
                    }));

            Table(content, "Payments",
                [new("Date", 1.15f), new("Receipt", 1.65f), new("Client", 1.75f), new("Mode", 1), new("Amount", 1.3f, true), new("TDS", 1, true), new("Client confirmation", 1.95f, true)],
                s.Rows.Select(r => new[]
                {
                    PdfFormat.Date(r.PaidOn), r.ReceiptNumber + (r.Revision > 1 ? $" (rev {r.Revision})" : ""), r.ClientName,
                    ReceiptDocument.ModeName(r.Mode), PdfFormat.Rupees(r.Amount), r.TdsAmount > 0 ? PdfFormat.Rupees(r.TdsAmount) : "-",
                    r.ConfirmedAt is { } at ? "Confirmed " + PdfFormat.Date(DateOnly.FromDateTime(Domain.Common.IndiaTime.ToIndia(at).DateTime)) : "Not confirmed",
                }));

            if (s.Rows.Count == 0) content.Item().Text("No payments were received in this period.").FontColor(Muted);
            if (s.VoidedReceipts.Count > 0)
                content.Item().Text($"Voided and not counted ({s.VoidedReceipts.Count}): {string.Join(", ", s.VoidedReceipts)}").FontColor(Muted);

            content.Item().BorderTop(0.5f).BorderColor(Rule).PaddingTop(6).Text(
                    $"Prepared from records entered by {model.Seller.Name}, by the date money was received. It has not been audited. " +
                    "\"Confirmed\" means someone holding that payment's confirmation link chose to confirm it; it is not a signature " +
                    "or proof of identity. Each receipt can be checked using its QR code.")
                .FontSize(7.5f).FontColor(Muted);
        });

        page.Footer().Row(row =>
        {
            row.RelativeItem().Text("Generated " + PdfFormat.Timestamp(model.GeneratedAt)).FontSize(7.5f).FontColor(Muted);
            row.ConstantItem(90).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(7.5f).FontColor(Muted));
                t.Span("Page ");
                t.CurrentPageNumber();
                t.Span(" of ");
                t.TotalPages();
            });
        });
    })).GeneratePdf();

    private static string Count(Totals totals) => totals.Count.ToString(CultureInfo.InvariantCulture);

    private static void Figure(RowDescriptor row, string label, string value, string note) =>
        row.RelativeItem().Border(0.5f).BorderColor(Rule).Padding(8).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(Muted);
            c.Item().Text(value).FontSize(12).Bold();
            c.Item().Text(note).FontSize(7.5f).FontColor(Muted);
        });

    private static void Table(ColumnDescriptor content, string title, Column[] columns, IEnumerable<string[]> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0) return;
        content.Item().Column(block =>
        {
            block.Item().PaddingBottom(3).Text(title).FontSize(10).SemiBold();
            block.Item().Table(table =>
            {
                table.ColumnsDefinition(definition =>
                {
                    foreach (var column in columns) definition.RelativeColumn(column.Width);
                });
                table.Header(header =>
                {
                    foreach (var column in columns)
                    {
                        var cell = header.Cell().BorderBottom(1).BorderColor(Ink).PaddingVertical(3).PaddingHorizontal(2);
                        (column.Right ? cell.AlignRight() : cell).Text(column.Title).FontSize(7.5f).FontColor(Muted);
                    }
                });
                foreach (var row in list)
                    for (var i = 0; i < columns.Length; i++)
                    {
                        var cell = table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).PaddingHorizontal(2);
                        (columns[i].Right ? cell.AlignRight() : cell).Text(row[i]).FontSize(8);
                    }
            });
        });
    }
}
