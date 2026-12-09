namespace Shopping.Domain.Common;

/// <summary>
/// A business rule was violated. Carries a stable, machine-readable code (snake_case) so callers
/// and tests can react to the exact rule instead of parsing messages.
/// </summary>
public sealed class DomainRuleException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
