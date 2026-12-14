using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Shopping.Infrastructure.Identity;

/// <summary>
/// The two public demo accounts (docs/AUTHENTICATION.md). Their credentials are public BY DESIGN: they are shown on the
/// sign-in screen and in the tester guide. They are ordinary accounts (no roles, no special rights) that sign in through
/// the same Identity flow as any user. Never put a real password here.
/// </summary>
public sealed class DemoAccountsOptions
{
    public const string SectionName = "DemoAccounts";

    /// <summary>Creates the accounts at startup (when missing) and lists them on the sign-in screen.</summary>
    public bool Enabled { get; set; }

    public List<DemoAccount> Accounts { get; set; } = [];
}

public sealed class DemoAccount
{
    public string Label { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public sealed record DemoSeedReport(int Created, int Existing);

/// <summary>
/// Idempotent and insert-only: a missing account is created through UserManager (Identity's password hasher and
/// validators); an existing one is left exactly as it is (its password is never reset, its conversations never touched).
/// Safe when several instances start at once: the unique normalized email decides, the loser counts it as existing.
/// </summary>
public static class DemoAccountSeeder
{
    public static async Task<DemoSeedReport> SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        var options = services.GetRequiredService<IOptions<DemoAccountsOptions>>().Value;
        if (!options.Enabled) return new DemoSeedReport(0, 0);
        using var scope = services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DemoAccountSeeder));
        int created = 0, existing = 0;
        foreach (var account in options.Accounts)
        {
            ct.ThrowIfCancellationRequested();
            if (await users.FindByEmailAsync(account.Email) is not null)
            {
                existing++;
                continue;
            }
            var user = new AppUser { UserName = account.Email, Email = account.Email, EmailConfirmed = true, LockoutEnabled = true };
            IdentityResult result;
            try
            {
                result = await users.CreateAsync(user, account.Password);
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                // Another instance created it at the same moment (unique normalized email); anything else is a real error.
                if (await users.FindByEmailAsync(account.Email) is null) throw;
                existing++;
                continue;
            }
            if (result.Succeeded)
            {
                created++;
                continue;
            }
            if (result.Errors.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail"))
            {
                existing++;
                continue;
            }
            // Never log the password: only the account and Identity's error codes.
            logger.LogError("Demo account {Email} was not created: {Errors}", account.Email, string.Join(", ", result.Errors.Select(e => e.Code)));
            throw new InvalidOperationException($"Demo account {account.Email} could not be created ({string.Join(", ", result.Errors.Select(e => e.Code))}).");
        }
        return new DemoSeedReport(created, existing);
    }
}
