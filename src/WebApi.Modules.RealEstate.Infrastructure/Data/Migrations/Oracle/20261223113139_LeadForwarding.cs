using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class LeadForwarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ErasedAt",
                table: "realestate_leads",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ForwardAttempts",
                table: "realestate_leads",
                type: "NUMBER(10)",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ForwardError",
                table: "realestate_leads",
                type: "NVARCHAR2(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ForwardStatus",
                table: "realestate_leads",
                type: "NVARCHAR2(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ForwardedAt",
                table: "realestate_leads",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextForwardAt",
                table: "realestate_leads",
                type: "TIMESTAMP(7) WITH TIME ZONE",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceName",
                table: "realestate_leads",
                type: "NVARCHAR2(64)",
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
