using System.Text.Json;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Infrastructure.Numbering;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Infrastructure.Invoices;

public sealed record LineDraft(string Description, decimal Quantity, decimal Rate);

public sealed record InvoiceDraft(
    Guid ClientId, Guid? ProjectId, Guid? MilestoneId, DateOnly IssueDate, DateOnly DueDate,
    string? TaxLabel, decimal? TaxRate, string? Notes, IReadOnlyList<LineDraft> Lines);

public sealed class InvoiceService(AppDbContext db, NumberAllocator numbers, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Json)!;

    public async Task<Invoice> CreateAsync(InvoiceDraft draft, CancellationToken ct)
    {
        var invoice = new Invoice { State = InvoiceState.Draft };
        await ApplyAsync(invoice, draft, ct);
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);
        return invoice;
    }

    public Task<Invoice> UpdateAsync(Guid id, InvoiceDraft draft, CancellationToken ct) => LockedAsync(id, async invoice =>
    {
        InvoiceRules.RequireDraft(invoice);
        var earlier = invoice.LineItems.ToList();
        foreach (var line in earlier) line.DeletedAt = clock.GetUtcNow(); // earlier lines are kept
        await ApplyAsync(invoice, draft, ct);
        return invoice;
    }, ct);

    public Task<Invoice> DeleteAsync(Guid id, CancellationToken ct) => LockedAsync(id, invoice =>
    {
        InvoiceRules.RequireDraft(invoice);
        invoice.DeletedAt = clock.GetUtcNow();
        return Task.FromResult(invoice);
    }, ct);

    /// <summary>Issues the invoice: assigns its number and freezes the seller and client details.</summary>
    public Task<Invoice> FinaliseAsync(Guid id, CancellationToken ct) => LockedAsync(id, async invoice =>
    {
        InvoiceRules.RequireDraft(invoice);
        InvoiceRules.Recalculate(invoice);
        if (invoice.Total <= 0) throw new DomainException("Add at least one line with an amount before issuing.");

        var account = await db.Tenants.AsNoTracking().SingleAsync(ct);
        var owner = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).FirstAsync(ct);
        var sellerName = account.BusinessName ?? owner.DisplayName
            ?? throw new DomainException("Add your name or business name in Settings before issuing an invoice.");
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == invoice.ClientId, ct)
                     ?? throw new DomainException("This invoice's client has been deleted.");

        var year = FinancialYear.Of(invoice.IssueDate);
        var sequence = await numbers.NextAsync(SequenceKind.Invoice, year, ct);
        invoice.FinancialYear = year.Label;
        invoice.Sequence = sequence;
        invoice.Number = DocumentNumbers.Invoice(year, sequence);
        invoice.SellerSnapshot = JsonSerializer.Serialize(new SellerSnapshot(
            sellerName, account.Address, account.Pan, account.Gstin, account.UpiId, account.BankDetails,
            owner.Email, owner.Phone), Json);
        invoice.ClientSnapshot = JsonSerializer.Serialize(new ClientSnapshot(client.Name, client.Phone, client.Email), Json);
        invoice.State = InvoiceState.Sent;
        invoice.FinalisedAt = clock.GetUtcNow();
        return invoice;
    }, ct);

    public Task<Invoice> VoidAsync(Guid id, string reason, CancellationToken ct) => LockedAsync(id, async invoice =>
    {
        if (invoice.State != InvoiceState.Sent) throw new DomainException("Only an issued invoice can be voided.");
        if (await InvoiceQueries.PaidAsync(db, id, ct) > 0)
            throw new DomainException("This invoice has payments. Void or move them first.");
        invoice.State = InvoiceState.Void;
        invoice.VoidedAt = clock.GetUtcNow();
        invoice.VoidReason = reason.Trim();

        var now = clock.GetUtcNow();
        await db.InvoiceShareLinks.Where(l => l.InvoiceId == id && l.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.RevokedAt, now), ct);
        return invoice;
    }, ct);

    public async Task<Invoice> DuplicateAsync(Guid id, CancellationToken ct)
    {
        var source = await db.Invoices.AsNoTracking().Include(i => i.LineItems).FirstOrDefaultAsync(i => i.Id == id, ct)
                     ?? throw new NotFoundException("Invoice");
        var today = IndiaTime.Today(clock);
        // The original may point at work that has since been deleted; the copy simply drops the link.
        var projectId = await db.Projects.AnyAsync(p => p.Id == source.ProjectId, ct) ? source.ProjectId : null;
        var milestoneId = projectId is not null && await db.Milestones.AnyAsync(m => m.Id == source.MilestoneId, ct)
            ? source.MilestoneId : null;
        return await CreateAsync(new InvoiceDraft(
            source.ClientId, projectId, milestoneId,
            today, today.AddDays(source.DueDate.DayNumber - source.IssueDate.DayNumber),
            source.TaxLabel, source.TaxRate, source.Notes,
            source.LineItems.OrderBy(l => l.Position).Select(l => new LineDraft(l.Description, l.Quantity, l.Rate)).ToList()), ct);
    }

    /// <summary>Runs a change while holding the ledger lock, so concurrent changes queue up.</summary>
    public async Task<Invoice> LockedAsync(Guid id, Func<Invoice, Task<Invoice>> change, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.LockLedgerAsync(ct);
        var invoice = await db.Invoices.Include(i => i.LineItems).FirstOrDefaultAsync(i => i.Id == id, ct)
                      ?? throw new NotFoundException("Invoice");
        var result = await change(invoice);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task ApplyAsync(Invoice invoice, InvoiceDraft draft, CancellationToken ct)
    {
        // The queries are tenant filtered, so another account's ids simply do not exist here.
        if (!await db.Clients.AnyAsync(c => c.Id == draft.ClientId, ct)) throw new NotFoundException("Client");
        var projectId = draft.ProjectId;
        if (draft.MilestoneId is { } milestoneId)
        {
            var milestone = await db.Milestones.AsNoTracking().FirstOrDefaultAsync(m => m.Id == milestoneId, ct)
                            ?? throw new NotFoundException("Milestone");
            if (projectId is { } chosen && chosen != milestone.ProjectId)
                throw new DomainException("That milestone belongs to another project.");
            projectId = milestone.ProjectId;
        }
        if (projectId is { } pid)
        {
            var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct)
                          ?? throw new NotFoundException("Project");
            if (project.ClientId != draft.ClientId) throw new DomainException("That project belongs to another client.");
        }

        invoice.ClientId = draft.ClientId;
        invoice.ProjectId = projectId;
        invoice.MilestoneId = draft.MilestoneId;
        invoice.IssueDate = draft.IssueDate;
        invoice.DueDate = draft.DueDate;
        invoice.TaxRate = draft.TaxRate is > 0 ? draft.TaxRate : null;
        invoice.TaxLabel = invoice.TaxRate is null ? null : draft.TaxLabel?.Trim();
        invoice.Notes = string.IsNullOrWhiteSpace(draft.Notes) ? null : draft.Notes.Trim();
        var lines = draft.Lines.Select((line, index) => new InvoiceLineItem
        {
            InvoiceId = invoice.Id,
            Description = line.Description.Trim(),
            Quantity = line.Quantity,
            Rate = line.Rate,
            Position = index,
        });
        invoice.LineItems.AddRange(lines.ToList());
        InvoiceRules.Recalculate(invoice);
    }
}
