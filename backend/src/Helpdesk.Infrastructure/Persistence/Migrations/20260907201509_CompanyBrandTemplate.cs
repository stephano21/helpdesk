using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helpdesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyBrandTemplate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ActaHeaderStyle",
                table: "companies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "TitleColor",
                table: "companies",
                type: "character varying(9)",
                maxLength: 9,
                nullable: false,
                defaultValue: "");

            // Los colores originales se tomaron de las actas en docs/actas/: ICARGY imprime una
            // banda azul marino con el título en celeste, EFACTURITY va sin banda y en morado.
            // Las empresas sembradas ya existen, así que se corrigen aquí y no en el seeder.
            migrationBuilder.Sql("""
                UPDATE companies SET "TitleColor" = "PrimaryColor" WHERE "TitleColor" = '';

                UPDATE companies
                SET "PrimaryColor" = '#1F497D', "TitleColor" = '#0090E8', "ActaHeaderStyle" = 0
                WHERE "Code" = 'IC';

                UPDATE companies
                SET "PrimaryColor" = '#502078', "TitleColor" = '#502078', "ActaHeaderStyle" = 1
                WHERE "Code" = 'EF';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActaHeaderStyle",
                table: "companies");

            migrationBuilder.DropColumn(
                name: "TitleColor",
                table: "companies");
        }
    }
}
