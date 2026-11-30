using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Features.Shared;

/// <summary>What login and refresh hand back: a short-lived access token and a long-lived refresh token.</summary>
internal sealed record AuthTokensResponse(
    string AccessToken,
    string TokenType,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt)
{
    public const string BearerTokenType = "bearer";

    public static AuthTokensResponse Create(AccessToken accessToken, string refreshTokenSecret, DateTimeOffset refreshTokenExpiresAt)
    {
        ArgumentNullException.ThrowIfNull(accessToken);
        return new AuthTokensResponse(accessToken.Value, BearerTokenType, accessToken.ExpiresAt, refreshTokenSecret, refreshTokenExpiresAt);
    }
}
