using System.Text;
using System.Text.RegularExpressions;

namespace Shopping.CatalogTool.Validation;

/// <summary>Text checks for Hebrew product copy (rules S-04/S-05, B-11, B-12, B-23, B-24).</summary>
internal static partial class HebrewText
{
    private const string HebrewLetter = "֐-׿";

    /// <summary>NFC, whitespace runs collapsed, trimmed — the same normalization the Domain applies.</summary>
    public static string Normalize(string s) => Whitespace().Replace(s.Normalize(NormalizationForm.FormC), " ").Trim();

    public static bool ContainsHebrew(string s) => HebrewLetterRegex().IsMatch(s);

    /// <summary>
    /// A Hebrew word with up to two one-letter prefixes (ו, ה, ב, ל, מ, ש, כ) and no letter glued after it.
    /// "חול" therefore does not match inside "חולצה", but "בחול" matches.
    /// </summary>
    public static Regex Word(string word) =>
        new($"(?<![{HebrewLetter}])[והבלמשכ]{{0,2}}{Regex.Escape(word)}(?![{HebrewLetter}])", RegexOptions.CultureInvariant);

    // ----------------------------------------------------------------------------------- B-11
    // Commercial wording is forbidden in names and descriptions: prices and stock live only in the variants,
    // and a stale "on sale" in the text would contradict the data. The check is by COMMERCIAL MEANING, not by
    // spelling: "שטח הנחה רחב לרגל" (a resting surface) is valid copy, "20% הנחה" is not.

    /// <summary>Words that are commercial in every sense they have in product copy.</summary>
    private static readonly string[] AlwaysCommercial =
        ["ש\"ח", "ש״ח", "שקלים", "מבצע", "מבצעים", "מלאי", "אזל", "אזלה", "אזלו", "מחיר", "מחירים", "מוזל", "מוזלת", "מוזלים", "בזול"];

    /// <summary>Ambiguous: "הנחה" is also "placing/resting" (שטח הנחה, הנחת כף הרגל), "%" is also composition (100% כותנה).</summary>
    private static readonly string[] DiscountWords = ["הנחה", "הנחות"];

    private static readonly Regex[] AlwaysCommercialRegex = AlwaysCommercial.Select(Word).ToArray();
    private static readonly Regex[] DiscountRegex = DiscountWords.Select(Word).ToArray();

    /// <summary>Returns the offending phrases (empty = the text is free of commercial wording).</summary>
    public static IReadOnlyList<string> CommercialWording(string text)
    {
        var found = new List<string>();
        if (text.Contains('₪')) found.Add("₪");
        for (var i = 0; i < AlwaysCommercial.Length; i++)
            if (AlwaysCommercialRegex[i].IsMatch(text)) found.Add(AlwaysCommercial[i]);

        foreach (var regex in DiscountRegex)
            foreach (Match m in regex.Matches(text))
                if (IsCommercialDiscount(text, m)) found.Add(m.Value);

        // "%" is commercial only next to sale wording ("20% הנחה"); "100% כותנה" is composition.
        foreach (Match m in Percent().Matches(text))
            if (HasSaleWord(Neighbours(text, m.Index, m.Length))) found.Add(m.Value);

        var sku = SkuLike().Match(text);
        if (sku.Success) found.Add(sku.Value);
        var price = PriceLike().Match(text);
        if (price.Success) found.Add(price.Value);
        return found;
    }

    /// <summary>
    /// "הנחה" is commercial when written "בהנחה" ("at a discount") or in the plural, or when a number, "%",
    /// "₪" or sale wording is within three words of it ("הנחה של 50 ₪", "20% הנחה"). Otherwise it is the
    /// ordinary noun "placing / resting" ("שטח הנחה רחב לכף הרגל") and is allowed.
    /// </summary>
    private static bool IsCommercialDiscount(string text, Match m)
    {
        if (m.Value.EndsWith("בהנחה", StringComparison.Ordinal) || m.Value.EndsWith("הנחות", StringComparison.Ordinal))
            return true;
        var context = Neighbours(text, m.Index, m.Length);
        return Digit().IsMatch(context) || context.Contains('%') || HasSaleWord(context);
    }

    private static bool HasSaleWord(string context) =>
        context.Contains('₪') || AlwaysCommercialRegex.Any(r => r.IsMatch(context)) || DiscountRegex.Any(r => r.IsMatch(context));

    /// <summary>Up to three words before and after the match, without the match itself.</summary>
    private static string Neighbours(string text, int index, int length)
    {
        var before = text[..index].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).TakeLast(3);
        var after = text[(index + length)..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(3);
        return string.Join(' ', before) + " | " + string.Join(' ', after);
    }

    // ----------------------------------------------------------------------------------- B-23 / B-24
    public static Match AgeAsFact(string text) => Age().Match(text);

    private static readonly string[] HalachicWords = ["כשר", "הלכה", "הלכתי", "מהודר"];
    private static readonly Regex[] HalachicRegex = HalachicWords.Select(Word).ToArray();

    public static string? HalachicWording(string text)
    {
        for (var i = 0; i < HalachicWords.Length; i++)
            if (HalachicRegex[i].IsMatch(text)) return HalachicWords[i];
        return null;
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex("[֐-׿]")] private static partial Regex HebrewLetterRegex();
    [GeneratedRegex(@"\d+(?:[.,]\d+)?\s*%")] private static partial Regex Percent();
    [GeneratedRegex(@"\d")] private static partial Regex Digit();
    [GeneratedRegex(@"\b[A-Z]-[A-Z]{3}-\d{4}")] private static partial Regex SkuLike();
    [GeneratedRegex(@"\b\d{2,}[.,](?:90|99|00)\b")] private static partial Regex PriceLike();
    [GeneratedRegex(@"(לגיל(?:אי)?\s*\d|גילאי\s*\d|בני\s*\d|בגיל\s*\d|גיל\s*\d+\s*[-–]\s*\d)")] private static partial Regex Age();
}
