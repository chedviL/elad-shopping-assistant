using Shopping.CatalogTool.Validation;

namespace Shopping.Tests.Unit.CatalogTool;

/// <summary>B-11 is decided by commercial meaning, not by spelling.</summary>
public sealed class CommercialWordingTests
{
    [Theory]
    [InlineData("סנדל עם שטח הנחה רחב לכף הרגל ורצועה מתכווננת.")] // "resting surface" — the R2.1 case
    [InlineData("הנחת כף הרגל יציבה גם בהליכה ארוכה.")]
    [InlineData("עשוי 100% כותנה סרוקה.")]
    [InlineData("חולצה רכה עם צווארון עגול.")]                       // "חול" inside "חולצה" is not a word
    [InlineData("תיק גב עם תא מרופד למחשב נייד עד 15 אינץ'.")]
    public void Ordinary_copy_is_allowed(string text) =>
        Assert.Empty(HebrewText.CommercialWording(text));

    [Theory]
    [InlineData("עכשיו 20% הנחה על הדגם.", "20%")]
    [InlineData("הנחה של 50 ₪ לזוג השני.", "₪")]
    [InlineData("נמכר במבצע מיוחד.", "מבצע")]
    [InlineData("דגם שנמכר בהנחה.", "בהנחה")]
    [InlineData("הנחות לחג על כל הקולקציה.", "הנחות")]
    [InlineData("מחיר מיוחד לחברי מועדון.", "מחיר")]
    [InlineData("הדגם אזל מהמלאי.", "אזל")]
    [InlineData("במחיר 249.90 בלבד.", "249.90")]
    [InlineData("דגם F-SNK-0004 המוכר.", "F-SNK-0004")]
    [InlineData("עכשיו 30 ש\"ח פחות.", "ש\"ח")]
    public void Commercial_wording_is_rejected(string text, string expected) =>
        Assert.Contains(HebrewText.CommercialWording(text), found => found.Contains(expected, StringComparison.Ordinal));

    [Fact]
    public void Discount_next_to_a_number_is_commercial_even_without_a_currency()
    {
        Assert.NotEmpty(HebrewText.CommercialWording("קבלו הנחה 15 לזוג."));
        Assert.Empty(HebrewText.CommercialWording("שטח הנחה נוח."));
    }
}
