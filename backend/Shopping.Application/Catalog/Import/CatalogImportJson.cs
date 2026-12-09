using System.Text.Json;
using System.Text.Json.Serialization;
using Shopping.Domain.Common;

namespace Shopping.Application.Catalog.Import;

/// <summary>
/// Strict reader for catalog import files: camelCase, unknown properties rejected (typos fail loudly),
/// explicit null rejected for non-nullable fields, numbers must be JSON numbers (no "249.90" strings),
/// and EVERY field must be present (an unknown value is written as an explicit null): a missing field
/// never silently becomes a default such as false, 0 or "inherit".
/// </summary>
public static class CatalogImportJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        NumberHandling = JsonNumberHandling.Strict,
        ReadCommentHandling = JsonCommentHandling.Disallow,
    };

    public static async Task<CatalogImportFile> ReadAsync(Stream stream, CancellationToken ct)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<CatalogImportFile>(stream, Options, ct)
                ?? throw new DomainRuleException("invalid_import_file", "The import file is empty.");
        }
        catch (JsonException ex)
        {
            throw new DomainRuleException("invalid_import_file", $"The import file is not valid: {ex.Message}");
        }
    }
}
