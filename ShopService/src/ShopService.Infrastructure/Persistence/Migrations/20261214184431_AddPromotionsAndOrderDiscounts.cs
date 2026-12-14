using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopService.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPromotionsAndOrderDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PromotionCode",
                table: "Products",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PromotionDiscountPercent",
                table: "Products",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PromotionEndsAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PromotionStartsAt",
                table: "Products",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PromotionType",
                table: "Products",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<decimal>(
                name: "AdminDiscount",
                table: "Orders",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AdminDiscountReason",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AppliedPromoCode",
                table: "Orders",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Subtotal",
                table: "Orders",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("UPDATE \"Orders\" SET \"Subtotal\" = \"Total\" WHERE \"Subtotal\" = 0;");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000001"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000002"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000003"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000004"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000005"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000006"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000007"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000008"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000009"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000010"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000011"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: new Guid("019a5a10-0000-7000-9000-000000000012"),
                columns: new[] { "PromotionCode", "PromotionDiscountPercent", "PromotionEndsAt", "PromotionStartsAt" },
                values: new object[] { null, null, null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PromotionCode",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PromotionDiscountPercent",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PromotionEndsAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PromotionStartsAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PromotionType",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "AdminDiscount",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "AdminDiscountReason",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "AppliedPromoCode",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "Subtotal",
                table: "Orders");
        }
    }
}
