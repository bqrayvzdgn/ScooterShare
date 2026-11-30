using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Tests.Infrastructure;

[Trait("Category", "Unit")]
public sealed class PasswordServiceTests
{
    private readonly PasswordService _passwords = new();

    [Fact]
    public void Hash_WhenCalledTwiceWithTheSamePassword_ReturnsDifferentHashes()
    {
        // Arrange & Act
        var first = _passwords.Hash("correct horse battery");
        var second = _passwords.Hash("correct horse battery");

        // Assert: every hash carries its own random salt, so equal passwords do not look equal in the database.
        first.ShouldNotBe(second);
        first.ShouldNotContain("correct horse battery");
    }

    [Fact]
    public void Verify_WhenPasswordMatches_ReturnsTrue()
    {
        // Arrange
        var hash = _passwords.Hash("correct horse battery");

        // Act & Assert
        _passwords.Verify(hash, "correct horse battery").ShouldBeTrue();
    }

    [Fact]
    public void Verify_WhenPasswordDiffers_ReturnsFalse()
    {
        // Arrange
        var hash = _passwords.Hash("correct horse battery");

        // Act & Assert
        _passwords.Verify(hash, "Correct horse battery").ShouldBeFalse();
    }
}
