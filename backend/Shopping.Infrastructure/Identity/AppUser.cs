using Microsoft.AspNetCore.Identity;

namespace Shopping.Infrastructure.Identity;

/// <summary>
/// A user account (ASP.NET Core Identity, Guid keys). Identity owns the password hash (PBKDF2, salted, never returned),
/// the normalized email (unique) and the lockout counters. No roles: every account is a regular customer.
/// Never exposed through the API: controllers map it to a small DTO (id is never sent either).
/// </summary>
public sealed class AppUser : IdentityUser<Guid>;
