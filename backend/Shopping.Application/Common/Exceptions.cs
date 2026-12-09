namespace Shopping.Application.Common;

/// <summary>Input failed business/contract validation. Mapped to HTTP 400 with a machine-readable code.</summary>
public sealed class RequestValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>A downstream dependency (e.g. the Python AI service) failed or timed out. Mapped to HTTP 503.
/// Deliberately distinct from "no results": a failure is never reported as an empty answer.</summary>
public sealed class DependencyUnavailableException(string dependency, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public string Dependency { get; } = dependency;
}
