using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Domain;
using ScooterShare.Modules.Identity.Features.Shared;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Features.Refresh;

internal sealed record RefreshRequest(string? RefreshToken);

internal sealed partial class RefreshHandler(
    IdentityDbContext db,
    AccessTokenFactory accessTokens,
    IOptions<IdentityModuleOptions> options,
    TimeProvider timeProvider,
    ILogger<RefreshHandler> logger)
{
    public async Task<Result<AuthTokensResponse>> HandleAsync(RefreshRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return IdentityErrors.MissingField;
        }

        using var activity = IdentityTelemetry.ActivitySource.StartActivity("identity.refresh");
        var now = timeProvider.GetUtcNow();

        var presentedHash = RefreshTokenSecret.Hash(request.RefreshToken);
        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == presentedHash, cancellationToken);
        if (token is null)
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        // An already-replaced token is only ever presented again by someone holding a stolen copy (the real
        // client moved on to the successor). End every session of that user so the thief's copy dies too.
        if (token.WasRotated)
        {
            await RevokeAllActiveTokensAsync(token.UserId, now, cancellationToken);
            return IdentityErrors.InvalidRefreshToken;
        }

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == token.UserId, cancellationToken);
        if (user is null)
        {
            return IdentityErrors.InvalidRefreshToken;
        }

        var secret = RefreshTokenSecret.Generate();
        var rotated = token.Rotate(RefreshTokenSecret.Hash(secret), now, options.Value.RefreshTokenLifetime);
        if (rotated.IsFailure)
        {
            return rotated.Error;
        }

        db.RefreshTokens.Add(rotated.Value);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A parallel request rotated this very token first (xmin changed). Only one exchange may win.
            return IdentityErrors.InvalidRefreshToken;
        }

        return AuthTokensResponse.Create(accessTokens.Create(user), secret, rotated.Value.ExpiresAt);
    }

    private async Task RevokeAllActiveTokensAsync(Contracts.UserId userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var active = await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var activeToken in active)
        {
            activeToken.Revoke(now);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone else changed the same rows at the same moment; the next attempt sees the new state.
        }

        IdentityTelemetry.RefreshTokenReuseDetected.Add(1);
        LogReuseDetected(logger, userId.Value, active.Count);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refresh token reuse detected for user {UserId}; revoked {RevokedCount} active token(s)")]
    private static partial void LogReuseDetected(ILogger logger, Guid userId, int revokedCount);
}
