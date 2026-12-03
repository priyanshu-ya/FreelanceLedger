using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Infrastructure.Persistence;

public static class Ledger
{
    /// <summary>
    /// Queues up all money-related writes of one account until the current transaction ends, so balance checks,
    /// numbering and the audit chain never race. The lock is re-entrant within a transaction.
    /// </summary>
    public static Task LockLedgerAsync(this AppDbContext db, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("The ledger lock needs a transaction.");
        var key = db.CurrentTenantId.ToString();
        return db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }
}
