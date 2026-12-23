using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class LeadForwarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ErasedAt",
                table: "realestate_leads",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ForwardAttempts",
                table: "realestate_leads",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ForwardError",
                table: "realestate_leads",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForwardStatus",
                table: "realestate_leads",
                type: "varchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTime>(
                name: "ForwardedAt",
                table: "realestate_leads",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextForwardAt",
                table: "realestate_leads",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                table: "realestate_leads",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_leads_TenantId_ForwardStatus_NextForwardAt",
                table: "realestate_leads",
                columns: new[] { "TenantId", "ForwardStatus", "NextForwardAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_realestate_leads_TenantId_ForwardStatus_NextForwardAt",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "ErasedAt",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "ForwardAttempts",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "ForwardError",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "ForwardStatus",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "ForwardedAt",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "NextForwardAt",
                table: "realestate_leads");

            migrationBuilder.DropColumn(
                name: "SourceName",
                table: "realestate_leads");
        }
    }
}
