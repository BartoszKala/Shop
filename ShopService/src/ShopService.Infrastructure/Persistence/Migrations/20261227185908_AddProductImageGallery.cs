using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductImageGallery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ImageUrls",
                table: "Products",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000001"),
                column: "ImageUrls",
                value: "[\"/images/products/sluchawki-bezprzewodowe.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000002"),
                column: "ImageUrls",
                value: "[\"/images/products/smartfon-128gb.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000003"),
                column: "ImageUrls",
                value: "[\"/images/products/ladowarka-usbc-65w.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000004"),
                column: "ImageUrls",
                value: "[\"/images/products/wiedzmin-ostatnie-zyczenie.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000005"),
                column: "ImageUrls",
                value: "[\"/images/products/czysty-kod.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000006"),
                column: "ImageUrls",
                value: "[\"/images/products/pan-tadeusz.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000007"),
                column: "ImageUrls",
                value: "[\"/images/products/ekspres-przelewowy.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000008"),
                column: "ImageUrls",
                value: "[\"/images/products/zestaw-narzedzi-ogrodowych.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000009"),
                column: "ImageUrls",
                value: "[\"/images/products/lampka-biurkowa-led.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000010"),
                column: "ImageUrls",
                value: "[\"/images/products/mata-do-jogi.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000011"),
                column: "ImageUrls",
                value: "[\"/images/products/hantle-2x5kg.jpg\"]");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000012"),
                column: "ImageUrls",
                value: "[\"/images/products/bidon-750ml.jpg\"]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageUrls",
                table: "Products");
        }
    }
}
