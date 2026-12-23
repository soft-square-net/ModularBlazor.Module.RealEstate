using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace soft.square.net.WebApi.Modules.RealEstate.Infrastructure.Data.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PictureCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CopyAgreementAt",
                table: "realestate_portal_agencies",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CopyAgreementBy",
                table: "realestate_portal_agencies",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CopyAgreementVersion",
                table: "realestate_portal_agencies",
                type: "varchar(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CopyCleanupPending",
                table: "realestate_portal_agencies",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CopyPictures",
                table: "realestate_portal_agencies",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ContentHash",
                table: "realestate_listing_media",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CopyTries",
                table: "realestate_listing_media",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SourceUrl",
                table: "realestate_listing_media",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PicturesAt",
                table: "realestate_import_states",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PicturesCopied",
                table: "realestate_import_states",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PicturesFailed",
                table: "realestate_import_states",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PicturesSkipped",
                table: "realestate_import_states",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_realestate_listing_media_ContentHash",
                table: "realestate_listing_media",
                column: "ContentHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_realestate_listing_media_ContentHash",
                table: "realestate_listing_media");

            migrationBuilder.DropColumn(
                name: "CopyAgreementAt",
                table: "realestate_portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyAgreementBy",
                table: "realestate_portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyAgreementVersion",
                table: "realestate_portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyCleanupPending",
                table: "realestate_portal_agencies");

            migrationBuilder.DropColumn(
                name: "CopyPictures",
                table: "realestate_portal_agencies");

            migrationBuilder.DropColumn(
                name: "ContentHash",
                table: "realestate_listing_media");

            migrationBuilder.DropColumn(
                name: "CopyTries",
                table: "realestate_listing_media");

            migrationBuilder.DropColumn(
                name: "SourceUrl",
                table: "realestate_listing_media");

            migrationBuilder.DropColumn(
                name: "PicturesAt",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "PicturesCopied",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "PicturesFailed",
                table: "realestate_import_states");

            migrationBuilder.DropColumn(
                name: "PicturesSkipped",
                table: "realestate_import_states");
        }
    }
}
