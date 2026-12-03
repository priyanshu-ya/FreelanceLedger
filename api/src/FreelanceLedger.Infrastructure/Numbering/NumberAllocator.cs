using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FreelanceLedger.Infrastructure.Numbering;

public sealed class NumberAllocator(AppDbContext db, ITenantContext tenant)
{
    /// <summary>
    /// Takes the next number for a tenant and financial year. The counter row stays locked until the caller's
    /// transaction ends, so numbers are unique, and a rollback gives the number back.
    /// </summary>
    public async Task<int> NextAsync(SequenceKind kind, FinancialYear year, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Numbers must be taken inside a transaction.");
        var tenantId = tenant.TenantId ?? throw new TenantViolationException("No tenant is bound to this scope.");

        var values = await db.Database.SqlQuery<int>($"""
            INSERT INTO number_sequences (tenant_id, kind, fy, last_value)
            VALUES ({tenantId}, {kind.ToString()}, {year.Label}, 1)
            ON CONFLICT (tenant_id, kind, fy) DO UPDATE SET last_value = number_sequences.last_value + 1
            RETURNING last_value AS "Value"
            """).ToListAsync(ct);
        return values.Single();
    }
}
