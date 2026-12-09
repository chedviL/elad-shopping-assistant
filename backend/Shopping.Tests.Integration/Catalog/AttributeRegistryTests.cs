using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Tests.Integration.Infrastructure;
using static Shopping.Tests.Integration.Catalog.CatalogTestKit;

namespace Shopping.Tests.Integration.Catalog;

/// <summary>Typed dynamic attributes: registry, inheritance and validation against a real database.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class AttributeRegistryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private CatalogDatabase _db = null!;

    public async ValueTask InitializeAsync() => _db = await postgres.CatalogDatabaseAsync(nameof(AttributeRegistryTests));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private Task Products(Func<ProductService, Task> work) => _db.RunAsync(work);
    private Task Registry(Func<AttributeRegistryService, Task> work) => _db.RunAsync(work);
    private Task<IReadOnlyList<EffectiveAttributeInfo>> Effective(string category) =>
        _db.RunAsync<AttributeRegistryService, IReadOnlyList<EffectiveAttributeInfo>>(r => r.GetEffectiveAttributesAsync(category, Ct));

    private Task CreateBackpack(string json, bool publish = true) => Products(s => s.CreateAsync(
        Backpack(Unique("bp"), json, publish, new VariantInput(UniqueSku("BP"), "black", null, null, 100m, null, 1)), Ct));

    [Theory]
    [InlineData("unknown_attribute", """{"material": "nylon", "laptop_compartment": true, "sparkle": true}""")]
    [InlineData("attribute_not_applicable", """{"material": "nylon", "laptop_compartment": true, "hood": true}""")]
    [InlineData("invalid_attribute_value", """{"material": "nylon", "laptop_compartment": "yes"}""")]
    [InlineData("invalid_attribute_value", """{"material": "nylon", "laptop_compartment": true, "capacity_liters": "20 l"}""")]
    [InlineData("invalid_attribute_value", """{"material": "nylon", "laptop_compartment": true, "compartments": 2.5}""")]
    [InlineData("invalid_enum_value", """{"material": "plastic", "laptop_compartment": true}""")]
    [InlineData("invalid_enum_value", """{"material": "nylon", "laptop_compartment": true, "intended_use": ["work", "gym"]}""")]
    [InlineData("missing_required_attribute", """{"material": "nylon"}""")]
    public async Task Invalid_attributes_are_rejected(string code, string json) =>
        await Rejects(code, () => CreateBackpack(json));

    [Fact]
    public async Task Required_attributes_are_checked_at_publication_not_for_drafts()
    {
        var slug = Unique("draft-bp");
        await Products(s => s.CreateAsync(Backpack(slug, """{"material": "nylon"}""", false,
            new VariantInput(UniqueSku("DB"), "black", null, null, 100m, null, 1)), Ct));
        await Rejects("missing_required_attribute", () => Products(s => s.PublishAsync(slug, Ct)));

        await Products(s => s.SetAttributesAsync(slug, AttributeJson.Parse("""{"material": "nylon", "laptop_compartment": false}"""), Ct));
        await Products(s => s.PublishAsync(slug, Ct)); // false is a known value and satisfies "required"
        Assert.True(await _db.ScalarAsync<bool>("SELECT is_active FROM products WHERE slug = $1", slug));
    }

    [Fact]
    public async Task Ancestor_attributes_are_inherited()
    {
        var backpacks = await Effective("backpacks");
        Assert.Equal("bags", backpacks.Single(a => a.Key == "material").DeclaredInCategory);
        Assert.Equal("backpacks", backpacks.Single(a => a.Key == "laptop_compartment").DeclaredInCategory);
        Assert.Equal(["material", "laptop_compartment", "closure_type", "compartments", "capacity_liters", "waterproof", "water_resistant", "intended_use"],
            backpacks.Select(a => a.Key));
    }

    [Fact]
    public async Task Conflicting_inherited_links_resolve_deterministically()
    {
        // material: optional (order 10) at footwear, required (order 5) at running-shoes.
        var running = (await Effective("running-shoes")).Single(a => a.Key == "material");
        Assert.True(running.IsRequired);
        Assert.Equal(5, running.DisplayOrder);
        Assert.Equal("running-shoes", running.DeclaredInCategory);

        var boots = (await Effective("boots")).Single(a => a.Key == "material");
        Assert.False(boots.IsRequired);
        Assert.Equal(10, boots.DisplayOrder);
    }

    [Fact]
    public async Task Shared_attributes_resolve_to_the_same_definition_across_categories()
    {
        foreach (var category in new[] { "backpacks", "boots", "outerwear" })
        {
            var waterproof = (await Effective(category)).Single(a => a.Key == "waterproof");
            Assert.Equal("עמיד למים", waterproof.LabelHe);
            Assert.Equal("boolean", waterproof.DataType);
        }
        Assert.Empty(await Effective("travel")); // a discovery category adds no attributes
    }

    [Fact]
    public async Task Missing_value_is_stored_and_rendered_differently_from_false()
    {
        // urban-work-backpack: waterproof=false (known). leather-handbag: no waterproof key (unknown).
        Assert.Equal("false", await _db.ScalarAsync<string>("SELECT attributes->>'waterproof' FROM products WHERE slug = 'urban-work-backpack'"));
        Assert.False(await _db.ScalarAsync<bool>("SELECT attributes ? 'waterproof' FROM products WHERE slug = 'leather-handbag'"));

        var backpackDoc = await DocumentText("urban-work-backpack");
        var handbagDoc = await DocumentText("leather-handbag");
        Assert.Contains("עמיד למים: לא", backpackDoc);
        Assert.DoesNotContain("עמיד למים", handbagDoc);
    }

    [Fact]
    public async Task Registry_and_category_changes_cannot_silently_invalidate_products()
    {
        // A new requirement that a published product does not meet.
        await Rejects("change_would_invalidate_products", () => Registry(r => r.AssignAsync("handbags", "intended_use", true, 60, Ct)));
        // Removing an attribute that products still use.
        await Rejects("change_would_invalidate_products", () => Registry(r => r.UnassignAsync("backpacks", "laptop_compartment", Ct)));
        // Removing an enum value that products still use.
        await Rejects("change_would_invalidate_products", () => Registry(r => r.SetAllowedValuesAsync("material",
            [new AllowedValue("leather", "עור"), new AllowedValue("nylon", "ניילון")], Ct)));
        // Retiring an attribute in use.
        await Rejects("attribute_in_use", () => Registry(r => r.DeactivateAsync("hood", Ct)));
        // Moving a product to a category whose schema does not have its attributes.
        await Rejects("attribute_not_applicable", () => Products(s => s.ChangePrimaryCategoryAsync("urban-work-backpack", "handbags", Ct)));

        Assert.Equal(0L, await _db.ScalarAsync<long>("""
            SELECT count(*) FROM category_attributes ca JOIN categories c ON c.id = ca.category_id
            JOIN attribute_definitions a ON a.id = ca.attribute_id WHERE c.slug = 'handbags' AND a.key = 'intended_use'
            """));
    }

    [Fact]
    public async Task Compatible_registry_changes_are_applied()
    {
        var key = "strap_" + Guid.NewGuid().ToString("N")[..6];
        await Registry(r => r.CreateDefinitionAsync(new CreateAttributeCommand(key, "רצועה", "Strap type", "enum",
            [new AllowedValue("adjustable", "מתכווננת")], null, null, true, true), Ct));
        await Registry(r => r.AssignAsync("bags", key, false, 70, Ct)); // optional: existing products stay valid
        Assert.Contains(await Effective("handbags"), a => a.Key == key);

        await Registry(r => r.UnassignAsync("bags", key, Ct));
        await Registry(r => r.DeactivateAsync(key, Ct));
        Assert.DoesNotContain(await Effective("handbags"), a => a.Key == key);
    }

    [Fact]
    public async Task Null_and_non_object_attribute_json_are_rejected_before_reaching_the_database()
    {
        await Rejects("null_attribute_value", () => CreateBackpack("""{"material": "nylon", "laptop_compartment": null}"""));
        await Rejects("attributes_not_object", () => CreateBackpack("""["material"]"""));
    }

    private Task<string> DocumentText(string slug) => _db.ScalarAsync<string>(
        "SELECT d.document_text FROM product_search_documents d JOIN products p ON p.id = d.product_id WHERE p.slug = $1", slug);
}
