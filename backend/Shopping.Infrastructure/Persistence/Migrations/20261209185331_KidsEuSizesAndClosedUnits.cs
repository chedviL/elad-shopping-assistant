using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shopping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KidsEuSizesAndClosedUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sizes_system_supported",
                table: "sizes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_categories_size_systems_supported",
                table: "categories");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sizes_system_supported",
                table: "sizes",
                sql: "size_system IN ('clothing_alpha', 'clothing_eu', 'footwear_eu', 'kids_eu')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_categories_size_systems_supported",
                table: "categories",
                sql: "allowed_size_systems IS NULL OR allowed_size_systems <@ ARRAY['clothing_alpha', 'clothing_eu', 'footwear_eu', 'kids_eu']::text[]");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attribute_definitions_unit_supported",
                table: "attribute_definitions",
                sql: "unit IS NULL OR unit IN ('cm', 'l', 'g', 'in')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sizes_system_supported",
                table: "sizes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_categories_size_systems_supported",
                table: "categories");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attribute_definitions_unit_supported",
                table: "attribute_definitions");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sizes_system_supported",
                table: "sizes",
                sql: "size_system IN ('clothing_alpha', 'clothing_eu', 'footwear_eu')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_categories_size_systems_supported",
                table: "categories",
                sql: "allowed_size_systems IS NULL OR allowed_size_systems <@ ARRAY['clothing_alpha', 'clothing_eu', 'footwear_eu']::text[]");
        }
    }
}
