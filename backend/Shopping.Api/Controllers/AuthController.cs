using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Shopping.Api.Authentication;
using Shopping.Api.Middleware;
using Shopping.Api.PublicApi;
using Shopping.Infrastructure.Identity;

namespace Shopping.Api.Controllers;

public sealed record LoginRequest(string? Email, string? Password);

/// <summary>The signed-in user as the browser may see it (never the id, hash, stamps or any Identity object).</summary>
public sealed record CurrentUserDto(string Email);

/// <summary>authenticated false = show the sign-in screen (user null).</summary>
public sealed record SessionDto(bool Authenticated, CurrentUserDto? User);

/// <summary>A public demo account (credentials public by design; see docs/AUTHENTICATION.md).</summary>
public sealed record DemoAccountDto(string Label, string Email, string Password);

/// <summary>
/// Sign-in, sign-out and the current session. Every failure of a sign-in looks the same (unknown email, wrong password,
/// locked account): 401 <c>invalid_credentials</c>, with the same password-hashing work, so the response tells nothing
/// about which emails exist. Nothing here calls the AI.
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
[ValidateCsrf]
public sealed class AuthController(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    AuthSessionStore sessions,
    IPasswordHasher<AppUser> hasher,
    IOptions<DemoAccountsOptions> demo,
    ILogger<AuthController> logger) : ControllerBase
{
    public const int EmailMaxLength = 254;
    public const int PasswordMaxLength = 128;

    private static string? _timingHash;

    /// <summary>The current session (also issues the anti-forgery token the next state-changing call needs).</summary>
    [HttpGet("me")]
    [AllowAnonymous]
    public SessionDto Me()
    {
        UserAuthentication.IssueXsrfToken(HttpContext);
        return User.Identity?.IsAuthenticated == true
            ? new SessionDto(true, new CurrentUserDto(User.FindFirstValue(ClaimTypes.Email) ?? User.Identity.Name ?? string.Empty))
            : new SessionDto(false, null);
    }

    [HttpGet("demo-accounts")]
    [AllowAnonymous]
    public IReadOnlyList<DemoAccountDto> DemoAccounts() =>
        demo.Value.Enabled ? demo.Value.Accounts.Select(a => new DemoAccountDto(a.Label, a.Email, a.Password)).ToList() : [];

    [HttpPost("login")]
    [AllowAnonymous]
    [Consumes("application/json")]
    [EnableRateLimiting(PublicRateLimiting.Login)]
    public async Task<ActionResult<SessionDto>> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var email = request.Email?.Trim() ?? string.Empty;
        var password = request.Password ?? string.Empty;
        if (email.Length is 0 or > EmailMaxLength || !new EmailAddressAttribute().IsValid(email)
            || password.Length is 0 or > PasswordMaxLength)
            return Problem(StatusCodes.Status400BadRequest, "Enter an email address and a password.", "invalid_login_request");

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            SpendHashingTime(password);
            return InvalidCredentials();
        }
        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            if (result.IsLockedOut) SpendHashingTime(password); // a locked account skips the hash: keep the timing equal
            logger.LogInformation("Sign-in refused for user {UserId} (locked out: {LockedOut})", user.Id, result.IsLockedOut);
            return InvalidCredentials();
        }

        // A brand-new session for every sign-in (session fixation): the session this browser had is revoked first.
        await RevokeCurrentSessionAsync(ct);
        var session = await sessions.StartAsync(user.Id, UserAuthentication.SessionLifetime, ct);
        var principal = await signIn.CreateUserPrincipalAsync(user);
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(UserAuthentication.SessionClaim, session.Id.ToString()));
        await HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal, new AuthenticationProperties { IsPersistent = true });
        HttpContext.User = principal; // the new anti-forgery token is bound to the new user
        UserAuthentication.IssueXsrfToken(HttpContext);
        logger.LogInformation("User {UserId} signed in", user.Id);
        return new SessionDto(true, new CurrentUserDto(user.Email!));
    }

    /// <summary>Ends the session on the server (the old cookie is refused from now on, on every instance).</summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await RevokeCurrentSessionAsync(ct);
        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        UserAuthentication.IssueXsrfToken(HttpContext);
        return NoContent();
    }

    private async Task RevokeCurrentSessionAsync(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated == true && User.SessionId() is { } current)
            await sessions.RevokeAsync(current, ct);
    }

    /// <summary>Verifies against a fixed hash so an unknown email costs the same PBKDF2 work as a real one.</summary>
    private void SpendHashingTime(string password)
    {
        _timingHash ??= hasher.HashPassword(new AppUser(), Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        hasher.VerifyHashedPassword(new AppUser(), _timingHash, password);
    }

    private ObjectResult InvalidCredentials() =>
        Problem(StatusCodes.Status401Unauthorized, "The sign-in details are incorrect.", "invalid_credentials");

    private ObjectResult Problem(int status, string title, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status, title);
        problem.Extensions["code"] = code;
        problem.Extensions["correlationId"] = CorrelationIdMiddleware.Get(HttpContext);
        return new ObjectResult(problem) { StatusCode = status };
    }
}
