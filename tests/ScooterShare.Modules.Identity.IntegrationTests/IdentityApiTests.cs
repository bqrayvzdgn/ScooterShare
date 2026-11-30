using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging.Outbox;
using ScooterShare.Modules.Identity.Infrastructure;
using ScooterShare.TestInfrastructure;

namespace ScooterShare.Modules.Identity.IntegrationTests;

/// <summary>
/// Step 1.1 "done" criterion: register, log in, call an authenticated endpoint, and rotate refresh tokens,
/// all through the real HTTP pipeline against a real PostgreSQL and RabbitMQ.
/// </summary>
[Collection(IdentityApiTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class IdentityApiTests(IdentityApiFixture fixture) : IAsyncLifetime
{
    private readonly IdentityApiClient _api = new(fixture.CreateClient());
    private readonly DatabaseReset _reset = new(fixture.PostgresConnectionString, "identity");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _reset.ResetAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // ---- Register ----

    [Fact]
    public async Task Register_WhenInputIsValid_StoresTheAccountAndPublishesUserRegistered()
    {
        // Act
        var response = await _api.RegisterAsync("Ada@Example.com", displayName: "Ada Lovelace");

        // Assert: the response
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var user = (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!;
        user.Email.ShouldBe("ada@example.com");
        user.DisplayName.ShouldBe("Ada Lovelace");

        // Assert: the stored row never contains the password
        var stored = await QueryAsync(db => db.Users.AsNoTracking().SingleAsync(Ct));
        stored.Id.Value.ShouldBe(user.Id);
        stored.PasswordHash.ShouldNotContain(IdentityApiClient.DefaultPassword);

        // Assert: the event went through the Outbox and was handed to RabbitMQ
        var published = await Eventually.UntilAsync(
            _ => QueryAsync(db => db.Set<OutboxMessage>().Where(m => m.Type.Contains("UserRegistered")).ToListAsync(Ct)),
            messages => messages.Count == 1 && messages[0].ProcessedAt is not null,
            Ct,
            because: "the UserRegistered event should be written to the Outbox and published");
        published[0].Payload.ShouldContain("ada@example.com");
    }

    [Fact]
    public async Task Register_WhenEmailExistsWithDifferentCase_ReturnsConflict()
    {
        // Arrange
        (await _api.RegisterAsync("ada@example.com")).StatusCode.ShouldBe(HttpStatusCode.Created);

        // Act
        var response = await _api.RegisterAsync("ADA@Example.COM");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadProblemAsync(response)).Type.ShouldBe("identity.email_already_registered");
        (await QueryAsync(db => db.Users.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Register_WhenSameEmailIsSubmittedConcurrently_ExactlyOneAccountIsCreated()
    {
        // Arrange
        const int attempts = 10;

        // Act: all requests can pass the "does it exist?" check before any of them writes.
        var responses = await Task.WhenAll(Enumerable.Range(0, attempts).Select(_ => _api.RegisterAsync("race@example.com")));

        // Assert: the unique index lets exactly one INSERT win, and the rest become clean 409s (never 500s).
        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(attempts - 1);
        (await QueryAsync(db => db.Users.CountAsync(Ct))).ShouldBe(1);
    }

    [Fact]
    public async Task Register_WhenPasswordIsTooShort_ReturnsBadRequestWithErrorCode()
    {
        // Act
        var response = await _api.RegisterAsync("ada@example.com", password: "short");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).Type.ShouldBe("identity.password_too_short");
        (await QueryAsync(db => db.Users.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Register_WhenAFieldIsMissing_ReturnsBadRequestWithErrorCode()
    {
        // Act
        var response = await _api.RegisterAsync("ada@example.com", password: null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).Type.ShouldBe("identity.missing_field");
    }

    [Fact]
    public async Task Register_WhenEmailIsMalformed_ReturnsBadRequestWithErrorCode()
    {
        // Act
        var response = await _api.RegisterAsync("not-an-email");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).Type.ShouldBe("identity.invalid_email");
    }

    // ---- Login and authenticated access ----

    [Fact]
    public async Task Login_WhenCredentialsAreCorrect_ReturnsTokensTheApiAccepts()
    {
        // Arrange
        await _api.RegisterAsync("ada@example.com", displayName: "Ada");

        // Act
        var tokens = await _api.LoginTokensAsync("ADA@example.com");

        // Assert
        tokens.TokenType.ShouldBe("bearer");
        tokens.AccessTokenExpiresAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
        tokens.RefreshTokenExpiresAt.ShouldBeGreaterThan(tokens.AccessTokenExpiresAt);

        var me = await _api.GetMeAsync(tokens.AccessToken);
        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await me.Content.ReadFromJsonAsync<UserDto>(Ct))!.Email.ShouldBe("ada@example.com");
    }

    [Fact]
    public async Task Login_WhenPasswordIsWrongOrEmailIsUnknown_ReturnsTheSameUnauthorizedAnswer()
    {
        // Arrange
        await _api.RegisterAsync("ada@example.com");

        // Act
        var wrongPassword = await _api.LoginAsync("ada@example.com", "this is not the password");
        var unknownEmail = await _api.LoginAsync("nobody@example.com");

        // Assert: nothing in the answer tells whether the account exists
        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownEmail.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReadProblemAsync(wrongPassword)).Type.ShouldBe("identity.invalid_credentials");
        (await ReadProblemAsync(unknownEmail)).Type.ShouldBe("identity.invalid_credentials");
        (await QueryAsync(db => db.RefreshTokens.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task GetMe_WithoutAToken_ReturnsUnauthorized()
    {
        // Act
        var response = await _api.GetMeAsync(accessToken: null);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithATamperedToken_ReturnsUnauthorized()
    {
        // Arrange
        var tokens = await _api.RegisterAndLoginAsync("ada@example.com");
        var tampered = tokens.AccessToken[..^3] + (tokens.AccessToken.EndsWith("AAA", StringComparison.Ordinal) ? "BBB" : "AAA");

        // Act
        var response = await _api.GetMeAsync(tampered);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    // ---- Refresh token rotation ----

    [Fact]
    public async Task Refresh_WhenTokenIsValid_ReturnsNewTokensAndRetiresTheOldOne()
    {
        // Arrange
        var first = await _api.RegisterAndLoginAsync("ada@example.com");

        // Act
        var response = await _api.RefreshAsync(first.RefreshToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = (await response.Content.ReadFromJsonAsync<TokensDto>(Ct))!;
        second.RefreshToken.ShouldNotBe(first.RefreshToken);
        (await _api.GetMeAsync(second.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var tokens = await QueryAsync(db => db.RefreshTokens.AsNoTracking().ToListAsync(Ct));
        tokens.Count.ShouldBe(2);
        var old = tokens.Single(t => t.TokenHash == RefreshTokenSecret.Hash(first.RefreshToken));
        var successor = tokens.Single(t => t.TokenHash == RefreshTokenSecret.Hash(second.RefreshToken));
        old.RevokedAt.ShouldNotBeNull();
        old.ReplacedById.ShouldBe(successor.Id);
        successor.RevokedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Refresh_WhenAnAlreadyReplacedTokenIsReused_RevokesEverySessionOfTheUser()
    {
        // Arrange: two devices are logged in; device A then refreshes normally.
        var deviceA = await _api.RegisterAndLoginAsync("ada@example.com");
        var deviceB = await _api.LoginTokensAsync("ada@example.com");
        var deviceANewer = (await (await _api.RefreshAsync(deviceA.RefreshToken)).Content.ReadFromJsonAsync<TokensDto>(Ct))!;

        // Act: someone presents device A's old token again (a stolen copy).
        var reuse = await _api.RefreshAsync(deviceA.RefreshToken);

        // Assert: refused, and every other session of the user is dead too.
        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await _api.RefreshAsync(deviceANewer.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await _api.RefreshAsync(deviceB.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await QueryAsync(db => db.RefreshTokens.CountAsync(t => t.RevokedAt == null, Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Refresh_WhenTokenIsUnknown_ReturnsUnauthorized()
    {
        // Act
        var response = await _api.RefreshAsync("this-token-was-never-issued");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReadProblemAsync(response)).Type.ShouldBe("identity.invalid_refresh_token");
    }

    [Fact]
    public async Task Refresh_WhenTokenIsExpired_ReturnsUnauthorized()
    {
        // Arrange: move the expiry into the past (the real clock keeps running, so the data is changed instead).
        var tokens = await _api.RegisterAndLoginAsync("ada@example.com");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            await db.RefreshTokens.ExecuteUpdateAsync(s => s.SetProperty(t => t.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)), Ct);
        }

        // Act
        var response = await _api.RefreshAsync(tokens.RefreshToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Refresh_WhenTheSameTokenIsUsedConcurrently_ExactlyOneRequestSucceeds()
    {
        // Arrange
        var tokens = await _api.RegisterAndLoginAsync("ada@example.com");
        const int attempts = 5;

        // Act: five requests exchange the very same token at once.
        var responses = await Task.WhenAll(Enumerable.Range(0, attempts).Select(_ => _api.RefreshAsync(tokens.RefreshToken)));

        // Assert: a token can be exchanged only once, and the losers get a clean 401 (never a 500).
        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Unauthorized).ShouldBe(attempts - 1);
    }

    // ---- Logout ----

    [Fact]
    public async Task Logout_RevokesTheRefreshTokenAndIsIdempotent()
    {
        // Arrange
        var tokens = await _api.RegisterAndLoginAsync("ada@example.com");

        // Act
        var first = await _api.LogoutAsync(tokens.RefreshToken);
        var second = await _api.LogoutAsync(tokens.RefreshToken);
        var unknown = await _api.LogoutAsync("this-token-was-never-issued");

        // Assert
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await _api.RefreshAsync(tokens.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_OfOneSession_LeavesTheOtherSessionsWorking()
    {
        // Arrange
        var phone = await _api.RegisterAndLoginAsync("ada@example.com");
        var laptop = await _api.LoginTokensAsync("ada@example.com");

        // Act
        await _api.LogoutAsync(phone.RefreshToken);

        // Assert
        (await _api.RefreshAsync(laptop.RefreshToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ---- Database constraints ----

    [Fact]
    public async Task UsersTable_WhenTwoRowsDifferOnlyInEmailCase_RejectsTheSecondWithTheUniqueIndex()
    {
        // Arrange: bypass the application on purpose, to prove the database itself enforces uniqueness.
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO identity.users (id, email, password_hash, display_name, created_at) VALUES ({Guid.NewGuid()}, {"Ada@Example.com"}, {"x"}, {"Ada"}, {DateTimeOffset.UtcNow})", Ct);

        // Act
        var duplicate = await Should.ThrowAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO identity.users (id, email, password_hash, display_name, created_at) VALUES ({Guid.NewGuid()}, {"ada@example.com"}, {"x"}, {"Ada"}, {DateTimeOffset.UtcNow})", Ct));

        // Assert
        duplicate.SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        duplicate.ConstraintName.ShouldBe(UserConfiguration.EmailIndexName);
    }

    [Fact]
    public async Task RefreshTokensTable_WhenTwoRowsShareAHash_RejectsTheSecondWithTheUniqueIndex()
    {
        // Arrange
        await _api.RegisterAndLoginAsync("ada@example.com");
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var existing = await db.RefreshTokens.AsNoTracking().SingleAsync(Ct);

        // Act
        var duplicate = await Should.ThrowAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO identity.refresh_tokens (id, user_id, token_hash, created_at, expires_at) VALUES ({Guid.NewGuid()}, {existing.UserId.Value}, {existing.TokenHash}, {DateTimeOffset.UtcNow}, {DateTimeOffset.UtcNow.AddDays(1)})", Ct));

        // Assert
        duplicate.ConstraintName.ShouldBe(RefreshTokenConfiguration.TokenHashIndexName);
    }

    // ---- Helpers ----

    private static async Task<ProblemDetails> ReadProblemAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<ProblemDetails>(Ct))!;

    private async Task<T> QueryAsync<T>(Func<IdentityDbContext, Task<T>> query)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<IdentityDbContext>());
    }
}
