using System.Security.Cryptography;
using System.Text.Json;
using Json.Schema;
using Shopping.Application.Catalog.Import;

namespace Shopping.CatalogTool.Validation;

/// <summary>The input could not be read at all (missing file, broken JSON, wrong manifest): exit code 2.</summary>
public sealed class InputException(string message) : Exception(message);

/// <summary>One JSON input: exact bytes, their sha256, and the strictly-typed content when it could be read.</summary>
public sealed record LoadedFile(string Name, string FullPath, byte[] Bytes, string Sha256)
{
    public static LoadedFile Read(string path)
    {
        if (!File.Exists(path)) throw new InputException($"File not found: {path}");
        var bytes = File.ReadAllBytes(path);
        return new LoadedFile(Path.GetFileName(path), Path.GetFullPath(path), bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }
}

/// <summary>
/// The generated registry directory (catalog-registry.json, catalog-rules.json, catalog-products.schema.json and
/// REGISTRY-MANIFEST.json). Every file must match the sha256 recorded by the generator (rule R-08).
/// </summary>
public sealed class RegistryBundle
{
    public required LoadedFile RegistryFile { get; init; }
    public required CatalogImportFile Registry { get; init; }
    public required CatalogRules Rules { get; init; }
    public required JsonSchema ProductsSchema { get; init; }
    public required string ContractSha256Raw { get; init; }
    public required string ContractSha256Lf { get; init; }
    public required string ContractSha256Crlf { get; init; }
    public required IReadOnlyList<ValidationIssue> Issues { get; init; }
    public required IReadOnlyList<InputFile> Inputs { get; init; }

    public static RegistryBundle Load(string directory)
    {
        var manifestFile = LoadedFile.Read(Path.Combine(directory, "REGISTRY-MANIFEST.json"));
        using var manifest = ParseJson(manifestFile);
        var issues = new List<ValidationIssue>();
        var inputs = new List<InputFile> { new(manifestFile.Name, manifestFile.Sha256) };

        LoadedFile Verified(string name)
        {
            var file = LoadedFile.Read(Path.Combine(directory, name));
            inputs.Add(new InputFile(file.Name, file.Sha256));
            var recorded = manifest.RootElement.GetProperty("files").EnumerateArray()
                .FirstOrDefault(f => f.GetProperty("file").GetString() == name);
            var expected = recorded.ValueKind == JsonValueKind.Object ? recorded.GetProperty("sha256").GetString() : null;
            if (expected != file.Sha256)
                issues.Add(new ValidationIssue("R-08", Severity.Error, name, null, name,
                    "Registry file differs from the generator output recorded in REGISTRY-MANIFEST.json (regenerate, never hand-edit).",
                    expected, file.Sha256));
            return file;
        }

        var registryFile = Verified("catalog-registry.json");
        var rulesFile = Verified("catalog-rules.json");
        var schemaFile = Verified("catalog-products.schema.json");

        var registry = ReadImportFile(registryFile)
            ?? throw new InputException("catalog-registry.json is not a valid import file (strict reader).");
        CatalogRules rules;
        try { rules = CatalogRules.Parse(rulesFile.Bytes); }
        catch (JsonException ex) { throw new InputException($"catalog-rules.json is not valid: {ex.Message}"); }
        var schema = JsonSchema.FromText(System.Text.Encoding.UTF8.GetString(schemaFile.Bytes));

        return new RegistryBundle
        {
            RegistryFile = registryFile, Registry = registry, Rules = rules, ProductsSchema = schema, Issues = issues, Inputs = inputs,
            ContractSha256Raw = manifest.RootElement.GetProperty("contractSha256Raw").GetString() ?? "",
            ContractSha256Lf = manifest.RootElement.GetProperty("contractSha256Lf").GetString() ?? "",
            ContractSha256Crlf = manifest.RootElement.GetProperty("contractSha256Crlf").GetString() ?? "",
        };
    }

    internal static JsonDocument ParseJson(LoadedFile file)
    {
        try { return JsonDocument.Parse(file.Bytes); }
        catch (JsonException ex) { throw new InputException($"{file.Name} is not valid JSON: {ex.Message}"); }
    }

    internal static CatalogImportFile? ReadImportFile(LoadedFile file)
    {
        try { return JsonSerializer.Deserialize<CatalogImportFile>(file.Bytes, CatalogImportJson.Options); }
        catch (JsonException) { return null; }
    }
}

/// <summary>A release directory described by its MANIFEST-*.json (exact bytes + sha256 of every file).</summary>
public sealed class ReleaseBundle
{
    public required string Release { get; init; }
    public required string ContractVersion { get; init; }
    public required string ContractSha256 { get; init; }
    public required LoadedFile Manifest { get; init; }
    public required LoadedFile ProductsFile { get; init; }
    public required string Directory { get; init; }

    /// <summary>File names listed in the manifest (all verified against their sha256 on load).</summary>
    public required IReadOnlyList<string> ListedFiles { get; init; }

    public static ReleaseBundle Load(string directory)
    {
        var manifests = System.IO.Directory.Exists(directory) ? System.IO.Directory.GetFiles(directory, "MANIFEST-*.json") : [];
        if (manifests.Length != 1)
            throw new InputException($"Expected exactly one MANIFEST-*.json in {directory}, found {manifests.Length}.");
        var manifestFile = LoadedFile.Read(manifests[0]);
        using var manifest = RegistryBundle.ParseJson(manifestFile);
        var root = manifest.RootElement;

        foreach (var entry in root.GetProperty("files").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            var file = LoadedFile.Read(Path.Combine(directory, name));
            if (file.Sha256 != entry.GetProperty("sha256").GetString() || file.Bytes.Length != entry.GetProperty("bytes").GetInt64())
                throw new InputException($"{name} does not match the release manifest (bytes or sha256). The release is not intact.");
        }

        var listed = root.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToHashSet();
        var unlisted = System.IO.Directory.GetFiles(directory).Select(Path.GetFileName)
            .Where(n => n != manifestFile.Name && !listed.Contains(n)).ToList();
        if (unlisted.Count > 0)
            throw new InputException($"Files not listed in the release manifest: {string.Join(", ", unlisted)}.");

        return new ReleaseBundle
        {
            Release = root.GetProperty("release").GetString()!,
            ContractVersion = root.GetProperty("contractVersion").GetString()!,
            ContractSha256 = root.GetProperty("contractSha256").GetString()!,
            Manifest = manifestFile,
            ProductsFile = LoadedFile.Read(Path.Combine(directory, root.GetProperty("importFiles").GetProperty("products").GetString()!)),
            Directory = directory,
            ListedFiles = listed.OfType<string>().ToList(),
        };
    }
}

/// <summary>Structural checks of a products file: S-01 (encoding, duplicate keys) and S-02 (JSON Schema).</summary>
public static class StructuralChecks
{
    public static (CatalogImportFile? Data, List<ValidationIssue> Issues) Check(LoadedFile file, JsonSchema schema)
    {
        var issues = new List<ValidationIssue>();
        if (file.Bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            issues.Add(new ValidationIssue("S-01", Severity.Error, file.Name, "$", "file", "File starts with a UTF-8 BOM."));

        using var document = RegistryBundle.ParseJson(file); // broken JSON = input failure (exit 2), per S-01
        FindDuplicateKeys(document.RootElement, "$", file.Name, issues);

        var result = schema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (!result.IsValid)
            foreach (var detail in result.Details ?? [])
                foreach (var error in detail.Errors ?? new Dictionary<string, string>())
                    issues.Add(new ValidationIssue("S-02", Severity.Error, file.Name, "$" + detail.InstanceLocation, "file",
                        $"{error.Key}: {error.Value}"));

        var data = RegistryBundle.ReadImportFile(file);
        if (data is null)
            issues.Add(new ValidationIssue("S-02", Severity.Error, file.Name, "$", "file",
                "The strict import reader rejects this file (missing, unknown, null or mistyped field); business rules were not run."));
        return (data, issues);
    }

    private static void FindDuplicateKeys(JsonElement element, string path, string file, List<ValidationIssue> issues)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!seen.Add(property.Name))
                    issues.Add(new ValidationIssue("S-01", Severity.Error, file, $"{path}.{property.Name}", "file",
                        $"Duplicate JSON object key '{property.Name}' (a parser would silently keep one of the values)."));
                FindDuplicateKeys(property.Value, $"{path}.{property.Name}", file, issues);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var i = 0;
            foreach (var item in element.EnumerateArray())
                FindDuplicateKeys(item, $"{path}[{i++}]", file, issues);
        }
    }
}
