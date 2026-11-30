using Microsoft.Extensions.Time.Testing;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.Modules.Identity.Domain;

namespace ScooterShare.Modules.Identity.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class RefreshTokenTests
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Issue_SetsExpiryFromLifetimeAndStartsActive()
    {
        // Arrange & Act
        var token = RefreshToken.Issue(UserId.New(), "hash-1", _time.GetUtcNow(), Lifetime);

        // Assert
        token.ExpiresAt.ShouldBe(_time.GetUtcNow() + Lifetime);
        token.IsActive(_time.GetUtcNow()).ShouldBeTrue();
        token.RevokedAt.ShouldBeNull();
        token.WasRotated.ShouldBeFalse();
    }

    [Fact]
    public void IsActive_AtTheExpiryInstant_IsFalse()
    {
        // Arrange
        var token = RefreshToken.Issue(UserId.New(), "hash-1", _time.GetUtcNow(), Lifetime);

        // Act
        _time.Advance(Lifetime);

        // Assert
        token.IsActive(_time.GetUtcNow()).ShouldBeFalse();
    }

    [Fact]
    public void Rotate_WhenActive_RevokesTheOldTokenAndLinksItsSuccessor()
    {
        // Arrange
        var userId = UserId.New();
        var token = RefreshToken.Issue(userId, "hash-1", _time.GetUtcNow(), Lifetime);
        _time.Advance(TimeSpan.FromMinutes(5));

        // Act
        var result = token.Rotate("hash-2", _time.GetUtcNow(), Lifetime);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var successor = result.Value;
        successor.UserId.ShouldBe(userId);
        successor.TokenHash.ShouldBe("hash-2");
        successor.IsActive(_time.GetUtcNow()).ShouldBeTrue();

        token.RevokedAt.ShouldBe(_time.GetUtcNow());
        token.ReplacedById.ShouldBe(successor.Id);
        token.WasRotated.ShouldBeTrue();
        token.IsActive(_time.GetUtcNow()).ShouldBeFalse();
    }

    [Fact]
    public void Rotate_WhenExpired_ReturnsInvalidRefreshTokenAndChangesNothing()
    {
        // Arrange
        var token = RefreshToken.Issue(UserId.New(), "hash-1", _time.GetUtcNow(), Lifetime);
        _time.Advance(Lifetime + TimeSpan.FromSeconds(1));

        // Act
        var result = token.Rotate("hash-2", _time.GetUtcNow(), Lifetime);

        // Assert
        result.Error.ShouldBe(IdentityErrors.InvalidRefreshToken);
        token.RevokedAt.ShouldBeNull();
        token.WasRotated.ShouldBeFalse();
    }

    [Fact]
    public void Rotate_WhenAlreadyRotated_ReturnsInvalidRefreshToken()
    {
        // Arrange
        var token = RefreshToken.Issue(UserId.New(), "hash-1", _time.GetUtcNow(), Lifetime);
        token.Rotate("hash-2", _time.GetUtcNow(), Lifetime).IsSuccess.ShouldBeTrue();

        // Act
        var second = token.Rotate("hash-3", _time.GetUtcNow(), Lifetime);

        // Assert
        second.Error.ShouldBe(IdentityErrors.InvalidRefreshToken);
    }

    [Fact]
    public void Rotate_WhenRevokedByLogout_ReturnsInvalidRefreshTokenWithoutCountingAsRotated()
    {
        // Arrange
        var token = RefreshToken.Issue(UserId.New(), "hash-1", _time.GetUtcNow(), Lifetime);
        token.Revoke(_time.GetUtcNow());

        // Act
        var result = token.Rotate("hash-2", _time.GetUtcNow(), Lifetime);

        // Assert: a logged-out token is refused, but it is not evidence of theft (WasRotated stays false).
        result.Error.ShouldBe(IdentityErrors.InvalidRefreshToken);
        token.WasRotated.ShouldBeFalse();
    }

    [Fact]
    public void Revoke_WhenCalledTwice_KeepsTheFirstRevocationTime()
    {
        // Arrange
        var token = RefreshToken.Issue(UserId.New(), "hash-1", _time.GetUtcNow(), Lifetime);
        var firstRevocation = _time.GetUtcNow();
        token.Revoke(firstRevocation);
        _time.Advance(TimeSpan.FromHours(1));

        // Act
        token.Revoke(_time.GetUtcNow());

        // Assert
        token.RevokedAt.ShouldBe(firstRevocation);
    }
}
