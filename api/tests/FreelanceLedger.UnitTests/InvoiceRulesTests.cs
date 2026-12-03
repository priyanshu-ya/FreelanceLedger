using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;

namespace FreelanceLedger.UnitTests;

public class InvoiceNumberingTests
{
    [Theory]
    [InlineData(1, "2026-27/001")]
    [InlineData(42, "2026-27/042")]
    [InlineData(1000, "2026-27/1000")]
    public void Invoice_numbers_carry_the_financial_year(int sequence, string expected) =>
        Assert.Equal(expected, DocumentNumbers.Invoice(new FinancialYear(2026), sequence));

    [Fact]
    public void Receipt_numbers_have_their_own_prefix() =>
        Assert.Equal("RCT/2026-27/007", DocumentNumbers.Receipt(new FinancialYear(2026), 7));
}

public class InvoiceRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    [Theory]
    [InlineData(InvoiceState.Draft, 0, -5, InvoiceStatus.Draft)]
    [InlineData(InvoiceState.Void, 0, -5, InvoiceStatus.Void)]
    [InlineData(InvoiceState.Sent, 0, 0, InvoiceStatus.Sent)]
    [InlineData(InvoiceState.Sent, 400, 5, InvoiceStatus.Partial)]
    [InlineData(InvoiceState.Sent, 400, -1, InvoiceStatus.Overdue)]
    [InlineData(InvoiceState.Sent, 0, -1, InvoiceStatus.Overdue)]
    [InlineData(InvoiceState.Sent, 1000, -30, InvoiceStatus.Paid)]
    public void Status_follows_payments_and_due_date(InvoiceState state, int paid, int dueInDays, InvoiceStatus expected) =>
        Assert.Equal(expected, InvoiceRules.Status(state, 1000m, paid, Today.AddDays(dueInDays), Today));

    [Fact]
    public void Totals_round_each_line_and_the_tax_to_paise()
    {
        var invoice = new Invoice { TaxRate = 18m };
        invoice.LineItems.Add(new InvoiceLineItem { Description = "a", Quantity = 1.5m, Rate = 333.33m });
        invoice.LineItems.Add(new InvoiceLineItem { Description = "b", Quantity = 1m, Rate = 0.01m });
        invoice.LineItems.Add(new InvoiceLineItem { Description = "old", Quantity = 1m, Rate = 999m, DeletedAt = DateTimeOffset.UtcNow });

        InvoiceRules.Recalculate(invoice);

        Assert.Equal((500.01m, 90.00m, 590.01m), (invoice.Subtotal, invoice.TaxAmount, invoice.Total));
    }
}
