using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderDeliverySteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The code no longer knows statuses 2 (StockConfirmed) and 3 (Paid). No release set them, so a row with
            // one was changed by hand: stop here, with nothing changed, so someone looks at it.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM orders WHERE status IN (2, 3)) THEN
                        RAISE EXCEPTION 'Some orders have status 2 or 3, which this release removes. Give them another status, then run the migration again.';
                    END IF;
                END $$;
                """);

            migrationBuilder.AddColumn<DateTime>(
                name: "delivered_on_utc",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "packed_on_utc",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "paid_on_utc",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "shipped_on_utc",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "delivered_on_utc",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "packed_on_utc",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "paid_on_utc",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "shipped_on_utc",
                table: "orders");
        }
    }
}
