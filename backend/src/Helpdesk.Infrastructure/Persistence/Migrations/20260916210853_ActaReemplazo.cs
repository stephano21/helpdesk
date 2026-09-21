using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helpdesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ActaReemplazo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReplacesActaId",
                table: "actas",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_actas_ReplacesActaId",
                table: "actas",
                column: "ReplacesActaId");

            migrationBuilder.AddForeignKey(
                name: "FK_actas_actas_ReplacesActaId",
                table: "actas",
                column: "ReplacesActaId",
                principalTable: "actas",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_actas_actas_ReplacesActaId",
                table: "actas");

            migrationBuilder.DropIndex(
                name: "IX_actas_ReplacesActaId",
                table: "actas");

            migrationBuilder.DropColumn(
                name: "ReplacesActaId",
                table: "actas");
        }
    }
}
