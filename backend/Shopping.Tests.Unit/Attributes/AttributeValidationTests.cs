using Shopping.Application.Catalog;
using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;
using static Shopping.Tests.Unit.TestData;

namespace Shopping.Tests.Unit.Attributes;

public sealed class AttributeValidationTests
{
    private static readonly CatalogSnapshot Snapshot = TestData.Snapshot();

    private static IReadOnlyList<AttributeViolation> Validate(long categoryId, ProductAttributes values, bool complete = false) =>
        AttributeValidator.Validate(values, Snapshot.DefinitionsByKey, Snapshot.EffectiveAttributes(categoryId), complete);

    private static string SingleCode(long categoryId, ProductAttributes values, bool complete = false) =>
        Assert.Single(Validate(categoryId, values, complete)).Code;

    [Fact]
    public void Ancestor_attributes_are_inherited_by_descendants()
    {
        var keys = Snapshot.EffectiveAttributes(2).Select(e => e.Definition.Key).ToList();
        Assert.Equal(["material", "laptop_compartment", "compartments", "capacity_liters", "waterproof", "intended_use", "notes"], keys);
    }

    [Fact]
    public void Inherited_requirement_is_never_weakened_and_nearest_display_order_wins()
    {
        // material: optional (order 10) at footwear, required (order 5) at running-shoes.
        var atRunning = Snapshot.EffectiveAttributes(4).Single(e => e.Definition.Key == "material");
        Assert.True(atRunning.IsRequired);
        Assert.Equal(5, atRunning.DisplayOrder);
        Assert.Equal(4, atRunning.DeclaringCategoryId);
        Assert.False(Snapshot.EffectiveAttributes(3).Single(e => e.Definition.Key == "material").IsRequired);

        // A descendant marking an inherited required attribute optional cannot weaken it.
        var weakened = Snapshot.Links.Append(new CategoryAttribute(2, 10, isRequired: false, displayOrder: 1));
        var resolved = AttributeInheritance.Resolve(Snapshot.Tree, 2, weakened, Snapshot.DefinitionsById)
            .Single(e => e.Definition.Key == "material");
        Assert.True(resolved.IsRequired);
        Assert.Equal(1, resolved.DisplayOrder);
    }

    [Fact]
    public void Shared_definitions_resolve_in_every_category_that_links_them()
    {
        Assert.Contains(Snapshot.EffectiveAttributes(2), e => e.Definition.Key == "waterproof");
        Assert.Contains(Snapshot.EffectiveAttributes(4), e => e.Definition.Key == "waterproof");
        Assert.Same(
            Snapshot.EffectiveAttributes(2).Single(e => e.Definition.Key == "waterproof").Definition,
            Snapshot.EffectiveAttributes(4).Single(e => e.Definition.Key == "waterproof").Definition);
    }

    [Fact]
    public void Additional_categories_never_add_attributes()
    {
        Assert.Empty(Snapshot.EffectiveAttributes(5)); // travel: discovery only
    }

    [Fact]
    public void Unknown_attribute_is_rejected() =>
        Assert.Equal("unknown_attribute", SingleCode(2, Attrs(("color_name", AttributeValue.Of("red")))));

    [Fact]
    public void Attribute_of_another_category_is_rejected() =>
        Assert.Equal("attribute_not_applicable", SingleCode(4, Attrs(("material", AttributeValue.Of("mesh")), ("laptop_compartment", AttributeValue.Of(true)))));

    [Fact]
    public void Inactive_attribute_is_rejected()
    {
        var definitions = Snapshot.Definitions.Select(d => d.Key == "notes" ? Clone(d, deactivate: true) : d)
            .ToDictionary(d => d.Key);
        var violations = AttributeValidator.Validate(Attrs(("notes", AttributeValue.Of("x"))), definitions, Snapshot.EffectiveAttributes(2), false);
        Assert.Equal("inactive_attribute", Assert.Single(violations).Code);
    }

    [Theory]
    [MemberData(nameof(WrongTypes))]
    public void Values_must_match_the_declared_type(string key, AttributeValue value) =>
        Assert.Equal("invalid_attribute_value", SingleCode(2, Attrs(("material", AttributeValue.Of("nylon")), (key, value))));

    public static TheoryData<string, AttributeValue> WrongTypes() => new()
    {
        { "waterproof", AttributeValue.Of("true") },        // string, not boolean
        { "compartments", AttributeValue.Of(2.5m) },        // fraction for integer
        { "compartments", AttributeValue.Of("3") },         // string for integer
        { "capacity_liters", AttributeValue.Of("20 l") },   // unit must not be embedded in the value
        { "intended_use", AttributeValue.Of("work") },      // scalar for enum_list
        { "intended_use", AttributeValue.Of(Array.Empty<string>()) },
        { "intended_use", AttributeValue.Of(["work", "work"]) },
        { "notes", AttributeValue.Of("   ") },
    };

    [Fact]
    public void Enum_values_must_be_allowed()
    {
        Assert.Equal("invalid_enum_value", SingleCode(2, Attrs(("material", AttributeValue.Of("plastic")))));
        Assert.Equal("invalid_enum_value", SingleCode(2, Attrs(("material", AttributeValue.Of("nylon")), ("intended_use", AttributeValue.Of(["work", "gym"])))));
    }

    [Fact]
    public void Required_attributes_are_enforced_only_for_publication()
    {
        var draft = Attrs(("material", AttributeValue.Of("nylon")));
        Assert.Empty(Validate(2, draft));
        Assert.Equal("missing_required_attribute", SingleCode(2, draft, complete: true)); // laptop_compartment
        Assert.Empty(Validate(2, draft.With("laptop_compartment", AttributeValue.Of(false)), complete: true));
    }

    [Fact]
    public void Missing_is_distinct_from_false()
    {
        // false satisfies "required" (it is known); a missing key does not (it is unknown).
        var withFalse = Attrs(("material", AttributeValue.Of("nylon")), ("laptop_compartment", AttributeValue.Of(false)));
        Assert.Empty(Validate(2, withFalse, complete: true));
        Assert.NotEqual(withFalse, withFalse.Without("laptop_compartment"));
        Assert.Null(withFalse.Get("waterproof"));
    }

    [Fact]
    public void Valid_values_pass_and_numbers_are_normalized()
    {
        var values = Attrs(
            ("material", AttributeValue.Of("nylon")), ("laptop_compartment", AttributeValue.Of(true)),
            ("compartments", AttributeValue.Of(3.00m)), ("capacity_liters", AttributeValue.Of(22.50m)),
            ("intended_use", AttributeValue.Of(["work", "travel"])), ("notes", AttributeValue.Of("הערה")));
        Assert.Empty(Validate(2, values, complete: true));
        Assert.Equal("3", values.Get("compartments")!.ToString());
        Assert.Equal("22.5", values.Get("capacity_liters")!.ToString());
    }

    [Fact]
    public void Definitions_validate_their_own_shape()
    {
        string Code(Action a) => Assert.Throws<DomainRuleException>(a).Code;
        Assert.Equal("invalid_allowed_values", Code(() => new AttributeDefinition("x", "x", "d", AttributeDataType.Enum, [], null, null, true, true)));
        Assert.Equal("invalid_allowed_values", Code(() => new AttributeDefinition("x", "x", "d", AttributeDataType.Boolean, [new("a", "א")], null, null, true, true)));
        Assert.Equal("invalid_unit", Code(() => new AttributeDefinition("x", "x", "d", AttributeDataType.Text, null, "cm", null, true, true)));
        Assert.Equal("unsupported_unit", Code(() => new AttributeDefinition("x", "x", "d", AttributeDataType.Decimal, null, "kg", null, true, true)));
        Assert.Equal("unsupported_unit", Code(() => new AttributeDefinition("x", "x", "d", AttributeDataType.Integer, null, "ליטר", null, true, true)));
        Assert.Equal("in", new AttributeDefinition("x", "x", "d", AttributeDataType.Decimal, null, " in ", null, true, true).Unit);
        Assert.Equal("invalid_code", Code(() => new AttributeDefinition("Bad Key", "x", "d", AttributeDataType.Text, null, null, null, true, true)));
        Assert.Equal("invalid_data_type", Code(() => AttributeDataTypes.Parse("object")));
    }

    private static AttributeDefinition Clone(AttributeDefinition d, bool deactivate)
    {
        var copy = new AttributeDefinition(d.Key, d.LabelHe, d.Description, d.DataType, d.AllowedValues, d.Unit, d.Synonyms, d.IsFilterable, d.IsSearchable).WithId(d.Id);
        if (deactivate) copy.Deactivate();
        return copy;
    }
}
