using System.Text.Json;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Auth;
using FreelanceLedger.Infrastructure.Numbering;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Infrastructure.Payments;

public interface IPaymentFacts
{
    decimal Amount { get; }
    decimal TdsAmount { get; }
    DateOnly PaidOn { get; }
    PaymentMode Mode { get; }
    string? Reference { get; }
    Guid? InvoiceId { get; }
    Guid? MilestoneId { get; }
    string? Notes { get; }
    Guid? ProofFileId { get; }
}

/// <param name="ClientRequestId">Chosen by the device, so a payment sent twice is recorded once.</param>
public sealed record NewPayment(
    Guid ClientId, Guid ClientRequestId, decimal Amount, decimal TdsAmount, DateOnly PaidOn, PaymentMode Mode,
    string? Reference, Guid? InvoiceId, Guid? MilestoneId, string? Notes, Guid? ProofFileId) : IPaymentFacts;

/// <param name="BaseVersion">The version being edited, so two edits cannot silently overwrite each other.</param>
public sealed record PaymentEdit(
    int BaseVersion, string Reason, decimal Amount, decimal TdsAmount, DateOnly PaidOn, PaymentMode Mode,
    string? Reference, Guid? InvoiceId, Guid? MilestoneId, string? Notes, Guid? ProofFileId) : IPaymentFacts;

public sealed class StaleVersionException() : DomainException("This payment was changed in the meantime. Reload and try again.");

public sealed class PaymentService(AppDbContext db, NumberAllocator numbers, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<(Payment Payment, bool Created)> CreateAsync(NewPayment input, Guid userId, CancellationToken ct) => LockedAsync(async () =>
    {
        var existing = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.ClientRequestId == input.ClientRequestId, ct);
        if (existing is not null) return (existing, false);

        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == input.ClientId, ct)
                     ?? throw new NotFoundException("Client");
        var payment = new Payment { ClientId = client.Id, ClientRequestId = input.ClientRequestId, CurrentVersionNo = 1 };
        var version = await BuildVersionAsync(payment, 1, input, null, userId, ct);

        var account = await db.Tenants.AsNoTracking().SingleAsync(ct);
        var owner = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).FirstAsync(ct);
        var year = FinancialYear.Of(input.PaidOn);
        var sequence = await numbers.NextAsync(SequenceKind.Receipt, year, ct);

        db.Payments.Add(payment);
        db.PaymentVersions.Add(version);
        db.Receipts.Add(new Receipt
        {
            PaymentId = payment.Id,
            FinancialYear = year.Label,
            Sequence = sequence,
            Number = DocumentNumbers.Receipt(year, sequence),
            IssuedAt = clock.GetUtcNow(),
            VerifyCode = Secrets.NewToken(),
            SellerSnapshot = JsonSerializer.Serialize(new SellerSnapshot(
                account.BusinessName ?? owner.DisplayName ?? owner.Email ?? owner.Phone!, account.Address, account.Pan,
                account.Gstin, account.UpiId, account.BankDetails, owner.Email, owner.Phone), Json),
            ClientSnapshot = JsonSerializer.Serialize(new ClientSnapshot(client.Name, client.Phone, client.Email), Json),
        });
        await db.SaveChangesAsync(ct);
        return (payment, true);
    }, ct);

    /// <summary>Adds a new version. Earlier versions stay, and any confirmation stays with the version it was given for.</summary>
    public Task<Payment> EditAsync(Guid id, PaymentEdit input, Guid userId, CancellationToken ct) => LockedAsync(async () =>
    {
        var payment = await LiveAsync(id, ct);
        if (payment.CurrentVersionNo != input.BaseVersion) throw new StaleVersionException();
        var version = await BuildVersionAsync(payment, input.BaseVersion + 1, input, input.Reason.Trim(), userId, ct);
        db.PaymentVersions.Add(version);
        payment.CurrentVersionNo = version.VersionNo;
        await RevokeLinksAsync(id, ct);
        await db.SaveChangesAsync(ct);
        return payment;
    }, ct);

    public Task<Payment> VoidAsync(Guid id, string reason, Guid userId, CancellationToken ct) => LockedAsync(async () =>
    {
        var payment = await LiveAsync(id, ct);
        payment.VoidedAt = clock.GetUtcNow();
        payment.VoidedBy = userId;
        payment.VoidReason = reason.Trim();
        await RevokeLinksAsync(id, ct);
        await db.SaveChangesAsync(ct);
        return payment;
    }, ct);

    public async Task<T> LockedAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockLedgerAsync(ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<Payment> LiveAsync(Guid id, CancellationToken ct)
    {
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Payment");
        return payment.VoidedAt is null ? payment : throw new DomainException("This payment is void and cannot be changed.");
    }

    private async Task RevokeLinksAsync(Guid paymentId, CancellationToken ct)
    {
        var open = await db.ConfirmationTokens
            .Where(t => t.UsedAt == null && t.RevokedAt == null &&
                        db.PaymentVersions.Any(v => v.Id == t.PaymentVersionId && v.PaymentId == paymentId))
            .ToListAsync(ct);
        foreach (var token in open) token.RevokedAt = clock.GetUtcNow();
    }

    private async Task<PaymentVersion> BuildVersionAsync(
        Payment payment, int number, IPaymentFacts input, string? reason, Guid userId, CancellationToken ct)
    {
        if (input.PaidOn > IndiaTime.Today(clock)) throw new DomainException("A payment cannot be dated in the future.");
        var except = number == 1 ? (Guid?)null : payment.Id;

        if (input.InvoiceId is { } invoiceId)
        {
            var invoice = await db.Invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, ct)
                          ?? throw new NotFoundException("Invoice");
            if (invoice.ClientId != payment.ClientId) throw new DomainException("That invoice belongs to another client.");
            if (invoice.State != InvoiceState.Sent)
                throw new DomainException("Payments can only be recorded against a finalised invoice.");
            var settled = await PaymentQueries.SettledAsync(db, invoiceId, null, except, ct);
            PaymentRules.RequireWithin(input.Amount, input.TdsAmount, invoice.Total - settled, "invoice");
        }
        else if (input.MilestoneId is { } milestoneId)
        {
            var milestone = await db.Milestones.AsNoTracking().FirstOrDefaultAsync(m => m.Id == milestoneId, ct)
                            ?? throw new NotFoundException("Milestone");
            if (!await db.Projects.AnyAsync(p => p.Id == milestone.ProjectId && p.ClientId == payment.ClientId, ct))
                throw new DomainException("That milestone belongs to another client.");
            if (await PaymentQueries.MilestoneInvoiceAsync(db, milestoneId, ct) is { } covering)
                throw new DomainException($"This milestone is on invoice {covering.Number}. Record the payment against the invoice.");
            var settled = await PaymentQueries.SettledAsync(db, null, milestoneId, except, ct);
            PaymentRules.RequireWithin(input.Amount, input.TdsAmount, milestone.Amount - settled, "milestone");
        }

        if (input.ProofFileId is { } fileId && !await db.Files.AnyAsync(f => f.Id == fileId, ct))
            throw new NotFoundException("Photo");

        return new PaymentVersion
        {
            PaymentId = payment.Id,
            VersionNo = number,
            Amount = input.Amount,
            TdsAmount = input.TdsAmount,
            PaidOn = input.PaidOn,
            Mode = input.Mode,
            Reference = Clean(input.Reference),
            InvoiceId = input.InvoiceId,
            MilestoneId = input.MilestoneId,
            Notes = Clean(input.Notes),
            ProofFileId = input.ProofFileId,
            EditReason = reason,
            CreatedBy = userId,
        };
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
