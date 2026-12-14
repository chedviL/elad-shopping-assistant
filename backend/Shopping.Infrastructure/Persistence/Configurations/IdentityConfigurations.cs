using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shopping.Infrastructure.Identity;

namespace Shopping.Infrastructure.Persistence.Configurations;

/// <summary>
/// Identity's own model (IdentityUserContext) with this schema's naming: snake_case tables, explicit index names, and the
/// FK indexes the removed ForeignKeyIndexConvention would have created. Email is unique in the database too.
/// </summary>
internal static class IdentityModel
{
    public static void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(b =>
        {
            b.ToTable("users");
            b.HasIndex(u => u.NormalizedUserName).HasDatabaseName("ux_users_normalized_user_name").IsUnique();
            b.HasIndex(u => u.NormalizedEmail).HasDatabaseName("ux_users_normalized_email").IsUnique();
        });
        modelBuilder.Entity<IdentityUserClaim<Guid>>(b =>
        {
            b.ToTable("user_claims");
            b.HasIndex(c => c.UserId);
        });
        modelBuilder.Entity<IdentityUserLogin<Guid>>(b =>
        {
            b.ToTable("user_logins");
            b.HasIndex(l => l.UserId);
        });
        modelBuilder.Entity<IdentityUserToken<Guid>>(b => b.ToTable("user_tokens"));
        modelBuilder.Entity<DataProtectionKey>(b => b.ToTable("data_protection_keys"));
    }
}

internal sealed class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    public void Configure(EntityTypeBuilder<AuthSession> b)
    {
        b.ToTable("auth_sessions", t => t.HasCheckConstraint("ck_auth_sessions_expiry_after_creation", "expires_at > created_at"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.UserId);
        // Expired sessions are swept by expiry.
        b.HasIndex(x => x.ExpiresAt);
    }
}
