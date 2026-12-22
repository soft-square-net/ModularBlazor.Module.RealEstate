using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Leads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "realestate_leads",
                columns: table => new
                {
                    Id = table.Column<int>(type: "NUMBER(10)", nullable: false)
                        .Annotation("Oracle:Identity", "START WITH 1 INCREMENT BY 1"),
                    TenantId = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    ListingId = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    AgentKey = table.Column<string>(type: "NVARCHAR2(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "NVARCHAR2(16)", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    Phone = table.Column<string>(type: "NVARCHAR2(32)", maxLength: 32, nullable: true),
                    Email = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                    Message = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true),
                    ConsentText = table.Column<string>(type: "NVARCHAR2(600)", maxLength: 600, nullable: false),
                    Language = table.Column<string>(type: "NVARCHAR2(8)", maxLength: 8, nullable: false),
                    ConsentAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Note = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    Version = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_realestate_leads", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_realestate_leads_ExpiresAt",
                table: "realestate_leads",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_leads_ListingId",
                table: "realestate_leads",
                column: "ListingId");

            migrationBuilder.CreateIndex(
                name: "IX_realestate_leads_TenantId",
                table: "realestate_leads",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "realestate_leads");
        }
    }
}
