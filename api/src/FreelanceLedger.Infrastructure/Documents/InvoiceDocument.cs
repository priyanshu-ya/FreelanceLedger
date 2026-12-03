using System.Globalization;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FreelanceLedger.Infrastructure.Documents;

public sealed record InvoicePdfModel(Invoice Invoice, SellerSnapshot Seller, ClientSnapshot Client, decimal Paid, InvoiceStatus Status);

public static class PdfFormat
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    public static string Rupees(decimal amount) => "₹" + amount.ToString("N2", India);

    public static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    public static string Timestamp(DateTimeOffset instant) =>
        IndiaTime.ToIndia(instant).ToString("d MMM yyyy, h:mm tt 'IST'", CultureInfo.InvariantCulture);
}

public static class InvoiceDocument
{
    private const string Ink = "#1C1B1A";
    private const string Muted = "#6F6A63";
    private const string Rule = "#E5E1DA";
    private const string Accent = "#4338CA";

    public static byte[] Render(InvoicePdfModel model) => Document.Create(document => document.Page(page =>
    {
        var invoice = model.Invoice;
        page.Size(PageSizes.A4);
        page.Margin(42);
        page.DefaultTextStyle(t => t.FontSize(10).FontColor(Ink).LineHeight(1.35f));

        page.Header().Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text(model.Seller.Name).FontSize(18).Bold();
                Optional(c, model.Seller.Address);
                Optional(c, Join(model.Seller.Email, model.Seller.Phone));
                Optional(c, Join(Prefixed("PAN ", model.Seller.Pan), Prefixed("GSTIN ", model.Seller.Gstin)));
            });
            row.ConstantItem(190).AlignRight().Column(c =>
            {
                c.Item().AlignRight().Text("INVOICE").FontSize(9).LetterSpacing(0.2f).FontColor(Accent).Bold();
                c.Item().AlignRight().Text(invoice.Number ?? "Draft").FontSize(16).Bold();
                c.Item().AlignRight().Text($"Issued {PdfFormat.Date(invoice.IssueDate)}").FontColor(Muted);
                c.Item().AlignRight().Text($"Due {PdfFormat.Date(invoice.DueDate)}").FontColor(Muted);
                if (model.Status is InvoiceStatus.Void or InvoiceStatus.Paid or InvoiceStatus.Draft)
                    c.Item().AlignRight().PaddingTop(4).Text(model.Status.ToString().ToUpperInvariant())
                        .Bold().FontColor(model.Status == InvoiceStatus.Paid ? "#047857" : "#B91C1C");
            });
        });

        page.Content().PaddingTop(26).Column(content =>
        {
            content.Item().Text("BILLED TO").FontSize(8).LetterSpacing(0.15f).FontColor(Muted);
            content.Item().Text(model.Client.Name).FontSize(12).SemiBold();
            Optional(content, Join(model.Client.Email, model.Client.Phone));

            content.Item().PaddingTop(20).Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn();
                    c.ConstantColumn(55);
                    c.ConstantColumn(90);
                    c.ConstantColumn(95);
                });
                table.Header(header =>
                {
                    foreach (var (title, right) in new[] { ("Description", false), ("Qty", true), ("Rate", true), ("Amount", true) })
                    {
                        var cell = header.Cell().BorderBottom(1).BorderColor(Ink).PaddingVertical(5);
                        (right ? cell.AlignRight() : cell).Text(title).FontSize(8).FontColor(Muted);
                    }
                });
                foreach (var line in invoice.LineItems.OrderBy(l => l.Position))
                {
                    Cell(table).Text(line.Description);
                    Cell(table).AlignRight().Text(line.Quantity.ToString("0.##", CultureInfo.InvariantCulture));
                    Cell(table).AlignRight().Text(PdfFormat.Rupees(line.Rate));
                    Cell(table).AlignRight().Text(PdfFormat.Rupees(line.Amount));
                }
            });

            content.Item().PaddingTop(10).AlignRight().Width(240).Column(totals =>
            {
                Total(totals, "Subtotal", invoice.Subtotal);
                if (invoice.TaxRate is { } rate)
                    Total(totals, $"{invoice.TaxLabel} ({rate.ToString("0.##", CultureInfo.InvariantCulture)}%)", invoice.TaxAmount);
                Total(totals, "Total", invoice.Total, strong: true);
                if (model.Paid > 0)
                {
                    Total(totals, "Received", model.Paid);
                    Total(totals, "Balance due", Math.Max(0, invoice.Total - model.Paid), strong: true);
                }
            });

            if (model.Seller.UpiId is not null || model.Seller.BankDetails is not null)
            {
                content.Item().PaddingTop(24).Text("PAYMENT DETAILS").FontSize(8).LetterSpacing(0.15f).FontColor(Muted);
                Optional(content, Prefixed("UPI ", model.Seller.UpiId));
                Optional(content, model.Seller.BankDetails);
            }
            if (invoice.Notes is not null)
            {
                content.Item().PaddingTop(16).Text("NOTES").FontSize(8).LetterSpacing(0.15f).FontColor(Muted);
                content.Item().Text(invoice.Notes);
            }
            if (invoice.VoidReason is not null)
                content.Item().PaddingTop(16).Text($"Voided: {invoice.VoidReason}").FontColor("#B91C1C");
        });

        page.Footer().AlignCenter().Text(t =>
        {
            t.DefaultTextStyle(s => s.FontSize(8).FontColor(Muted));
            t.Span("Page ");
            t.CurrentPageNumber();
            t.Span(" of ");
            t.TotalPages();
        });
    })).GeneratePdf();

    private static IContainer Cell(TableDescriptor table) =>
        table.Cell().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(7).PaddingRight(4);

    private static void Total(ColumnDescriptor column, string label, decimal amount, bool strong = false) =>
        column.Item().PaddingVertical(3).Row(row =>
        {
            var left = row.RelativeItem().Text(label);
            var right = row.ConstantItem(110).AlignRight().Text(PdfFormat.Rupees(amount));
            if (strong)
            {
                left.Bold().FontSize(12);
                right.Bold().FontSize(12);
            }
        });

    private static void Optional(ColumnDescriptor column, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text)) column.Item().Text(text).FontColor(Muted);
    }

    private static string? Prefixed(string prefix, string? value) => value is null ? null : prefix + value;

    private static string? Join(params string?[] parts) =>
        string.Join("  ·  ", parts.Where(p => !string.IsNullOrWhiteSpace(p))) is { Length: > 0 } text ? text : null;
}
