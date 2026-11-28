using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class QueuePositionCheckIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_WaitingQueueId_TicketNumber",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "LastIssuedNumber",
                table: "WaitingQueues");

            migrationBuilder.DropColumn(
                name: "Prefix",
                table: "WaitingQueues");

            migrationBuilder.DropColumn(
                name: "StartNumber",
                table: "WaitingQueues");

            migrationBuilder.DropColumn(
                name: "TicketNumber",
                table: "QueueTickets");

            migrationBuilder.RenameColumn(
                name: "ArrivedAt",
                table: "QueueTickets",
                newName: "CheckedInAt");

            migrationBuilder.AddColumn<string>(
                name: "CheckInCode",
                table: "WaitingQueues",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CheckInMethod",
                table: "QueueTickets",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "DentistId",
                table: "QueueTickets",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_WaitingQueues_CheckInCode",
                table: "WaitingQueues",
                column: "CheckInCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_DentistId",
                table: "QueueTickets",
                column: "DentistId");

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_WaitingQueueId_DentistId_Status_CheckedInAt",
                table: "QueueTickets",
                columns: new[] { "WaitingQueueId", "DentistId", "Status", "CheckedInAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_QueueTickets_Dentists_DentistId",
                table: "QueueTickets",
                column: "DentistId",
                principalTable: "Dentists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QueueTickets_Dentists_DentistId",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_WaitingQueues_CheckInCode",
                table: "WaitingQueues");

            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_DentistId",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_WaitingQueueId_DentistId_Status_CheckedInAt",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "CheckInCode",
                table: "WaitingQueues");

            migrationBuilder.DropColumn(
                name: "CheckInMethod",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "DentistId",
                table: "QueueTickets");

            migrationBuilder.RenameColumn(
                name: "CheckedInAt",
                table: "QueueTickets",
                newName: "ArrivedAt");

            migrationBuilder.AddColumn<int>(
                name: "LastIssuedNumber",
                table: "WaitingQueues",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Prefix",
                table: "WaitingQueues",
                type: "nvarchar(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "StartNumber",
                table: "WaitingQueues",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TicketNumber",
                table: "QueueTickets",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_WaitingQueueId_TicketNumber",
                table: "QueueTickets",
                columns: new[] { "WaitingQueueId", "TicketNumber" },
                unique: true);
        }
    }
}
