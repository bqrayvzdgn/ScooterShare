using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace ScooterShare.Modules.Identity.IntegrationTests;

public sealed record TokensDto(string AccessToken, string TokenType, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt);

public sealed record UserDto(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt);

/// <summary>A thin wrapper that speaks the Identity HTTP API, so the tests read like the scenarios they check.</summary>
internal sealed class IdentityApiClient(HttpClient http)
{
    public const string DefaultPassword = "correct horse battery";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Task<HttpResponseMessage> RegisterAsync(string email, string? password = DefaultPassword, string? displayName = "Ada") =>
        http.PostAsJsonAsync("/auth/register", new { email, password, displayName }, Ct);

    public Task<HttpResponseMessage> LoginAsync(string email, string password = DefaultPassword) =>
        http.PostAsJsonAsync("/auth/login", new { email, password }, Ct);

    public Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        http.PostAsJsonAsync("/auth/refresh", new { refreshToken }, Ct);

    public Task<HttpResponseMessage> LogoutAsync(string refreshToken) =>
        http.PostAsJsonAsync("/auth/logout", new { refreshToken }, Ct);

    public Task<HttpResponseMessage> GetMeAsync(string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/users/me");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        return http.SendAsync(request, Ct);
    }

    /// <summary>Registers the account and logs in, returning the tokens of that first session.</summary>
    public async Task<TokensDto> RegisterAndLoginAsync(string email)
    {
        (await RegisterAsync(email)).StatusCode.ShouldBe(System.Net.HttpStatusCode.Created);
        return await LoginTokensAsync(email);
    }

    public async Task<TokensDto> LoginTokensAsync(string email)
    {
        var response = await LoginAsync(email);
        response.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<TokensDto>(Ct))!;
    }
}
