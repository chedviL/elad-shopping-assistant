using Shopping.Domain.Catalog;
using Shopping.Domain.Common;
using static Shopping.Tests.Unit.TestData;

namespace Shopping.Tests.Unit.Catalog;

public sealed class CategoryTreeTests
{
    // root(1) → mid(2) → leaf(3); other(4)
    private static CategoryTree Tree(bool midActive = true) => new([
        NewCategory(1, "root", sizeSystems: [SizeSystems.ClothingAlpha, SizeSystems.ClothingEu]),
        NewCategory(2, "mid", 1, isActive: midActive),
        NewCategory(3, "leaf", 2, sizeSystems: [SizeSystems.ClothingEu]),
        NewCategory(4, "other"),
    ]);

    [Fact]
    public void Descendants_include_the_whole_subtree()
    {
        Assert.Equal([1L, 2L, 3L], Tree().SelfAndDescendants(1).Order());
        Assert.Equal([3L], Tree().SelfAndDescendants(3));
    }

    [Fact]
    public void Ancestors_start_with_self_and_end_at_the_root() =>
        Assert.Equal([3L, 2L, 1L], Tree().SelfAndAncestors(3).Select(c => c.Id));

    [Fact]
    public void Self_parenting_is_rejected()
    {
        var ex = Assert.Throws<DomainRuleException>(() => Tree().EnsureCanMove(2, 2));
        Assert.Equal("category_cycle", ex.Code);
        Assert.Throws<DomainRuleException>(() => NewCategory(2, "x").MoveTo(2));
    }

    [Fact]
    public void Moving_under_a_descendant_is_rejected_as_an_indirect_cycle()
    {
        var ex = Assert.Throws<DomainRuleException>(() => Tree().EnsureCanMove(1, 3));
        Assert.Equal("category_cycle", ex.Code);
    }

    [Fact]
    public void Moving_to_an_unrelated_parent_or_to_the_root_is_allowed()
    {
        Tree().EnsureCanMove(3, 4);
        Tree().EnsureCanMove(3, null);
    }

    [Fact]
    public void Corrupt_cyclic_data_fails_loudly_instead_of_looping()
    {
        var a = NewCategory(1, "a", 2);
        var b = NewCategory(2, "b", 1);
        var ex = Assert.Throws<DomainRuleException>(() => new CategoryTree([a, b]).SelfAndAncestors(1));
        Assert.Equal("category_cycle", ex.Code);
    }

    [Fact]
    public void An_inactive_ancestor_hides_every_descendant()
    {
        Assert.True(Tree().IsEffectivelyActive(3));
        Assert.False(Tree(midActive: false).IsEffectivelyActive(3));
        Assert.True(Tree(midActive: false).IsEffectivelyActive(1));
    }

    [Fact]
    public void Size_systems_come_from_the_nearest_explicit_setting()
    {
        Assert.Equal([SizeSystems.ClothingEu], Tree().AllowedSizeSystems(3));                                 // own override
        Assert.Equal([SizeSystems.ClothingAlpha, SizeSystems.ClothingEu], Tree().AllowedSizeSystems(2));      // inherited
        Assert.Empty(Tree().AllowedSizeSystems(4));                                                           // root without setting
    }

    [Fact]
    public void Unknown_size_system_is_rejected() =>
        Assert.Equal("invalid_size_system",
            Assert.Throws<DomainRuleException>(() => NewCategory(1, "x", sizeSystems: ["shoe_us"])).Code);
}
