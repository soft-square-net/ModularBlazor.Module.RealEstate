using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class PictureCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CopyAgreementAt",
                schema: "realestate",
                table: "portal_agencies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CopyAgreementBy",
                schema: "realestate",
                table: "portal_agencies",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CopyAgreementVersion",
                schema: "realestate",
                table: "portal_agencies",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CopyCleanupPending",
                schema: "realestate",
                table: "portal_agencies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CopyPictures",
                schema: "realestate",
                table: "portal_agencies",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ContentHash",
                schema: "realestate",
                table: "listing_media",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CopyTries",
                schema: "realestate",
                table: "listing_media",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SourceUrl",
                schema: "realestate",
                table: "listing_media",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PicturesAt",
                schema: "realestate",
                table: "import_states",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PicturesCopied",
                schema: "realestate",
                table: "import_states",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PicturesFailed",
                schema: "realestate",
                table: "import_states",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PicturesSkipped",
                schema: "realestate",
                table: "import_states",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_listing_media_ContentHash",
                schema: "realestate",
                table: "listing_media",
                column: "ContentHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_listing_media_ContentHash",
                schema: "realestate",
                table: "listing_media");

            migrationBuilder.DropColumn(
                name: "CopyAgreementAt",
                schema: "realestate",
                table: "portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyAgreementBy",
                schema: "realestate",
                table: "portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyAgreementVersion",
                schema: "realestate",
                table: "portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyCleanupPending",
                schema: "realestate",
                table: "portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyPictures",
                schema: "realestate",
                table: "portal_agencies");

            migrationBuilder.DropColumn(
                name: "ContentHash",
                schema: "realestate",
                table: "listing_media");

            migrationBuilder.DropColumn(
                name: "CopyTries",
                schema: "realestate",
                table: "listing_media");

            migrationBuilder.DropColumn(
                name: "SourceUrl",
                schema: "realestate",
                table: "listing_media");

            migrationBuilder.DropColumn(
                name: "PicturesAt",
                schema: "realestate",
                table: "import_states");

            migrationBuilder.DropColumn(
                name: "PicturesCopied",
                schema: "realestate",
                table: "import_states");

            migrationBuilder.DropColumn(
                name: "PicturesFailed",
                schema: "realestate",
                table: "import_states");

            migrationBuilder.DropColumn(
                name: "PicturesSkipped",
                schema: "realestate",
                table: "import_states");
        }
    }
}
