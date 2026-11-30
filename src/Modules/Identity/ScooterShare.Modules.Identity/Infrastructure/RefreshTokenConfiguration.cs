using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScooterShare.Modules.Identity.Domain;

namespace ScooterShare.Modules.Identity.Infrastructure;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public const string TokenHashIndexName = "ux_refresh_tokens_token_hash";

    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("refresh_tokens");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.TokenHash).HasMaxLength(RefreshTokenSecret.HashLength).IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique().HasDatabaseName(TokenHashIndexName);
        builder.HasIndex(t => t.UserId);

        // xmin is a hidden column PostgreSQL changes on every update of a row. Using it as a concurrency token
        // makes EF add "WHERE xmin = <value I read>" to the UPDATE: if two requests rotate the same refresh token
        // at once, the second UPDATE matches no row and EF throws, so a token can be exchanged only once.
        builder.Property<uint>("xmin").IsRowVersion();

        builder.Ignore(t => t.DomainEvents);
    }
}
