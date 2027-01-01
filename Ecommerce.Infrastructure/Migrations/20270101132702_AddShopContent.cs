using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddShopContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shop_content",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    headline = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    footer_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    about_page = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    delivery_page = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    returns_page = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shop_content", x => x.id);
                    table.CheckConstraint("ck_shop_content_one_row", "id = '00000000-0000-0000-0000-000000000001'");
                });

            // The content every database starts with. Admins edit it afterwards. The text says nothing the shop doesn't do.
            // Dollar quotes need no escaping, and the line endings are the same however this file was checked out.
            migrationBuilder.Sql("""
                INSERT INTO shop_content (id, name, headline, footer_text, about_page, delivery_page, returns_page, created_on_utc)
                VALUES (
                    '00000000-0000-0000-0000-000000000001',
                    'Bondor',
                    'Good things for the rooms you live in',
                    'Bondor. Things for your home, your desk and the road. Cash on delivery in Bangladesh.',
                    $page$# About Bondor

                Bondor is an online shop for things you use at home, at your desk and on the road.

                - Prices are shown in taka in Bangladesh and in US dollars elsewhere.
                - In Bangladesh you can pay in cash when your order arrives.
                $page$,
                    $page$# Delivery

                In Bangladesh you can pay in cash when your order arrives.

                The delivery fee depends on where the order goes. You see it, and your total, before you place the order.
                $page$,
                    $page$# Returns and cancellations

                You can cancel an order you haven't paid for until it is packed.

                The shop does not take returns online yet.
                $page$,
                    now());
                """.ReplaceLineEndings("\n"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shop_content");
        }
    }
}
