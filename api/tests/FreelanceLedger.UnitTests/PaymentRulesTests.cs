using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Infrastructure.Auditing;
using FreelanceLedger.Infrastructure.Storage;

namespace FreelanceLedger.UnitTests;

public class PaymentRulesTests
{
    [Theory]
    [InlineData(600, 0, true)]
    [InlineData(540, 60, true)]
    [InlineData(540, 60.01, false)]
    [InlineData(600.01, 0, false)]
    public void Money_plus_tds_may_not_exceed_what_is_open(double amount, double tds, bool allowed)
    {
        var act = () => PaymentRules.RequireWithin((decimal)amount, (decimal)tds, 600m, "invoice");
        if (allowed) act();
        else Assert.Throws<DomainException>(act);
    }

    [Theory]
    [InlineData(PaymentMode.Cash, 199_999.99, 199_999.99, 0)]
    [InlineData(PaymentMode.Cash, 200_000, 10, 2)]
    [InlineData(PaymentMode.Cash, 10, 250_000, 2)]
    [InlineData(PaymentMode.Cash, 200_000, 200_000, 3)]
    [InlineData(PaymentMode.Upi, 900_000, 900_000, 0)]
    public void Large_cash_receipts_are_flagged(PaymentMode mode, double day, double work, int warnings) =>
        Assert.Equal(warnings, CashLimit.Warnings(mode, (decimal)day, (decimal)work).Count);

    [Fact]
    public void Photo_type_comes_from_the_bytes()
    {
        Assert.Equal("image/jpeg", ProofImage.Detect([0xFF, 0xD8, 0xFF, 0xE0])!.Value.ContentType);
        Assert.Equal("image/png", ProofImage.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])!.Value.ContentType);
        Assert.Equal("image/webp", ProofImage.Detect("RIFF0000WEBPxxxx"u8)!.Value.ContentType);
        Assert.Null(ProofImage.Detect("<svg onload=alert(1)>"u8));
        Assert.Null(ProofImage.Detect([]));
    }

    [Fact]
    public void Any_change_to_an_audit_entry_changes_its_hash()
    {
        var entry = new Domain.Audit.AuditEntry
        {
            TenantId = Guid.NewGuid(), Sequence = 1, OccurredAt = DateTimeOffset.UnixEpoch, Action = "payment.created",
            EntityType = "payment", EntityId = Guid.NewGuid(), After = "{\"amount\":500}",
            PreviousHash = AuditTrail.Genesis, Hash = "",
        };
        var original = AuditTrail.Hash(entry);
        entry.After = "{\"amount\":501}";
        Assert.NotEqual(original, AuditTrail.Hash(entry));
    }
}
