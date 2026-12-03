using FreelanceLedger.Domain.Common;

namespace FreelanceLedger.Domain.Invoices;

/// <summary>What the user sees. Only draft, sent and void are stored.</summary>
public enum InvoiceStatus { Draft, Sent, Partial, Paid, Overdue, Void }

public static class InvoiceRules
{
    public static InvoiceStatus Status(InvoiceState state, decimal total, decimal paid, DateOnly dueDate, DateOnly today) =>
        state switch
        {
            InvoiceState.Draft => InvoiceStatus.Draft,
            InvoiceState.Void => InvoiceStatus.Void,
            _ when paid >= total => InvoiceStatus.Paid,
            _ when dueDate < today => InvoiceStatus.Overdue,
            _ when paid > 0 => InvoiceStatus.Partial,
            _ => InvoiceStatus.Sent,
        };

    /// <summary>Derives line amounts and totals. Client-supplied amounts are never trusted.</summary>
    public static void Recalculate(Invoice invoice)
    {
        var lines = invoice.LineItems.Where(l => l.DeletedAt is null).ToList();
        foreach (var line in lines) line.Amount = Money.Round(line.Quantity * line.Rate);
        invoice.Subtotal = lines.Sum(l => l.Amount);
        invoice.TaxAmount = invoice.TaxRate is { } rate ? Money.Round(invoice.Subtotal * rate / 100m) : 0m;
        invoice.Total = invoice.Subtotal + invoice.TaxAmount;
        if (invoice.Total > Money.Max) throw new DomainException("The invoice total is too large.");
    }

    public static void RequireDraft(Invoice invoice)
    {
        if (invoice.State != InvoiceState.Draft)
            throw new DomainException("Only a draft can be changed. Void this invoice and duplicate it instead.");
    }
}

public static class DocumentNumbers
{
    public static string Invoice(FinancialYear year, int sequence) => $"{year.Label}/{sequence:000}";

    public static string Receipt(FinancialYear year, int sequence) => "RCT/" + Invoice(year, sequence);
}
