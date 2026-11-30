using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ScooterShare.BuildingBlocks.Infrastructure.Auth;
using ScooterShare.Modules.Identity.Domain;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Tests.Infrastructure;

[Trait("Category", "Unit")]
public sealed class AccessTokenFactoryTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 30, 10, 0, 0, TimeSpan.Zero));

    private readonly JwtOptions _jwt = new()
    {
        Issuer = "scootershare",
        Audience = "scootershare-api",
        SigningKey = "unit-test-signing-key-0123456789abcdef",
        AccessTokenLifetime = TimeSpan.FromMinutes(15),
        ClockSkew = TimeSpan.Zero,
    };

    [Fact]
    public async Task Create_ReturnsTokenTheValidatorAcceptsWithTheUsersClaims()
    {
        // Arrange
        var user = User.Register("ada@example.com", "hash", "Ada", _time.GetUtcNow()).Value;
        var factory = new AccessTokenFactory(Options.Create(_jwt), _time);

        // Act
        var token = factory.Create(user);

        // Assert: the very same parameters the API host uses accept it (only the lifetime check is off,
        // because the fake clock is not the real one).
        var parameters = AuthenticationExtensions.CreateValidationParameters(_jwt);
        parameters.ValidateLifetime = false;
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, parameters);

        validation.IsValid.ShouldBeTrue();
        var jwt = (JsonWebToken)validation.SecurityToken;
        jwt.Subject.ShouldBe(user.Id.Value.ToString());
        jwt.GetClaim(JwtRegisteredClaimNames.Email).Value.ShouldBe("ada@example.com");
        jwt.GetClaim(JwtRegisteredClaimNames.Name).Value.ShouldBe("Ada");
        token.ExpiresAt.ShouldBe(_time.GetUtcNow() + _jwt.AccessTokenLifetime);
        new DateTimeOffset(jwt.ValidTo).ShouldBe(token.ExpiresAt);
    }

    [Fact]
    public async Task Create_WhenValidatedWithAnotherKey_IsRejected()
    {
        // Arrange
        var user = User.Register("ada@example.com", "hash", "Ada", _time.GetUtcNow()).Value;
        var token = new AccessTokenFactory(Options.Create(_jwt), _time).Create(user);
        var otherKey = new JwtOptions
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            SigningKey = "a-completely-different-signing-key-9876",
            AccessTokenLifetime = _jwt.AccessTokenLifetime,
            ClockSkew = TimeSpan.Zero,
        };
        var parameters = AuthenticationExtensions.CreateValidationParameters(otherKey);
        parameters.ValidateLifetime = false;

        // Act
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, parameters);

        // Assert
        validation.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task Create_WhenValidatedAfterExpiry_IsRejected()
    {
        // Arrange: issue the token relative to the real clock, then ask the validator about a moment after it expires.
        var realNow = new FakeTimeProvider(DateTimeOffset.UtcNow.AddHours(-1));
        var user = User.Register("ada@example.com", "hash", "Ada", realNow.GetUtcNow()).Value;
        var token = new AccessTokenFactory(Options.Create(_jwt), realNow).Create(user);

        // Act: issued an hour ago with a 15 minute lifetime, so it is expired right now.
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(token.Value, AuthenticationExtensions.CreateValidationParameters(_jwt));

        // Assert
        validation.IsValid.ShouldBeFalse();
        validation.Exception.ShouldBeOfType<SecurityTokenExpiredException>();
    }
}
