using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProductMarketPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "price_currency",
                table: "products",
                type: "text",
                nullable: true,
                defaultValue: "BDT",
                oldClrType: typeof(string),
                oldType: "text",
                oldDefaultValue: "BDT");

            migrationBuilder.AlterColumn<decimal>(
                name: "price_amount",
                table: "products",
                type: "numeric(18,2)",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)");

            migrationBuilder.AddColumn<decimal>(
                name: "price_bdt",
                table: "products",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "price_usd",
                table: "products",
                type: "numeric(18,2)",
                nullable: true);

            // Each existing price goes to the column of its currency. The old columns stay as they are.
            // A stored 0.00 (a price below 0.005, rounded by the column) is not a valid price, so it isn't copied.
            migrationBuilder.Sql("UPDATE products SET price_bdt = price_amount WHERE price_currency = 'BDT' AND price_amount > 0;");
            migrationBuilder.Sql("UPDATE products SET price_usd = price_amount WHERE price_currency = 'USD' AND price_amount > 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "price_bdt",
                table: "products");

            migrationBuilder.DropColumn(
                name: "price_usd",
                table: "products");

            migrationBuilder.AlterColumn<string>(
                name: "price_currency",
                table: "products",
                type: "text",
                nullable: false,
                defaultValue: "BDT",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true,
                oldDefaultValue: "BDT");

            migrationBuilder.AlterColumn<decimal>(
                name: "price_amount",
                table: "products",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldNullable: true);
        }
    }
}
