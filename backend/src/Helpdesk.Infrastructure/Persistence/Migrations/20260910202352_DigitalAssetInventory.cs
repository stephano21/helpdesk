using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Helpdesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DigitalAssetInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "digital_asset_types",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Icon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    IsContainer = table.Column<bool>(type: "boolean", nullable: false),
                    IdentifierLabel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_digital_asset_types", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "digital_assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Identifier = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Provider = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Region = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Environment = table.Column<int>(type: "integer", nullable: false),
                    IsPaid = table.Column<bool>(type: "boolean", nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    BillingCycle = table.Column<int>(type: "integer", nullable: false),
                    RenewsAt = table.Column<DateOnly>(type: "date", nullable: true),
                    PaymentMethod = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    OwnerEmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Attributes = table.Column<string>(type: "jsonb", nullable: true),
                    Path = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Depth = table.Column<int>(type: "integer", nullable: false),
                    SearchText = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_digital_assets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_digital_assets_companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "companies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_digital_assets_digital_asset_types_TypeId",
                        column: x => x.TypeId,
                        principalTable: "digital_asset_types",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_digital_assets_digital_assets_ParentId",
                        column: x => x.ParentId,
                        principalTable: "digital_assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_digital_assets_employees_OwnerEmployeeId",
                        column: x => x.OwnerEmployeeId,
                        principalTable: "employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "digital_asset_credentials",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Username = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SecretEncrypted = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    HasTwoFactor = table.Column<bool>(type: "boolean", nullable: false),
                    TwoFactorNotes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RotatedAt = table.Column<DateOnly>(type: "date", nullable: true),
                    ExpiresAt = table.Column<DateOnly>(type: "date", nullable: true),
                    RevealCount = table.Column<int>(type: "integer", nullable: false),
                    LastRevealedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRevealedBy = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_digital_asset_credentials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_digital_asset_credentials_digital_assets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "digital_assets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_digital_asset_credentials_AssetId",
                table: "digital_asset_credentials",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_digital_asset_types_Code",
                table: "digital_asset_types",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_CompanyId_ParentId",
                table: "digital_assets",
                columns: new[] { "CompanyId", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_CompanyId_RenewsAt",
                table: "digital_assets",
                columns: new[] { "CompanyId", "RenewsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_CompanyId_TypeId",
                table: "digital_assets",
                columns: new[] { "CompanyId", "TypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_OwnerEmployeeId",
                table: "digital_assets",
                column: "OwnerEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_ParentId",
                table: "digital_assets",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_SearchText",
                table: "digital_assets",
                column: "SearchText");

            migrationBuilder.CreateIndex(
                name: "IX_digital_assets_TypeId",
                table: "digital_assets",
                column: "TypeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "digital_asset_credentials");

            migrationBuilder.DropTable(
                name: "digital_assets");

            migrationBuilder.DropTable(
                name: "digital_asset_types");
        }
    }
}
