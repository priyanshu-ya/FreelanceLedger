using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FreelanceLedger.Infrastructure.Documents;

public sealed record ReceiptPdfModel(
    string Number, SellerSnapshot Seller, ClientSnapshot Client, PaymentVersion Version, string? For,
    DateTimeOffset? ConfirmedAt, DateTimeOffset? VoidedAt, string? VoidReason, string VerifyUrl);

public static class ReceiptDocument
{
    private const string Ink = "#1C1B1A";
    private const string Muted = "#6F6A63";
    private const string Rule = "#E5E1DA";

    public static string ModeName(PaymentMode mode) => mode switch
    {
        PaymentMode.Upi => "UPI",
        PaymentMode.Bank => "Bank transfer",
        _ => mode.ToString(),
    };

    public static byte[] Render(ReceiptPdfModel model) => Document.Create(document => document.Page(page =>
    {
        var v = model.Version;
        page.Size(PageSizes.A5);
        page.Margin(30);
        page.DefaultTextStyle(t => t.FontSize(10).FontColor(Ink).LineHeight(1.35f));

        page.Content().Column(c =>
        {
            c.Item().Text("PAYMENT RECEIPT").FontSize(8).LetterSpacing(0.2f).Bold().FontColor("#4338CA");
            c.Item().Text(model.Number).FontSize(16).Bold();
            if (v.VersionNo > 1) c.Item().Text($"Revision {v.VersionNo}").FontColor(Muted);

            if (model.VoidedAt is { } voided)
                c.Item().PaddingTop(8).Background("#FEE2E2").Padding(8)
                    .Text($"VOID. Cancelled on {PdfFormat.Timestamp(voided)}: {model.VoidReason}").Bold().FontColor("#991B1B");
            else if (model.ConfirmedAt is { } confirmed)
                c.Item().PaddingTop(8).Background("#D1FAE5").Padding(8)
                    .Text($"✓ Confirmed by client on {PdfFormat.Timestamp(confirmed)}").Bold().FontColor("#065F46");
            else
                c.Item().PaddingTop(8).Background("#F5F5F4").Padding(8).Text("Not yet confirmed by client").FontColor(Muted);

            c.Item().PaddingTop(14).Text(PdfFormat.Rupees(v.Amount)).FontSize(28).Bold();

            c.Item().PaddingTop(10).Column(rows =>
            {
                Line(rows, "Received from", model.Client.Name);
                Line(rows, "Received by", model.Seller.Name);
                if (model.Seller.Pan is not null) Line(rows, "Recipient PAN", model.Seller.Pan);
                Line(rows, "Date", PdfFormat.Date(v.PaidOn));
                Line(rows, "Mode", ModeName(v.Mode));
                if (v.Reference is not null) Line(rows, "Reference", v.Reference);
                if (model.For is not null) Line(rows, "For", model.For);
                if (v.TdsAmount > 0) Line(rows, "TDS deducted by payer", PdfFormat.Rupees(v.TdsAmount));
            });

            c.Item().PaddingTop(18).Row(row =>
            {
                row.ConstantItem(92).Image(Qr(model.VerifyUrl));
                row.RelativeItem().PaddingLeft(12).AlignMiddle().Column(t =>
                {
                    t.Item().Text("Scan to check this receipt").SemiBold();
                    t.Item().Hyperlink(model.VerifyUrl).Text(model.VerifyUrl).FontSize(7).FontColor(Muted);
                });
            });
        });

        page.Footer().Text(
                "Client confirmation records that someone holding the confirmation link chose to confirm. " +
                "It is not a signature or proof of identity.")
            .FontSize(7).FontColor(Muted);
    })).GeneratePdf();

    private static void Line(ColumnDescriptor column, string label, string value) =>
        column.Item().BorderBottom(0.5f).BorderColor(Rule).PaddingVertical(4).Row(row =>
        {
            row.ConstantItem(115).Text(label).FontColor(Muted);
            row.RelativeItem().AlignRight().Text(value);
        });

    private static byte[] Qr(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(8);
    }
}
