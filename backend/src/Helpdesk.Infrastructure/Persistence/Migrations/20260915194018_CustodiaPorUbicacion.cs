using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helpdesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustodiaPorUbicacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LocationId",
                table: "assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "EmployeeId",
                table: "asset_assignments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "LocationId",
                table: "asset_assignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResponsibleEmployeeId",
                table: "asset_assignments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LocationId",
                table: "actas",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocationName",
                table: "actas",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "locations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResponsibleEmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_locations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_locations_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_locations_employees_ResponsibleEmployeeId",
                        column: x => x.ResponsibleEmployeeId,
                        principalTable: "employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_assets_LocationId",
                table: "assets",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_asset_assignments_LocationId_Status",
                table: "asset_assignments",
                columns: new[] { "LocationId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_asset_assignments_ResponsibleEmployeeId",
                table: "asset_assignments",
                column: "ResponsibleEmployeeId");

            migrationBuilder.AddCheckConstraint(
                name: "ck_asset_assignments_un_custodio",
                table: "asset_assignments",
                sql: "(\"EmployeeId\" IS NOT NULL) <> (\"LocationId\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_actas_LocationId",
                table: "actas",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_locations_CompanyId_Name",
                table: "locations",
                columns: new[] { "CompanyId", "Name" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_locations_ResponsibleEmployeeId",
                table: "locations",
                column: "ResponsibleEmployeeId");

            migrationBuilder.AddForeignKey(
                name: "FK_actas_locations_LocationId",
                table: "actas",
                column: "LocationId",
                principalTable: "locations",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_asset_assignments_employees_ResponsibleEmployeeId",
                table: "asset_assignments",
                column: "ResponsibleEmployeeId",
                principalTable: "employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_asset_assignments_locations_LocationId",
                table: "asset_assignments",
                column: "LocationId",
                principalTable: "locations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_assets_locations_LocationId",
                table: "assets",
                column: "LocationId",
                principalTable: "locations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Las ubicaciones que hasta ahora vivían como texto libre en la ficha del equipo pasan
            // a ser filas propias, una por cada valor distinto dentro de cada empresa, y cada
            // equipo queda apuntando a la suya. Sin esto la actualización perdería el dato de
            // dónde está cada cosa. Las variantes de escritura —«Sala de reuniones» y «sala
            // reuniones»— quedan como ubicaciones distintas a propósito: unificarlas es una
            // decisión de quien conoce la oficina, no de una migración.
            migrationBuilder.Sql("""
                INSERT INTO locations ("Id", "CompanyId", "Name", "Kind", "IsActive", "CreatedAt")
                SELECT gen_random_uuid(), d."CompanyId", d."Name", 0, true, now()
                FROM (
                    SELECT DISTINCT "CompanyId", btrim("Location") AS "Name"
                    FROM assets
                    WHERE "Location" IS NOT NULL AND btrim("Location") <> ''
                ) d;
                """);

            migrationBuilder.Sql("""
                UPDATE assets
                SET "LocationId" = l."Id"
                FROM locations l
                WHERE l."CompanyId" = assets."CompanyId"
                  AND l."Name" = btrim(assets."Location");
                """);

            migrationBuilder.DropColumn(
                name: "Location",
                table: "assets");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Volver atrás devuelve el nombre de la ubicación al texto libre del equipo, que es
            // todo lo que el esquema anterior sabía guardar.
            migrationBuilder.AddColumn<string>(
                name: "Location",
                table: "assets",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE assets
                SET "Location" = l."Name"
                FROM locations l
                WHERE l."Id" = assets."LocationId";
                """);

            // La custodia de área no existe en el esquema anterior: no hay dónde guardarla, así
            // que sus tenencias se cierran y los equipos vuelven a estar disponibles. Es pérdida
            // de información y por eso está aquí explícito, no escondido en un ALTER.
            migrationBuilder.Sql("""
                UPDATE assets SET "Status" = 0, "CurrentAssignmentId" = NULL
                WHERE "Status" = 7;
                DELETE FROM asset_assignments WHERE "LocationId" IS NOT NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_actas_locations_LocationId",
                table: "actas");

            migrationBuilder.DropForeignKey(
                name: "FK_asset_assignments_employees_ResponsibleEmployeeId",
                table: "asset_assignments");

            migrationBuilder.DropForeignKey(
                name: "FK_asset_assignments_locations_LocationId",
                table: "asset_assignments");

            migrationBuilder.DropForeignKey(
                name: "FK_assets_locations_LocationId",
                table: "assets");

            migrationBuilder.DropTable(
                name: "locations");

            migrationBuilder.DropIndex(
                name: "IX_assets_LocationId",
                table: "assets");

            migrationBuilder.DropIndex(
                name: "IX_asset_assignments_LocationId_Status",
                table: "asset_assignments");

            migrationBuilder.DropIndex(
                name: "IX_asset_assignments_ResponsibleEmployeeId",
                table: "asset_assignments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_asset_assignments_un_custodio",
                table: "asset_assignments");

            migrationBuilder.DropIndex(
                name: "IX_actas_LocationId",
                table: "actas");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "assets");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "asset_assignments");

            migrationBuilder.DropColumn(
                name: "ResponsibleEmployeeId",
                table: "asset_assignments");

            migrationBuilder.DropColumn(
                name: "LocationId",
                table: "actas");

            migrationBuilder.DropColumn(
                name: "LocationName",
                table: "actas");

            migrationBuilder.AlterColumn<Guid>(
                name: "EmployeeId",
                table: "asset_assignments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
