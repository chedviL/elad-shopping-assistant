using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Pgvector;

#nullable disable

namespace Shopping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CatalogSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attribute_definitions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    label_he = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    data_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    allowed_values = table.Column<string>(type: "jsonb", nullable: true),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    synonyms = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    is_filterable = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_searchable = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attribute_definitions", x => x.id);
                    table.CheckConstraint("ck_attribute_definitions_allowed_values", "(data_type IN ('enum', 'enum_list')) = (allowed_values IS NOT NULL) AND (allowed_values IS NULL OR jsonb_typeof(allowed_values) = 'array')");
                    table.CheckConstraint("ck_attribute_definitions_data_type", "data_type IN ('boolean', 'integer', 'decimal', 'text', 'enum', 'enum_list')");
                    table.CheckConstraint("ck_attribute_definitions_key_format", "key ~ '^[a-z][a-z0-9_]*$'");
                    table.CheckConstraint("ck_attribute_definitions_label_not_blank", "btrim(label_he) <> ''");
                    table.CheckConstraint("ck_attribute_definitions_synonyms_array", "jsonb_typeof(synonyms) = 'array'");
                    table.CheckConstraint("ck_attribute_definitions_unit_numeric_only", "unit IS NULL OR data_type IN ('integer', 'decimal')");
                });

            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    parent_id = table.Column<long>(type: "bigint", nullable: true),
                    slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name_he = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description_he = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    display_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    allowed_size_systems = table.Column<string[]>(type: "text[]", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.id);
                    table.CheckConstraint("ck_categories_display_order_non_negative", "display_order >= 0");
                    table.CheckConstraint("ck_categories_name_not_blank", "btrim(name_he) <> ''");
                    table.CheckConstraint("ck_categories_not_own_parent", "parent_id IS NULL OR parent_id <> id");
                    table.CheckConstraint("ck_categories_size_systems_supported", "allowed_size_systems IS NULL OR allowed_size_systems <@ ARRAY['clothing_alpha', 'clothing_eu', 'footwear_eu']::text[]");
                    table.CheckConstraint("ck_categories_slug_format", "slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
                    table.ForeignKey(
                        name: "fk_categories_parent_id",
                        column: x => x.parent_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "colors",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    name_he = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    color_family = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    hex_code = table.Column<string>(type: "character(7)", fixedLength: true, maxLength: 7, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_colors", x => x.id);
                    table.CheckConstraint("ck_colors_code_format", "code ~ '^[a-z][a-z0-9_]*$'");
                    table.CheckConstraint("ck_colors_family_format", "color_family ~ '^[a-z][a-z0-9_]*$'");
                    table.CheckConstraint("ck_colors_hex_format", "hex_code ~ '^#[0-9A-F]{6}$'");
                    table.CheckConstraint("ck_colors_name_not_blank", "btrim(name_he) <> ''");
                });

            migrationBuilder.CreateTable(
                name: "sizes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    label = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    size_system = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sizes", x => x.id);
                    table.CheckConstraint("ck_sizes_label_not_blank", "btrim(label) <> ''");
                    table.CheckConstraint("ck_sizes_sort_order_non_negative", "sort_order >= 0");
                    table.CheckConstraint("ck_sizes_system_supported", "size_system IN ('clothing_alpha', 'clothing_eu', 'footwear_eu')");
                });

            migrationBuilder.CreateTable(
                name: "category_attributes",
                columns: table => new
                {
                    category_id = table.Column<long>(type: "bigint", nullable: false),
                    attribute_id = table.Column<long>(type: "bigint", nullable: false),
                    is_required = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    display_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_category_attributes", x => new { x.category_id, x.attribute_id });
                    table.CheckConstraint("ck_category_attributes_display_order_non_negative", "display_order >= 0");
                    table.ForeignKey(
                        name: "fk_category_attributes_attribute_id",
                        column: x => x.attribute_id,
                        principalTable: "attribute_definitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_category_attributes_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "products",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    primary_category_id = table.Column<long>(type: "bigint", nullable: false),
                    name_he = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description_he = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    attributes = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_products", x => x.id);
                    table.CheckConstraint("ck_products_attributes_object", "jsonb_typeof(attributes) = 'object'");
                    table.CheckConstraint("ck_products_description_not_blank", "btrim(description_he) <> ''");
                    table.CheckConstraint("ck_products_name_not_blank", "btrim(name_he) <> ''");
                    table.CheckConstraint("ck_products_slug_format", "slug ~ '^[a-z0-9]+(-[a-z0-9]+)*$'");
                    table.ForeignKey(
                        name: "fk_products_primary_category_id",
                        column: x => x.primary_category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_categories",
                columns: table => new
                {
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    category_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_categories", x => new { x.product_id, x.category_id });
                    table.ForeignKey(
                        name: "fk_product_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_categories_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_images",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    color_id = table.Column<long>(type: "bigint", nullable: true),
                    storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    alt_text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_primary = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_images", x => x.id);
                    table.CheckConstraint("ck_product_images_alt_text_not_blank", "btrim(alt_text) <> ''");
                    table.CheckConstraint("ck_product_images_display_order_non_negative", "display_order >= 0");
                    table.CheckConstraint("ck_product_images_storage_key_relative", "storage_key ~ '^[a-z0-9][a-z0-9/_.-]*$' AND position('..' in storage_key) = 0 AND position('//' in storage_key) = 0");
                    table.ForeignKey(
                        name: "fk_product_images_color_id",
                        column: x => x.color_id,
                        principalTable: "colors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_images_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "product_search_documents",
                columns: table => new
                {
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    document_text = table.Column<string>(type: "character varying(16000)", maxLength: 16000, nullable: false),
                    content_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    embedding = table.Column<Vector>(type: "vector(768)", nullable: true),
                    embedding_model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    builder_version = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    embedded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    index_status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false, defaultValue: "pending")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_search_documents", x => x.product_id);
                    table.CheckConstraint("ck_product_search_documents_embedding_metadata", "(embedding IS NULL) = (embedding_model IS NULL) AND (embedding IS NULL) = (embedded_at IS NULL)");
                    table.CheckConstraint("ck_product_search_documents_embedding_non_zero", "embedding IS NULL OR vector_norm(embedding) > 0");
                    table.CheckConstraint("ck_product_search_documents_hash_format", "content_hash ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_product_search_documents_ready_has_embedding", "(index_status = 'ready') = (embedding IS NOT NULL)");
                    table.CheckConstraint("ck_product_search_documents_status", "index_status IN ('pending', 'ready', 'failed')");
                    table.CheckConstraint("ck_product_search_documents_text_not_blank", "btrim(document_text) <> ''");
                    table.ForeignKey(
                        name: "fk_product_search_documents_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "product_variants",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    product_id = table.Column<long>(type: "bigint", nullable: false),
                    sku = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    color_id = table.Column<long>(type: "bigint", nullable: true),
                    size_id = table.Column<long>(type: "bigint", nullable: true),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    sale_price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    stock_quantity = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_variants", x => x.id);
                    table.CheckConstraint("ck_product_variants_price_positive", "price > 0");
                    table.CheckConstraint("ck_product_variants_sale_price_valid", "sale_price IS NULL OR (sale_price > 0 AND sale_price <= price)");
                    table.CheckConstraint("ck_product_variants_sku_format", "sku ~ '^[A-Z0-9]+(-[A-Z0-9]+)*$'");
                    table.CheckConstraint("ck_product_variants_stock_non_negative", "stock_quantity >= 0");
                    table.ForeignKey(
                        name: "fk_product_variants_color_id",
                        column: x => x.color_id,
                        principalTable: "colors",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_variants_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_product_variants_size_id",
                        column: x => x.size_id,
                        principalTable: "sizes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_attribute_definitions_key",
                table: "attribute_definitions",
                column: "key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_categories_parent_id",
                table: "categories",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "ux_categories_slug",
                table: "categories",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_category_attributes_attribute_id",
                table: "category_attributes",
                column: "attribute_id");

            migrationBuilder.CreateIndex(
                name: "ux_colors_code",
                table: "colors",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_product_categories_category_id_product_id",
                table: "product_categories",
                columns: new[] { "category_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_images_product_id_display_order",
                table: "product_images",
                columns: new[] { "product_id", "display_order" });

            migrationBuilder.CreateIndex(
                name: "ux_product_images_one_primary",
                table: "product_images",
                column: "product_id",
                unique: true,
                filter: "is_primary");

            migrationBuilder.CreateIndex(
                name: "ux_product_images_storage_key",
                table: "product_images",
                column: "storage_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_product_variants_product_id_color_id_size_id",
                table: "product_variants",
                columns: new[] { "product_id", "color_id", "size_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "ux_product_variants_sku",
                table: "product_variants",
                column: "sku",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_products_primary_category_id",
                table: "products",
                column: "primary_category_id");

            migrationBuilder.CreateIndex(
                name: "ux_products_slug",
                table: "products",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_sizes_size_system_label",
                table: "sizes",
                columns: new[] { "size_system", "label" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_sizes_size_system_sort_order",
                table: "sizes",
                columns: new[] { "size_system", "sort_order" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "category_attributes");

            migrationBuilder.DropTable(
                name: "product_categories");

            migrationBuilder.DropTable(
                name: "product_images");

            migrationBuilder.DropTable(
                name: "product_search_documents");

            migrationBuilder.DropTable(
                name: "product_variants");

            migrationBuilder.DropTable(
                name: "attribute_definitions");

            migrationBuilder.DropTable(
                name: "colors");

            migrationBuilder.DropTable(
                name: "products");

            migrationBuilder.DropTable(
                name: "sizes");

            migrationBuilder.DropTable(
                name: "categories");
        }
    }
}
