using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace electrostoreAPI.Migrations
{
    /// <inheritdoc />
    public partial class LedstoreOtaUpdate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ledstore_platform_store",
                table: "Stores",
                type: "varchar(16)",
                maxLength: 16,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ledstore_version_store",
                table: "Stores",
                type: "varchar(32)",
                maxLength: 32,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ota_code_hash_store",
                table: "Stores",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<DateTime>(
                name: "ota_expires_at_store",
                table: "Stores",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ota_version_store",
                table: "Stores",
                type: "varchar(32)",
                maxLength: 32,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "LedstoreFirmwares",
                columns: table => new
                {
                    id_ledstore_firmware = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    version_ledstore_firmware = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    platform_ledstore_firmware = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    sha256_ledstore_firmware = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    size_ledstore_firmware = table.Column<long>(type: "bigint", nullable: false),
                    url_ledstore_firmware = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    created_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LedstoreFirmwares", x => x.id_ledstore_firmware);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_LedstoreFirmwares_version_ledstore_firmware_platform_ledstor~",
                table: "LedstoreFirmwares",
                columns: new[] { "version_ledstore_firmware", "platform_ledstore_firmware" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LedstoreFirmwares");

            migrationBuilder.DropColumn(
                name: "ledstore_platform_store",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ledstore_version_store",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ota_code_hash_store",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ota_expires_at_store",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ota_version_store",
                table: "Stores");
        }
    }
}
