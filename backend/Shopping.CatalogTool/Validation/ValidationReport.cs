using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shopping.CatalogTool.Validation;

public enum Severity { Error, Warning }

/// <summary>One finding. Messages are in English so the generating model can act on them (contract §15.3).</summary>
public sealed record ValidationIssue(
    string RuleId,
    Severity Severity,
    string File,
    string? Path,
    string Entity,
    string Message,
    string? Expected = null,
    string? Actual = null);

public sealed record InputFile(string File, string Sha256);

/// <summary>A warning the release owner marked as intended (rule + entity), with the reason.</summary>
public sealed record WarningSuppression(string RuleId, string Entity, string Reason);

/// <summary>The JSON report of contract §15.3.</summary>
public sealed class ValidationReport
{
    public string Tool { get; init; } = "catalog-tool validate";
    public int ReportVersion { get; init; } = 1;
    public required string Mode { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public long DurationMs { get; set; }
    public required IReadOnlyList<InputFile> Inputs { get; init; }
    public string Result => Counts.Errors == 0 ? "passed" : "failed";
    public required ReportCounts Counts { get; init; }
    public required IReadOnlyList<ValidationIssue> Issues { get; init; }
    public required IReadOnlyList<ValidationIssue> SuppressedWarnings { get; init; }
    public required IReadOnlyDictionary<string, object> Stats { get; init; }
    public required IReadOnlyDictionary<string, CoverageResult> Coverage { get; init; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // readable Hebrew
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);
}

public sealed record ReportCounts(int Errors, int Warnings, int SuppressedWarnings, int Products, int Variants, int Images);

/// <summary>Result of one coverage claim (contract §17, rule C-09).</summary>
public sealed record CoverageResult(bool Ok, string Detail);
