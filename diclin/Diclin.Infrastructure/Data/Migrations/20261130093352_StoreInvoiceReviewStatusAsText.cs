using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class StoreInvoiceReviewStatusAsText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ReviewStatus",
                table: "PatientInvoices",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            // Existing rows: the numbers become the enum names (stored as text like every other status)
            migrationBuilder.Sql(
                "UPDATE PatientInvoices SET ReviewStatus = CASE ReviewStatus " +
                "WHEN '0' THEN 'NotRequired' WHEN '1' THEN 'PendingReview' WHEN '2' THEN 'Reviewed' ELSE ReviewStatus END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to numbers before the column becomes int again
            migrationBuilder.Sql(
                "UPDATE PatientInvoices SET ReviewStatus = CASE ReviewStatus " +
                "WHEN 'NotRequired' THEN '0' WHEN 'PendingReview' THEN '1' WHEN 'Reviewed' THEN '2' ELSE '0' END");

            migrationBuilder.AlterColumn<int>(
                name: "ReviewStatus",
                table: "PatientInvoices",
                type: "int",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(30)",
                oldMaxLength: 30);
        }
    }
}
