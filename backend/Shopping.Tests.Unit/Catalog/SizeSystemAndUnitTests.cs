using Shopping.Domain.Attributes;
using Shopping.Domain.Catalog;
using Shopping.Domain.Common;

namespace Shopping.Tests.Unit.Catalog;

public sealed class SizeSystemAndUnitTests
{
    [Fact]
    public void Kids_eu_is_a_supported_size_system_and_unknown_systems_are_rejected()
    {
        Assert.Equal(SizeSystems.KidsEu, SizeSystems.Validate(" kids_eu "));
        Assert.Equal("104", new Size(SizeSystems.KidsEu, "104", 104).Label);
        Assert.Equal("invalid_size_system", Assert.Throws<DomainRuleException>(() => SizeSystems.Validate("kids_us")).Code);
        Assert.Equal([SizeSystems.KidsEu], new Category("kids", "ילדים", null, 0, null, [SizeSystems.KidsEu], true).AllowedSizeSystems!);
    }

    [Fact]
    public void Units_are_a_closed_list_with_hebrew_display_labels()
    {
        Assert.Equal(["cm", "l", "g", "in"], AttributeUnits.All);
        Assert.Equal("ס\u05F4מ", AttributeUnits.LabelHe("cm"));
        Assert.Equal("ליטר", AttributeUnits.LabelHe("l"));
        Assert.Equal("גרם", AttributeUnits.LabelHe("g"));
        Assert.Equal("אינץ'", AttributeUnits.LabelHe("in"));
        Assert.False(AttributeUnits.IsSupported("kg"));
        Assert.Equal("unsupported_unit", Assert.Throws<DomainRuleException>(() => AttributeUnits.LabelHe("mm")).Code);
    }
}
