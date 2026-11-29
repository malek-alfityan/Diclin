using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddQueuePriorityAndInvoiceReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_WaitingQueueId_DentistId_Status_CheckedInAt",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_PatientId",
                table: "PatientInvoices");

            migrationBuilder.AlterColumn<DateTime>(
                name: "CheckedInAt",
                table: "QueueTickets",
                type: "datetime2",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime2");

            migrationBuilder.AddColumn<DateTime>(
                name: "ArrivalRequestedAt",
                table: "QueueTickets",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CheckedInByUserId",
                table: "QueueTickets",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EstimatedMinutes",
                table: "QueueTickets",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LeftReason",
                table: "QueueTickets",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PriorityTime",
                table: "QueueTickets",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AppointmentId",
                table: "PatientInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CreatedByUserId",
                table: "PatientInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DentistId",
                table: "PatientInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewStatus",
                table: "PatientInvoices",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "PatientInvoices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewedByUserId",
                table: "PatientInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_CheckedInByUserId",
                table: "QueueTickets",
                column: "CheckedInByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_WaitingQueueId_DentistId_Status_PriorityTime",
                table: "QueueTickets",
                columns: new[] { "WaitingQueueId", "DentistId", "Status", "PriorityTime" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_AppointmentId",
                table: "PatientInvoices",
                column: "AppointmentId");

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_CreatedByUserId",
                table: "PatientInvoices",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_DentistId_ReviewStatus",
                table: "PatientInvoices",
                columns: new[] { "DentistId", "ReviewStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_PatientId_DentistId_IssueDate",
                table: "PatientInvoices",
                columns: new[] { "PatientId", "DentistId", "IssueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_ReviewedByUserId",
                table: "PatientInvoices",
                column: "ReviewedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_PatientInvoices_Appointments_AppointmentId",
                table: "PatientInvoices",
                column: "AppointmentId",
                principalTable: "Appointments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PatientInvoices_Dentists_DentistId",
                table: "PatientInvoices",
                column: "DentistId",
                principalTable: "Dentists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PatientInvoices_Users_CreatedByUserId",
                table: "PatientInvoices",
                column: "CreatedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PatientInvoices_Users_ReviewedByUserId",
                table: "PatientInvoices",
                column: "ReviewedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_QueueTickets_Users_CheckedInByUserId",
                table: "QueueTickets",
                column: "CheckedInByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PatientInvoices_Appointments_AppointmentId",
                table: "PatientInvoices");

            migrationBuilder.DropForeignKey(
                name: "FK_PatientInvoices_Dentists_DentistId",
                table: "PatientInvoices");

            migrationBuilder.DropForeignKey(
                name: "FK_PatientInvoices_Users_CreatedByUserId",
                table: "PatientInvoices");

            migrationBuilder.DropForeignKey(
                name: "FK_PatientInvoices_Users_ReviewedByUserId",
                table: "PatientInvoices");

            migrationBuilder.DropForeignKey(
                name: "FK_QueueTickets_Users_CheckedInByUserId",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_CheckedInByUserId",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_WaitingQueueId_DentistId_Status_PriorityTime",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_AppointmentId",
                table: "PatientInvoices");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_CreatedByUserId",
                table: "PatientInvoices");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_DentistId_ReviewStatus",
                table: "PatientInvoices");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_PatientId_DentistId_IssueDate",
                table: "PatientInvoices");

            migrationBuilder.DropIndex(
                name: "IX_PatientInvoices_ReviewedByUserId",
                table: "PatientInvoices");

            migrationBuilder.DropColumn(
                name: "ArrivalRequestedAt",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "CheckedInByUserId",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "EstimatedMinutes",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "LeftReason",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "PriorityTime",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "AppointmentId",
                table: "PatientInvoices");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "PatientInvoices");

            migrationBuilder.DropColumn(
                name: "DentistId",
                table: "PatientInvoices");

            migrationBuilder.DropColumn(
                name: "ReviewStatus",
                table: "PatientInvoices");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "PatientInvoices");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "PatientInvoices");

            migrationBuilder.AlterColumn<DateTime>(
                name: "CheckedInAt",
                table: "QueueTickets",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_WaitingQueueId_DentistId_Status_CheckedInAt",
                table: "QueueTickets",
                columns: new[] { "WaitingQueueId", "DentistId", "Status", "CheckedInAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PatientInvoices_PatientId",
                table: "PatientInvoices",
                column: "PatientId");
        }
    }
}
