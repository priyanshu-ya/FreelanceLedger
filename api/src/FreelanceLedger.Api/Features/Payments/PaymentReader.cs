using FreelanceLedger.Api.Features.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Documents;
using FreelanceLedger.Infrastructure.Invoices;
using FreelanceLedger.Infrastructure.Payments;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Api.Features.Payments;

public sealed class PaymentReader(AppDbContext db, TimeProvider clock, IConfiguration config)
{
    /// <summary>What each version was paid towards, as a short label.</summary>
    public async Task<Dictionary<Guid, string?>> LabelsAsync(IReadOnlyCollection<PaymentVersion> versions, CancellationToken ct)
    {
        var invoiceIds = versions.Where(v => v.InvoiceId != null).Select(v => v.InvoiceId!.Value).Distinct().ToList();
        var milestoneIds = versions.Where(v => v.MilestoneId != null).Select(v => v.MilestoneId!.Value).Distinct().ToList();
        var invoices = await db.Invoices.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter])
            .Where(i => invoiceIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number, ct);
        var milestones = await db.Milestones.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter])
            .Where(m => milestoneIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name, ct);
        return versions.ToDictionary(v => v.Id, v =>
            v.InvoiceId is { } i ? "Invoice " + invoices[i]
            : v.MilestoneId is { } m ? "Milestone: " + milestones[m]
            : null);
    }

    public async Task<PaymentDto> ReadAsync(Guid id, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
                      ?? throw new NotFoundException("Payment");
        var versions = await db.PaymentVersions.AsNoTracking().Where(v => v.PaymentId == id)
            .OrderByDescending(v => v.VersionNo).ToListAsync(ct);
        var versionIds = versions.Select(v => v.Id).ToList();
        var confirmations = await db.PaymentConfirmations.AsNoTracking()
            .Where(c => versionIds.Contains(c.PaymentVersionId)).ToDictionaryAsync(c => c.PaymentVersionId, ct);
        var labels = await LabelsAsync(versions, ct);
        var current = versions.Single(v => v.VersionNo == payment.CurrentVersionNo);
        var receipt = await db.Receipts.AsNoTracking().SingleAsync(r => r.PaymentId == id, ct);
        var client = await db.Clients.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).AsNoTracking()
            .SingleAsync(c => c.Id == payment.ClientId, ct);
        var now = clock.GetUtcNow();
        var linkExpires = await db.ConfirmationTokens
            .Where(t => t.PaymentVersionId == current.Id && t.UsedAt == null && t.RevokedAt == null && t.ExpiresAt > now)
            .Select(t => (DateTimeOffset?)t.ExpiresAt).FirstOrDefaultAsync(ct);
        var confirmation = confirmations.GetValueOrDefault(current.Id);

        VersionDto ToDto(PaymentVersion v) => new(
            v.VersionNo, v.Amount, v.TdsAmount, v.PaidOn, v.Mode, v.Reference, v.InvoiceId, v.MilestoneId, labels[v.Id],
            v.Notes, v.ProofFileId, v.EditReason, v.CreatedAt, confirmations.GetValueOrDefault(v.Id)?.ConfirmedAt);

        return new(payment.Id, receipt.Number, client.Id, client.Name, client.Phone,
            State(payment.VoidedAt, confirmation is not null), payment.VoidedAt, payment.VoidReason, ToDto(current),
            confirmation is null ? null : new(confirmation.ConfirmedAt, confirmation.Ip, confirmation.UserAgent),
            linkExpires, payment.VoidedAt is null ? await CashWarningsAsync(payment.ClientId, current, ct) : [],
            versions.Select(ToDto).ToList());
    }

    public static PaymentState State(DateTimeOffset? voidedAt, bool confirmed) =>
        voidedAt is not null ? PaymentState.Void : confirmed ? PaymentState.Confirmed : PaymentState.Unconfirmed;

    private async Task<IReadOnlyList<string>> CashWarningsAsync(Guid clientId, PaymentVersion version, CancellationToken ct)
    {
        if (version.Mode != PaymentMode.Cash) return [];
        var cash = db.Current().Where(x => x.Payment.VoidedAt == null && x.Version.Mode == PaymentMode.Cash);
        var sameDay = await cash.Where(x => x.Payment.ClientId == clientId && x.Version.PaidOn == version.PaidOn)
            .SumAsync(x => (decimal?)x.Version.Amount, ct) ?? 0;
        var sameWork = version.InvoiceId is { } i
            ? await cash.Where(x => x.Version.InvoiceId == i).SumAsync(x => (decimal?)x.Version.Amount, ct) ?? 0
            : version.MilestoneId is { } m
                ? await cash.Where(x => x.Version.MilestoneId == m).SumAsync(x => (decimal?)x.Version.Amount, ct) ?? 0
                : version.Amount;
        return CashLimit.Warnings(version.Mode, sameDay, sameWork);
    }

    public async Task<ReceiptPdfModel> ReceiptAsync(Guid paymentId, CancellationToken ct)
    {
        var row = await db.Current().AsNoTracking().FirstOrDefaultAsync(x => x.Payment.Id == paymentId, ct)
                  ?? throw new NotFoundException("Payment");
        var receipt = await db.Receipts.AsNoTracking().SingleAsync(r => r.PaymentId == paymentId, ct);
        var confirmedAt = await db.PaymentConfirmations.Where(c => c.PaymentVersionId == row.Version.Id)
            .Select(c => (DateTimeOffset?)c.ConfirmedAt).FirstOrDefaultAsync(ct);
        var labels = await LabelsAsync([row.Version], ct);
        // The address printed on receipts comes from configuration, never from the incoming request.
        var site = config["App:PublicUrl"]!.TrimEnd('/');
        return new(receipt.Number,
            InvoiceService.Read<SellerSnapshot>(receipt.SellerSnapshot),
            InvoiceService.Read<ClientSnapshot>(receipt.ClientSnapshot),
            row.Version, labels[row.Version.Id], confirmedAt, row.Payment.VoidedAt, row.Payment.VoidReason,
            $"{site}/v#{receipt.VerifyCode}");
    }

    public async Task<IReadOnlyList<PaymentTarget>> TargetsAsync(Guid clientId, CancellationToken ct)
    {
        // A deleted client's payments can still be corrected, so its targets can still be listed.
        if (!await db.Clients.IgnoreQueryFilters([AppDbContext.SoftDeleteFilter]).AnyAsync(c => c.Id == clientId, ct))
            throw new NotFoundException("Client");
        var invoices = await db.Invoices.AsNoTracking()
            .Where(i => i.ClientId == clientId && i.State == InvoiceState.Sent)
            .OrderBy(i => i.DueDate).WithPaid(db).Where(x => x.Paid < x.Invoice.Total).Take(100).ToListAsync(ct);
        var targets = invoices.Select(x =>
            new PaymentTarget(x.Invoice.Id, null, $"Invoice {x.Invoice.Number}", x.Invoice.Total - x.Paid)).ToList();

        var milestones = await (
            from m in db.Milestones.AsNoTracking()
            join p in db.Projects on m.ProjectId equals p.Id
            where p.ClientId == clientId && !db.Invoices.Any(i => i.MilestoneId == m.Id && i.State == InvoiceState.Sent)
            orderby p.CreatedAt, m.Position
            select new { m.Id, m.Name, m.Amount, p.Title }).Take(100).ToListAsync(ct);
        foreach (var m in milestones)
        {
            var open = m.Amount - await PaymentQueries.SettledAsync(db, null, m.Id, null, ct);
            if (open > 0) targets.Add(new(null, m.Id, $"{m.Title}: {m.Name}", open));
        }
        return targets;
    }
}
