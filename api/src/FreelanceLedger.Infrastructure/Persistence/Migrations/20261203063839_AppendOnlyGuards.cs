using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FreelanceLedger.Infrastructure.Persistence.Migrations
{
    /// <summary>History is protected by the database itself, not only by application code.</summary>
    public partial class AppendOnlyGuards : Migration
    {
        private static readonly string[] AppendOnly = ["payment_versions", "payment_confirmations", "receipts", "audit_log"];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION reject_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION '% on % is not allowed: records are permanent', TG_OP, TG_TABLE_NAME
                        USING ERRCODE = 'restrict_violation';
                END $$;
                """);

            foreach (var table in AppendOnly)
                migrationBuilder.Sql($"""
                    CREATE TRIGGER {table}_append_only BEFORE UPDATE OR DELETE ON {table}
                        FOR EACH ROW EXECUTE FUNCTION reject_change();
                    CREATE TRIGGER {table}_no_truncate BEFORE TRUNCATE ON {table}
                        FOR EACH STATEMENT EXECUTE FUNCTION reject_change();
                    """);

            migrationBuilder.Sql("""
                CREATE TRIGGER payments_no_delete BEFORE DELETE ON payments
                    FOR EACH ROW EXECUTE FUNCTION reject_change();
                CREATE TRIGGER payments_no_truncate BEFORE TRUNCATE ON payments
                    FOR EACH STATEMENT EXECUTE FUNCTION reject_change();

                -- A payment may advance its version or be voided once. Nothing else about it may change.
                CREATE FUNCTION guard_payment_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW.id <> OLD.id OR NEW.tenant_id <> OLD.tenant_id OR NEW.client_id <> OLD.client_id
                       OR NEW.client_request_id <> OLD.client_request_id OR NEW.created_at <> OLD.created_at
                       OR NEW.current_version_no < OLD.current_version_no
                       OR OLD.voided_at IS NOT NULL THEN
                        RAISE EXCEPTION 'This change to a payment is not allowed' USING ERRCODE = 'restrict_violation';
                    END IF;
                    IF NEW.voided_at IS NOT NULL AND coalesce(btrim(NEW.void_reason), '') = '' THEN
                        RAISE EXCEPTION 'Voiding a payment needs a reason' USING ERRCODE = 'check_violation';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_guard_update BEFORE UPDATE ON payments
                    FOR EACH ROW EXECUTE FUNCTION guard_payment_update();
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in AppendOnly)
                migrationBuilder.Sql($"""
                    DROP TRIGGER {table}_append_only ON {table};
                    DROP TRIGGER {table}_no_truncate ON {table};
                    """);

            migrationBuilder.Sql("""
                DROP TRIGGER payments_no_delete ON payments;
                DROP TRIGGER payments_no_truncate ON payments;
                DROP TRIGGER payments_guard_update ON payments;
                DROP FUNCTION guard_payment_update();
                DROP FUNCTION reject_change();
                """);
        }
    }
}
