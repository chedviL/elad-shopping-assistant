using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>
/// Inspects the PHYSICAL schema PostgreSQL ended up with (not the EF model), and proves the database
/// itself rejects invalid rows written behind the application's back.
/// </summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogSchemaTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await postgres.CatalogDatabaseAsync(nameof(CatalogSchemaTests));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public static readonly string[] CatalogTables =
    [
        "attribute_definitions", "categories", "category_attributes", "colors", "product_categories",
        "product_images", "product_search_documents", "product_variants", "products", "sizes",
    ];

    public static readonly string[] ConversationTables = ["conversation_messages", "conversations"];

    /// <summary>Phase 6: Identity's user tables (no roles), server-side sessions and the shared Data Protection key ring.</summary>
    public static readonly string[] AuthTables = ["auth_sessions", "data_protection_keys", "user_claims", "user_logins", "user_tokens", "users"];

    [Fact]
    public async Task All_ten_catalog_tables_exist_next_to_the_preserved_skeleton_table()
    {
        var tables = await _db.ListAsync<string>(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE' ORDER BY 1");
        // Next to the catalog: the public chat's conversations (G6) and the skeleton table.
        var expected = CatalogTables.Concat(ConversationTables).Concat(AuthTables).Append("skeleton_items").Append("__EFMigrationsHistory")
            .Order(StringComparer.Ordinal);
        Assert.Equal(expected, tables.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Expected_constraints_exist_physically()
    {
        var constraints = await _db.ListAsync<string>(
            "SELECT conname::text FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace WHERE n.nspname = 'public'");

        string[] expected =
        [
            "pk_products", "pk_product_categories", "pk_category_attributes", "pk_product_search_documents",
            "fk_categories_parent_id", "fk_products_primary_category_id", "fk_product_categories_category_id",
            "fk_product_categories_product_id", "fk_product_variants_product_id", "fk_product_variants_color_id",
            "fk_product_variants_size_id", "fk_product_images_product_id", "fk_product_images_color_id",
            "fk_category_attributes_category_id", "fk_category_attributes_attribute_id", "fk_product_search_documents_product_id",
            "ck_categories_not_own_parent", "ck_categories_slug_format", "ck_categories_size_systems_supported",
            "ck_products_attributes_object", "ck_product_variants_price_positive", "ck_product_variants_sale_price_valid",
            "ck_product_variants_stock_non_negative", "ck_product_variants_sku_format", "ck_colors_hex_format",
            "ck_sizes_system_supported", "ck_attribute_definitions_unit_supported", "ck_product_images_storage_key_relative", "ck_attribute_definitions_data_type",
            "ck_attribute_definitions_allowed_values", "ck_product_search_documents_status",
            "ck_product_search_documents_ready_has_embedding", "ck_product_search_documents_embedding_metadata",
            "ck_product_search_documents_embedding_non_zero", "ck_product_search_documents_hash_format",
        ];
        Assert.Empty(expected.Except(constraints));
    }

    [Fact]
    public async Task Foreign_keys_restrict_deletes_except_for_the_derived_search_document()
    {
        var rules = await _db.ListAsync<string>("""
            SELECT conname || '=' || confdeltype::text FROM pg_constraint
            WHERE contype = 'f' AND connamespace = 'public'::regnamespace AND conrelid::regclass::text <> 'skeleton_items'
            ORDER BY 1
            """);
        Assert.Equal(18, rules.Count);
        // Cascades only where the child is derived from or owned by its parent: a product's search document, a
        // conversation's messages, and everything a user owns (conversations, sessions, Identity's claims/logins/tokens).
        // Catalog keys restrict.
        string[] cascades =
        [
            "fk_product_search_documents_product_id=c", "fk_conversation_messages_conversation_id=c", "fk_conversations_user_id=c",
            "fk_auth_sessions_user_id=c", "fk_user_claims_user_id=c", "fk_user_logins_user_id=c", "fk_user_tokens_user_id=c",
        ];
        Assert.All(rules.Except(cascades), r => Assert.EndsWith("=r", r));
        Assert.Empty(cascades.Except(rules));
    }

    [Fact]
    public async Task Indexes_are_the_justified_set_with_the_required_special_forms()
    {
        var indexes = await _db.ListAsync<string>("""
            SELECT indexname || ' :: ' || indexdef FROM pg_indexes
            WHERE schemaname = 'public' AND tablename <> 'skeleton_items' AND tablename <> '__EFMigrationsHistory'
            ORDER BY 1
            """);
        var names = indexes.Select(i => i[..i.IndexOf(" :: ", StringComparison.Ordinal)]).ToList();

        string[] expected =
        [
            "ix_categories_parent_id", "ix_category_attributes_attribute_id", "ix_product_categories_category_id_product_id",
            "ix_product_images_product_id_display_order", "ix_products_primary_category_id",
            "pk_attribute_definitions", "pk_categories", "pk_category_attributes", "pk_colors", "pk_product_categories",
            "pk_product_images", "pk_product_search_documents", "pk_product_variants", "pk_products", "pk_sizes",
            "ux_attribute_definitions_key", "ux_categories_slug", "ux_colors_code", "ux_product_images_one_primary",
            "ux_product_images_storage_key", "ux_product_variants_product_id_color_id_size_id", "ux_product_variants_sku",
            "ux_products_slug", "ux_sizes_size_system_label", "ux_sizes_size_system_sort_order",
            // conversations (G6, Phase 6): history by user (keyset), ordered messages, idempotent client message ids
            "pk_conversations", "pk_conversation_messages", "ix_conversations_user_id_updated_at_id",
            // accounts (Phase 6): unique normalized email/user name, FK indexes, session lookup and expiry sweep
            "pk_users", "ux_users_normalized_email", "ux_users_normalized_user_name", "pk_user_claims", "ix_user_claims_user_id",
            "pk_user_logins", "ix_user_logins_user_id", "pk_user_tokens", "pk_auth_sessions", "ix_auth_sessions_user_id",
            "ix_auth_sessions_expires_at", "pk_data_protection_keys",
            "ux_conversation_messages_conversation_id_sequence_number",
            "ux_conversation_messages_conversation_id_client_message_id",
        ];
        Assert.Equal(expected.Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));

        Assert.Contains(indexes, i => i.StartsWith("ux_product_variants_product_id_color_id_size_id", StringComparison.Ordinal)
            && i.Contains("NULLS NOT DISTINCT", StringComparison.Ordinal));
        Assert.Contains(indexes, i => i.StartsWith("ux_product_images_one_primary", StringComparison.Ordinal)
            && i.Contains("WHERE is_primary", StringComparison.Ordinal));
        Assert.DoesNotContain(indexes, i => i.Contains("hnsw", StringComparison.OrdinalIgnoreCase) || i.Contains("ivfflat", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Embedding_column_is_vector_768_and_pgvector_is_installed()
    {
        Assert.Equal("vector(768)", await _db.ScalarAsync<string>("""
            SELECT format_type(atttypid, atttypmod) FROM pg_attribute
            WHERE attrelid = 'product_search_documents'::regclass AND attname = 'embedding'
            """));
        Assert.Equal(1L, await _db.ScalarAsync<long>("SELECT count(*) FROM pg_extension WHERE extname = 'vector'"));
    }

    // Every statement below bypasses the application. PostgreSQL must refuse it on its own.
    [Theory]
    [InlineData("23505", "ux_product_variants_sku", "INSERT INTO product_variants (product_id, sku, price, stock_quantity, is_active, updated_at) SELECT product_id, 'BAG-LHB-001', 10, 1, true, now() FROM product_variants WHERE sku = 'BAG-UWB-BLK'")]
    [InlineData("23505", "ux_product_variants_product_id_color_id_size_id", "INSERT INTO product_variants (product_id, sku, price, stock_quantity, is_active, updated_at) SELECT product_id, 'BAG-LHB-002', 10, 1, true, now() FROM product_variants WHERE sku = 'BAG-LHB-001'")]
    [InlineData("23514", "ck_product_variants_stock_non_negative", "UPDATE product_variants SET stock_quantity = -1 WHERE sku = 'BAG-LHB-001'")]
    [InlineData("23514", "ck_product_variants_price_positive", "UPDATE product_variants SET price = 0 WHERE sku = 'BAG-LHB-001'")]
    [InlineData("23514", "ck_product_variants_sale_price_valid", "UPDATE product_variants SET sale_price = price + 1 WHERE sku = 'BAG-LHB-001'")]
    [InlineData("23514", "ck_product_variants_sku_format", "UPDATE product_variants SET sku = 'bag lower' WHERE sku = 'BAG-LHB-001'")]
    [InlineData("23503", "fk_products_primary_category_id", "UPDATE products SET primary_category_id = -1 WHERE slug = 'leather-handbag'")]
    [InlineData("23503", "fk_product_variants_color_id", "UPDATE product_variants SET color_id = -1 WHERE sku = 'BAG-UWB-BLK'")]
    [InlineData("23505", "pk_product_categories", "INSERT INTO product_categories (product_id, category_id) SELECT product_id, category_id FROM product_categories LIMIT 1")]
    [InlineData("23505", "ux_product_images_one_primary", "UPDATE product_images SET is_primary = true WHERE storage_key = 'catalog/products/urban-work-backpack/navy.webp'")]
    [InlineData("23514", "ck_product_images_storage_key_relative", "UPDATE product_images SET storage_key = 'https://bucket/x.webp' WHERE storage_key = 'catalog/products/leather-handbag/main.webp'")]
    [InlineData("23514", "ck_categories_not_own_parent", "UPDATE categories SET parent_id = id WHERE slug = 'bags'")]
    [InlineData("23503", null, "DELETE FROM categories WHERE slug = 'handbags'")]
    [InlineData("23503", null, "DELETE FROM products WHERE slug = 'leather-handbag'")]
    [InlineData("23514", "ck_products_attributes_object", "UPDATE products SET attributes = '[]' WHERE slug = 'leather-handbag'")]
    [InlineData("23514", "ck_sizes_system_supported", "INSERT INTO sizes (label, size_system, sort_order) VALUES ('9', 'shoe_us', 1)")]
    [InlineData("23514", "ck_sizes_system_supported", "INSERT INTO sizes (label, size_system, sort_order) VALUES ('104', 'kids_us', 1)")]
    [InlineData("23514", "ck_categories_size_systems_supported", "UPDATE categories SET allowed_size_systems = ARRAY['kids_us'] WHERE slug = 'bags'")]
    [InlineData("23514", "ck_attribute_definitions_unit_supported", "UPDATE attribute_definitions SET unit = 'kg' WHERE key = 'capacity_liters'")]
    [InlineData("23514", "ck_attribute_definitions_unit_supported", "UPDATE attribute_definitions SET unit = 'ליטר' WHERE key = 'capacity_liters'")]
    [InlineData("23514", "ck_colors_hex_format", "INSERT INTO colors (code, name_he, color_family, hex_code) VALUES ('teal', 'טורקיז', 'blue', '#12345G')")]
    [InlineData("23514", "ck_attribute_definitions_allowed_values", "INSERT INTO attribute_definitions (key, label_he, description, data_type, synonyms, is_filterable, is_searchable, is_active) VALUES ('fit', 'גזרה', 'd', 'enum', '[]', true, true, true)")]
    [InlineData("23514", "ck_product_search_documents_ready_has_embedding", "UPDATE product_search_documents SET index_status = 'ready' WHERE product_id = (SELECT id FROM products WHERE slug = 'leather-handbag')")]
    [InlineData("23514", "ck_product_search_documents_embedding_non_zero", "UPDATE product_search_documents SET embedding = array_fill(0, ARRAY[768])::vector, embedding_model = 'm', embedded_at = now(), index_status = 'ready' WHERE product_id = (SELECT id FROM products WHERE slug = 'leather-handbag')")]
    [InlineData("23514", "ck_product_search_documents_embedding_metadata", "UPDATE product_search_documents SET embedding = array_fill(1, ARRAY[768])::vector, index_status = 'ready' WHERE product_id = (SELECT id FROM products WHERE slug = 'leather-handbag')")]
    [InlineData("22000", null, "UPDATE product_search_documents SET embedding = '[1,2,3]' WHERE product_id = (SELECT id FROM products WHERE slug = 'leather-handbag')")]
    public async Task Database_rejects_invalid_rows_written_outside_the_application(string sqlState, string? constraint, string sql) =>
        await DbRejects(_db, sqlState, constraint, sql);

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public async Task Pgvector_rejects_non_finite_values(string value)
    {
        var ex = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => _db.ExecuteAsync(
            $"SELECT ('[' || array_to_string(array_fill(1, ARRAY[767]), ',') || ',{value}]')::vector(768)"));
        Assert.StartsWith("22", ex.SqlState); // data exception class
    }
}
