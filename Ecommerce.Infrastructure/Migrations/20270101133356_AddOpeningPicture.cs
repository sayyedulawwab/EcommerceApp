using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ecommerce.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOpeningPicture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "opening_image_id",
                table: "shop_content",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "opening_phone_image_id",
                table: "shop_content",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "opening_tags",
                table: "shop_content",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.CreateTable(
                name: "shop_images",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    size_in_bytes = table.Column<long>(type: "bigint", nullable: false),
                    created_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_shop_images", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shop_images");

            migrationBuilder.DropColumn(
                name: "opening_image_id",
                table: "shop_content");

            migrationBuilder.DropColumn(
                name: "opening_phone_image_id",
                table: "shop_content");

            migrationBuilder.DropColumn(
                name: "opening_tags",
                table: "shop_content");
        }
    }
}
