using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PortalAgencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "realestate_portal_agencies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    TenantId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    Slug = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    NameAr = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    NameEn = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Phone = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: true),
                    Website = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                    BaseUrl = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    RemoteTenant = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    TokenUrl = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                    ClientId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    ProtectedSecret = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    Scope = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                    ListAgentUserId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false),
                    DefaultCurrency = table.Column<string>(type: "varchar(3)", maxLength: 3, nullable: false),
                    IntervalMinutes = table.Column<int>(type: "int", nullable: false),
                    Enabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    TakeDownPending = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AgreementVersion = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true),
                    AgreementBy = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: true),
                    AgreementAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_portal_agencies", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_portal_agencies_TenantId",
                table: "realestate_portal_agencies",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_portal_agencies_TenantId_Slug",
                table: "realestate_portal_agencies",
                columns: new[] { "TenantId", "Slug" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realestate_portal_agencies");
        }
    }
}
