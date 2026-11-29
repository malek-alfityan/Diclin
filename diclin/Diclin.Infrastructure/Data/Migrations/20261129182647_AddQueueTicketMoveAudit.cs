using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddQueueTicketMoveAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MoveReason",
                table: "QueueTickets",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MovedAt",
                table: "QueueTickets",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MovedByUserId",
                table: "QueueTickets",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_QueueTickets_MovedByUserId",
                table: "QueueTickets",
                column: "MovedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_QueueTickets_Users_MovedByUserId",
                table: "QueueTickets",
                column: "MovedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QueueTickets_Users_MovedByUserId",
                table: "QueueTickets");

            migrationBuilder.DropIndex(
                name: "IX_QueueTickets_MovedByUserId",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "MoveReason",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "MovedAt",
                table: "QueueTickets");

            migrationBuilder.DropColumn(
                name: "MovedByUserId",
                table: "QueueTickets");
        }
    }
}
