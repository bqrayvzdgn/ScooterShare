using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Identity.Domain;

namespace ScooterShare.Modules.Identity.Infrastructure;

internal sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options)
{
    public override string Schema => "identity";

    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // citext = "case-insensitive text": a PostgreSQL extension whose comparisons ignore case, so the unique
        // index on e-mail also rejects "Ada@x.com" when "ada@x.com" exists. Enforcing it in the database (not just
        // in code) is what makes two simultaneous sign-ups with the same address safe.
        modelBuilder.HasPostgresExtension("citext");

        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new RefreshTokenConfiguration());
    }
}
