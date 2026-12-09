using System.Text;
using Shopping.CatalogTool;

namespace Shopping.Tests.Unit.CatalogTool;

/// <summary>File-level rules of image-attachments.json (contract §14.5): I-08, I-03, I-04, U-08.</summary>
public sealed class AttachmentsValidationTests
{
    private static IEnumerable<string> Rules(string attachments) =>
        Commands.ValidateAttachmentsJson(Encoding.UTF8.GetBytes($$"""{"formatVersion": 1, "attachments": [{{attachments}}]}"""), "a.json").Select(i => i.RuleId);

    private const string Ok =
        """{"productSlug": "kalia-midi-dress", "storageKey": "catalog/products/kalia-midi-dress/01-front-light_pink.webp", "colorCode": "light_pink", "altText": "שמלת מידי בוורוד בהיר", "displayOrder": 1, "isPrimary": false}""";

    [Fact]
    public void A_valid_attachment_has_no_issues() => Assert.Empty(Rules(Ok));

    [Fact]
    public void Attachments_are_never_primary() => Assert.Contains("I-08", Rules(Ok.Replace("\"isPrimary\": false", "\"isPrimary\": true")));

    [Fact]
    public void The_storage_key_number_must_equal_the_display_order() =>
        Assert.Contains("I-03", Rules(Ok.Replace("\"displayOrder\": 1", "\"displayOrder\": 2")));

    [Fact]
    public void The_storage_key_must_name_the_color_and_a_known_view()
    {
        Assert.Contains("I-03", Rules(Ok.Replace("01-front-light_pink", "01-front-pink")));
        Assert.Contains("I-03", Rules(Ok.Replace("01-front-light_pink", "01-closeup-light_pink")));
    }

    [Fact]
    public void Alt_text_must_be_hebrew() => Assert.Contains("I-04", Rules(Ok.Replace("שמלת מידי בוורוד בהיר", "midi dress")));

    [Fact]
    public void Keys_and_display_orders_are_unique()
    {
        var rules = Rules(Ok + "," + Ok).ToList();
        Assert.Contains("U-08", rules);
        Assert.Contains("I-08", rules);
    }
}
