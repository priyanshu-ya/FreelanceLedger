namespace FreelanceLedger.Domain.Invoices;

/// <summary>The seller as they were when the invoice was issued.</summary>
public sealed record SellerSnapshot(
    string Name, string? Address, string? Pan, string? Gstin, string? UpiId, string? BankDetails,
    string? Email, string? Phone);

public sealed record ClientSnapshot(string Name, string? Phone, string? Email);
