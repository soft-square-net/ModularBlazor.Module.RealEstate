using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class LeadAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AssignedAt",
                schema: "realestate",
                table: "leads",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedBy",
                schema: "realestate",
                table: "leads",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedUserId",
                schema: "realestate",
                table: "leads",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_leads_TenantId_AssignedUserId",
                schema: "realestate",
                table: "leads",
                columns: new[] { "TenantId", "AssignedUserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_leads_TenantId_AssignedUserId",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "AssignedAt",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "AssignedBy",
                schema: "realestate",
                table: "leads");

            migrationBuilder.DropColumn(
                name: "AssignedUserId",
                schema: "realestate",
                table: "leads");
        }
    }
}
