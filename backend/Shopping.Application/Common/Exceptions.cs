namespace Shopping.Application.Common;

/// <summary>Input failed business/contract validation. Mapped to HTTP 400 with a machine-readable code.</summary>
public sealed class RequestValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// A well-formed tool request whose requirements cannot be applied as asked (search spec §6.6): unknown field or code,
/// operator not allowed for the type, invalid value, ambiguous size, contradiction, unsupported requirement.
/// Mapped to HTTP 422 with the code and the JSON path, so the caller can clarify instead of guessing.
/// Never used for "no matching products" — that is a successful result with status no_matches.
/// </summary>
public sealed class UnprocessableRequestException(string code, string? path, string message) : Exception(message)
{
    public string Code { get; } = code;
    public string? Path { get; } = path;
}

/// <summary>
/// The write lost a race or would duplicate a unique identifier (detected by PostgreSQL).
/// Mapped to HTTP 409. Raised by Infrastructure when a unique constraint or optimistic
/// concurrency check fails, so the database stays the final arbiter.
/// </summary>
public sealed class ConflictException(string code, string message, Exception? inner = null) : Exception(message, inner)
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

/// <summary>A public read of something that does not exist or is not visible (e.g. an unpublished product). Mapped to HTTP 404.</summary>
public sealed class NotFoundException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
