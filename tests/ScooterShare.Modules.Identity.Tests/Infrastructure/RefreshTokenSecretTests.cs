using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Tests.Infrastructure;

[Trait("Category", "Unit")]
public sealed class RefreshTokenSecretTests
{
    [Fact]
    public void Generate_WhenCalledRepeatedly_ReturnsDistinctUrlSafeSecrets()
    {
        // Arrange & Act
        var secrets = Enumerable.Range(0, 100).Select(_ => RefreshTokenSecret.Generate()).ToList();

        // Assert
        secrets.Distinct().Count().ShouldBe(100);
        secrets.All(s => s.All(IsUrlSafe)).ShouldBeTrue();
    }

    private static bool IsUrlSafe(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';

    [Fact]
    public void Hash_ForTheSameSecret_IsStableAndHasTheStoredLength()
    {
        // Arrange
        var secret = RefreshTokenSecret.Generate();

        // Act
        var first = RefreshTokenSecret.Hash(secret);
        var second = RefreshTokenSecret.Hash(secret);

        // Assert
        first.ShouldBe(second);
        first.Length.ShouldBe(RefreshTokenSecret.HashLength);
        first.ShouldNotContain(secret);
    }
}
