using System.Text.Json;
using Shopping.Application.Common;
using Shopping.Application.Search.Structured;
using static Shopping.Tests.Unit.Search.StructuredSearchTestData;

namespace Shopping.Tests.Unit.Search;

/// <summary>
/// The same JSON fixtures are validated by Pydantic on the Python side; here .NET must accept (and normalize) every valid
/// one and reject every invalid one, so the two sides of the wire contract cannot drift apart unnoticed.
/// </summary>
public sealed class WireFixtureTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static JsonElement Fixtures()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "search-wire-fixtures.json")));
        return document.RootElement.Clone();
    }

    public static TheoryData<string> Valid() => new(Fixtures().GetProperty("valid").EnumerateArray().Select(f => f.GetProperty("name").GetString()!));

    public static TheoryData<string> Invalid() => new(Fixtures().GetProperty("invalidShape").EnumerateArray().Select(f => f.GetProperty("name").GetString()!));

    private static JsonElement Arguments(string group, string name) =>
        Fixtures().GetProperty(group).EnumerateArray().Single(f => f.GetProperty("name").GetString() == name).GetProperty("arguments");

    [Theory]
    [MemberData(nameof(Valid))]
    public void Valid_fixture_is_accepted_and_normalized(string name)
    {
        var arguments = Arguments("valid", name).Deserialize<SearchArguments>(Web)!;
        var intent = Normalizer().Normalize(arguments, "m1", null);
        Assert.NotEmpty(intent.Branches);
        Assert.StartsWith("sha256:", intent.Fingerprint);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Invalid_fixture_is_rejected(string name)
    {
        var raw = Arguments("invalidShape", name);
        var ex = Record.Exception(() => Normalizer().Normalize(raw.Deserialize<SearchArguments>(Web)!, "m1", null));
        Assert.True(ex is JsonException or RequestValidationException or UnprocessableRequestException, $"{name}: {ex?.GetType().Name ?? "accepted"}");
    }
}
