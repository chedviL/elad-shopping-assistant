using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Shopping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSkeleton : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:vector", ",,");

            migrationBuilder.CreateTable(
                name: "skeleton_items",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false),
                    sku = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name_he = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description_he = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    stock_quantity = table.Column<int>(type: "integer", nullable: false),
                    embedding = table.Column<Vector>(type: "vector(768)", nullable: true),
                    embedding_model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    embedded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_skeleton_items", x => x.id);
                    table.CheckConstraint("ck_skeleton_items_price_positive", "price > 0");
                    table.CheckConstraint("ck_skeleton_items_stock_non_negative", "stock_quantity >= 0");
                });

            migrationBuilder.InsertData(
                table: "skeleton_items",
                columns: new[] { "id", "description_he", "embedded_at", "embedding", "embedding_model", "name_he", "price", "sku", "stock_quantity" },
                values: new object[,]
                {
                    { 1L, "תיק גב שחור עם תא מרופד למחשב נייד, מתאים ליום עבודה במשרד.", null, null, null, "תיק גב שחור לעבודה", 249.90m, "SKL-001", 7 },
                    { 2L, "נעלי ריצה קלות בצבע לבן עם סוליה גמישה לאימון יומיומי.", null, null, null, "נעלי ריצה לבנות", 289.00m, "SKL-002", 0 },
                    { 3L, "מעיל קל בצבע כחול עם ברדס. דוחה מים, מתאים לטפטוף קל.", null, null, null, "מעיל גשם כחול", 349.00m, "SKL-003", 3 },
                    { 4L, "צעיף חם ורך מצמר בצבע אפור לימי חורף קרים.", null, null, null, "צעיף צמר אפור", 119.00m, "SKL-004", 12 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_skeleton_items_sku",
                table: "skeleton_items",
                column: "sku",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "skeleton_items");
        }
    }
}
