using ScooterShare.Modules.Identity.Domain;

namespace ScooterShare.Modules.Identity.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Register_WhenInputIsValid_NormalizesEmailAndRaisesUserRegistered()
    {
        // Arrange & Act
        var result = User.Register("  Ada@Example.COM ", "hash", "  Ada Lovelace ", Now);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var user = result.Value;
        user.Email.ShouldBe("ada@example.com");
        user.DisplayName.ShouldBe("Ada Lovelace");
        user.CreatedAt.ShouldBe(Now);

        var raised = user.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<UserRegisteredDomainEvent>();
        raised.UserId.ShouldBe(user.Id);
        raised.Email.ShouldBe("ada@example.com");
        raised.OccurredAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    [InlineData("missing-domain@")]
    [InlineData("@missing-local.com")]
    [InlineData("two@@example.com")]
    [InlineData("white space@example.com")]
    public void Register_WhenEmailIsInvalid_ReturnsInvalidEmailAndRaisesNothing(string email)
    {
        // Arrange & Act
        var result = User.Register(email, "hash", "Ada", Now);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(IdentityErrors.InvalidEmail);
    }

    [Fact]
    public void Register_WhenEmailIsLongerThanAllowed_ReturnsInvalidEmail()
    {
        // Arrange
        var tooLong = new string('a', User.MaxEmailLength) + "@example.com";

        // Act
        var result = User.Register(tooLong, "hash", "Ada", Now);

        // Assert
        result.Error.ShouldBe(IdentityErrors.InvalidEmail);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Register_WhenDisplayNameIsBlank_ReturnsInvalidDisplayName(string displayName)
    {
        // Arrange & Act
        var result = User.Register("ada@example.com", "hash", displayName, Now);

        // Assert
        result.Error.ShouldBe(IdentityErrors.InvalidDisplayName);
    }

    [Fact]
    public void Register_WhenDisplayNameIsTooLong_ReturnsInvalidDisplayName()
    {
        // Arrange
        var tooLong = new string('x', User.MaxDisplayNameLength + 1);

        // Act
        var result = User.Register("ada@example.com", "hash", tooLong, Now);

        // Assert
        result.Error.ShouldBe(IdentityErrors.InvalidDisplayName);
    }

    [Fact]
    public void NormalizeEmail_WhenMixedCaseWithSpaces_ReturnsTrimmedLowerCase()
    {
        // Arrange & Act
        var normalized = User.NormalizeEmail("  Ada@Example.COM ");

        // Assert
        normalized.ShouldBe("ada@example.com");
    }
}
