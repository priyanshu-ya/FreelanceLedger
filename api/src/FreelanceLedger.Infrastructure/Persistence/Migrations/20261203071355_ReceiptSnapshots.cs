using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FreelanceLedger.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReceiptSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "client_snapshot",
                table: "receipts",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<string>(
                name: "seller_snapshot",
                table: "receipts",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "client_snapshot",
                table: "receipts");

            migrationBuilder.DropColumn(
                name: "seller_snapshot",
                table: "receipts");
        }
    }
}
