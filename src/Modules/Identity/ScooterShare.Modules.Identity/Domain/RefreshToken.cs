using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Identity.Domain;

/// <summary>
/// A long-lived credential that can be exchanged for a new access token.
/// </summary>
/// <remarks>
/// Refresh token rotation in one paragraph: every refresh <em>replaces</em> the token. The old one is marked
/// revoked and points to its successor (<see cref="ReplacedById"/>). A legitimate client always holds the
/// newest token, so seeing an already-replaced token again means a copy of it leaked and somebody else is
/// using it. The handler reacts by revoking every active token of that user. Only the SHA-256 hash of the token
/// is stored, so a database leak does not hand out working tokens.
/// </remarks>
internal sealed class RefreshToken : AggregateRoot<RefreshTokenId>
{
    private RefreshToken(RefreshTokenId id, UserId userId, string tokenHash, DateTimeOffset createdAt, DateTimeOffset expiresAt)
        : base(id)
    {
        UserId = userId;
        TokenHash = tokenHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public UserId UserId { get; private set; }

    public string TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public RefreshTokenId? ReplacedById { get; private set; }

    /// <summary>True when this token was already exchanged for a newer one (as opposed to revoked by a logout).</summary>
    public bool WasRotated => ReplacedById is not null;

    public static RefreshToken Issue(UserId userId, string tokenHash, DateTimeOffset now, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        return new RefreshToken(RefreshTokenId.New(), userId, tokenHash, now, now + lifetime);
    }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;

    /// <summary>Revokes this token and returns its successor; fails if the token can no longer be used.</summary>
    public Result<RefreshToken> Rotate(string newTokenHash, DateTimeOffset now, TimeSpan lifetime)
    {
        if (!IsActive(now))
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        var successor = Issue(UserId, newTokenHash, now, lifetime);
        RevokedAt = now;
        ReplacedById = successor.Id;
        return successor;
    }

    /// <summary>Idempotent: revoking an already revoked token keeps the original revocation time.</summary>
    public void Revoke(DateTimeOffset now) => RevokedAt ??= now;
}
