using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDateIndexesForDashboards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Appointments_Status",
                table: "Appointments");

            migrationBuilder.CreateIndex(
                name: "IX_PatientPayments_PaidAt",
                table: "PatientPayments",
                column: "PaidAt")
                .Annotation("SqlServer:Include", new[] { "Amount", "PaymentMethod" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_DentistId_IssueDate",
                table: "PatientInvoices",
                columns: new[] { "DentistId", "IssueDate" })
                .Annotation("SqlServer:Include", new[] { "TotalAmount" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_IssueDate",
                table: "PatientInvoices",
                column: "IssueDate")
                .Annotation("SqlServer:Include", new[] { "TotalAmount", "DentistId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_Date",
                table: "Appointments",
                column: "Date")
                .Annotation("SqlServer:Include", new[] { "Status", "DentistId", "PatientId" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_Status_Date",
                table: "Appointments",
                columns: new[] { "Status", "Date" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PatientPayments_PaidAt",
                table: "PatientPayments");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_DentistId_IssueDate",
                table: "PatientInvoices");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_IssueDate",
                table: "PatientInvoices");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_Date",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_Status_Date",
                table: "Appointments");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_Status",
                table: "Appointments",
                column: "Status");
        }
    }
}
