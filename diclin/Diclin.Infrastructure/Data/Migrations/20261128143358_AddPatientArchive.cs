using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Diclin.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPatientArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "Patients",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "Patients",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArchivedByUserId",
                table: "Patients",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "Patients",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Patients_ArchivedByUserId",
                table: "Patients",
                column: "ArchivedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Patients_IsArchived",
                table: "Patients",
                column: "IsArchived");

            migrationBuilder.AddForeignKey(
                name: "FK_Patients_Users_ArchivedByUserId",
                table: "Patients",
                column: "ArchivedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Patients_Users_ArchivedByUserId",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_ArchivedByUserId",
                table: "Patients");

            migrationBuilder.DropIndex(
                name: "IX_Patients_IsArchived",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "Patients");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                table: "Patients");
        }
    }
}
