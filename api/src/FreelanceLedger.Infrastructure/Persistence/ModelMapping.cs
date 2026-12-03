using FreelanceLedger.Domain.Audit;
using FreelanceLedger.Domain.Clients;
using FreelanceLedger.Domain.Common;
using FreelanceLedger.Domain.Identity;
using FreelanceLedger.Domain.Invoices;
using FreelanceLedger.Domain.Payments;
using FreelanceLedger.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FreelanceLedger.Infrastructure.Persistence;

internal static class ModelMapping
{
    public static void Apply(ModelBuilder model)
    {
        model.Entity<Tenant>(e =>
        {
            e.ToTable("tenants");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.BusinessName).HasMaxLength(200);
            e.Property(x => x.Address).HasMaxLength(500);
            e.Property(x => x.Pan).HasMaxLength(10);
            e.Property(x => x.Gstin).HasMaxLength(15);
            e.Property(x => x.UpiId).HasMaxLength(100);
            e.Property(x => x.BankDetails).HasMaxLength(500);
        });

        model.Entity<User>(e =>
        {
            Owned(e, "users");
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.DisplayName).HasMaxLength(200);
            e.HasIndex(x => x.Phone).IsUnique();
            e.HasIndex(x => x.Email).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_users_identifier", "phone IS NOT NULL OR email IS NOT NULL"));
        });

        model.Entity<OtpChallenge>(e =>
        {
            e.ToTable("otp_challenges");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Identifier).HasMaxLength(254);
            e.Property(x => x.CodeHash).HasMaxLength(64);
            e.Property(x => x.Ip).HasMaxLength(45);
            e.HasIndex(x => new { x.Identifier, x.CreatedAt });
        });

        model.Entity<RefreshToken>(e =>
        {
            Owned(e, "refresh_tokens");
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
            Link<RefreshToken, User>(e, nameof(RefreshToken.UserId));
        });

        model.Entity<Client>(e =>
        {
            Owned(e, "clients");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.HasIndex(x => new { x.TenantId, x.Name });
        });

        model.Entity<Project>(e =>
        {
            Owned(e, "projects");
            e.Property(x => x.Title).HasMaxLength(200);
            Link<Project, Client>(e, nameof(Project.ClientId));
            e.HasMany(x => x.Milestones).WithOne()
                .HasForeignKey(m => new { m.TenantId, m.ProjectId })
                .HasPrincipalKey(p => new { p.TenantId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Milestone>(e =>
        {
            Owned(e, "milestones");
            e.Property(x => x.Name).HasMaxLength(200);
        });

        model.Entity<Invoice>(e =>
        {
            Owned(e, "invoices");
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.FinancialYear).HasColumnName("fy").HasMaxLength(7);
            e.Property(x => x.Sequence).HasColumnName("seq");
            e.Property(x => x.TaxLabel).HasMaxLength(50);
            e.Property(x => x.TaxRate).HasPrecision(5, 2);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.VoidReason).HasMaxLength(500);
            e.Property(x => x.SellerSnapshot).HasColumnType("jsonb");
            e.Property(x => x.ClientSnapshot).HasColumnType("jsonb");
            e.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.FinancialYear, x.Sequence }).IsUnique();
            Link<Invoice, Client>(e, nameof(Invoice.ClientId));
            Link<Invoice, Project>(e, nameof(Invoice.ProjectId));
            Link<Invoice, Milestone>(e, nameof(Invoice.MilestoneId));
            e.HasMany(x => x.LineItems).WithOne()
                .HasForeignKey(l => new { l.TenantId, l.InvoiceId })
                .HasPrincipalKey(i => new { i.TenantId, i.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<InvoiceLineItem>(e =>
        {
            Owned(e, "invoice_line_items");
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Quantity).HasPrecision(10, 2);
        });

        model.Entity<InvoiceShareLink>(e =>
        {
            Owned(e, "invoice_share_links");
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
            Link<InvoiceShareLink, Invoice>(e, nameof(InvoiceShareLink.InvoiceId));
        });

        model.Entity<NumberSequence>(e =>
        {
            e.ToTable("number_sequences");
            e.Property(x => x.FinancialYear).HasColumnName("fy").HasMaxLength(7);
            e.HasKey(x => new { x.TenantId, x.Kind, x.FinancialYear });
            TenantKey(e);
        });

        model.Entity<Payment>(e =>
        {
            Owned(e, "payments");
            e.Property(x => x.VoidReason).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.ClientRequestId }).IsUnique();
            Link<Payment, Client>(e, nameof(Payment.ClientId));
            e.HasMany(x => x.Versions).WithOne()
                .HasForeignKey(v => new { v.TenantId, v.PaymentId })
                .HasPrincipalKey(p => new { p.TenantId, p.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<PaymentVersion>(e =>
        {
            Owned(e, "payment_versions");
            e.Property(x => x.Reference).HasMaxLength(100);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.EditReason).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.PaymentId, x.VersionNo }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.PaidOn });
            Link<PaymentVersion, Invoice>(e, nameof(PaymentVersion.InvoiceId));
            Link<PaymentVersion, Milestone>(e, nameof(PaymentVersion.MilestoneId));
            Link<PaymentVersion, StoredFile>(e, nameof(PaymentVersion.ProofFileId));
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_payment_versions_amount", "amount > 0 AND tds_amount >= 0");
                t.HasCheckConstraint("ck_payment_versions_target", "invoice_id IS NULL OR milestone_id IS NULL");
            });
        });

        model.Entity<StoredFile>(e =>
        {
            Owned(e, "files");
            e.Property(x => x.StorageKey).HasMaxLength(300);
            e.Property(x => x.OriginalName).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.Sha256).HasMaxLength(64);
        });

        model.Entity<Receipt>(e =>
        {
            Owned(e, "receipts");
            e.Property(x => x.Number).HasMaxLength(32);
            e.Property(x => x.FinancialYear).HasColumnName("fy").HasMaxLength(7);
            e.Property(x => x.Sequence).HasColumnName("seq");
            e.Property(x => x.VerifyCode).HasMaxLength(64);
            e.Property(x => x.SellerSnapshot).HasColumnType("jsonb");
            e.Property(x => x.ClientSnapshot).HasColumnType("jsonb");
            e.HasIndex(x => new { x.TenantId, x.PaymentId }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.FinancialYear, x.Sequence }).IsUnique();
            e.HasIndex(x => x.VerifyCode).IsUnique();
            Link<Receipt, Payment>(e, nameof(Receipt.PaymentId));
        });

        model.Entity<ConfirmationToken>(e =>
        {
            Owned(e, "confirmation_tokens");
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
            Link<ConfirmationToken, PaymentVersion>(e, nameof(ConfirmationToken.PaymentVersionId));
        });

        model.Entity<PaymentConfirmation>(e =>
        {
            Owned(e, "payment_confirmations");
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.UserAgent).HasMaxLength(500);
            e.HasIndex(x => new { x.TenantId, x.PaymentVersionId }).IsUnique();
            Link<PaymentConfirmation, PaymentVersion>(e, nameof(PaymentConfirmation.PaymentVersionId));
            Link<PaymentConfirmation, ConfirmationToken>(e, nameof(PaymentConfirmation.TokenId));
        });

        model.Entity<AuditEntry>(e =>
        {
            e.ToTable("audit_log");
            e.Property(x => x.Sequence).HasColumnName("seq");
            e.Property(x => x.Action).HasMaxLength(64);
            e.Property(x => x.EntityType).HasMaxLength(64);
            // Stored as text so the hashed bytes are exactly what is read back.
            e.Property(x => x.Before).HasColumnType("text");
            e.Property(x => x.After).HasColumnType("text");
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.UserAgent).HasMaxLength(500);
            e.Property(x => x.PreviousHash).HasMaxLength(64);
            e.Property(x => x.Hash).HasMaxLength(64);
            e.HasIndex(x => new { x.TenantId, x.Sequence }).IsUnique();
            e.HasIndex(x => new { x.TenantId, x.EntityType, x.EntityId });
            TenantKey(e);
        });
    }

    /// <summary>Table owned by a tenant, with (tenant_id, id) usable as a foreign key target.</summary>
    private static void Owned<T>(EntityTypeBuilder<T> e, string table) where T : Entity, ITenantOwned
    {
        e.ToTable(table);
        e.Property(x => x.Id).ValueGeneratedNever();
        e.HasAlternateKey(nameof(ITenantOwned.TenantId), nameof(Entity.Id));
        TenantKey(e);
    }

    private static void TenantKey<T>(EntityTypeBuilder<T> e) where T : class, ITenantOwned =>
        e.HasOne<Tenant>().WithMany().HasForeignKey(nameof(ITenantOwned.TenantId)).OnDelete(DeleteBehavior.Restrict);

    /// <summary>Composite foreign key, so a row can never point at another tenant's row.</summary>
    private static void Link<T, TTarget>(EntityTypeBuilder<T> e, string property)
        where T : class, ITenantOwned
        where TTarget : Entity, ITenantOwned =>
        e.HasOne<TTarget>().WithMany()
            .HasForeignKey(nameof(ITenantOwned.TenantId), property)
            .HasPrincipalKey(nameof(ITenantOwned.TenantId), nameof(Entity.Id))
            .OnDelete(DeleteBehavior.Restrict);
}
