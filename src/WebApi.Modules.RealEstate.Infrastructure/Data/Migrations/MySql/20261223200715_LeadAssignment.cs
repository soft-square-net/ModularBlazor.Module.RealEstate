using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class LeadAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AssignedAt",
                table: "realestate_leads",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedBy",
                table: "realestate_leads",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssignedUserId",
                table: "realestate_leads",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_leads_TenantId_AssignedUserId",
                table: "realestate_leads",
                columns: new[] { "TenantId", "AssignedUserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_realestate_leads_TenantId_AssignedUserId",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "AssignedAt",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "AssignedBy",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "AssignedUserId",
                table: "realestate_leads");
        }
    }
}
