using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Domain;
using ScooterShare.Modules.Identity.Features.Shared;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Features.Login;

internal sealed record LoginRequest(string? Email, string? Password);

internal sealed class LoginHandler(
    IdentityDbContext db,
    PasswordService passwords,
    AccessTokenFactory accessTokens,
    IOptions<IdentityModuleOptions> options,
    TimeProvider timeProvider)
{
    public async Task<Result<AuthTokensResponse>> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Email) || request.Password is null)
        {
            return IdentityErrors.MissingField;
        }

        // An over-long password cannot be a real one; refuse it before spending time hashing it.
        if (request.Password.Length > options.Value.MaxPasswordLength)
        {
            return RejectCredentials();
        }

        var email = User.NormalizeEmail(request.Email);
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null)
        {
            passwords.SpendTimeLikeAVerification(request.Password);
            return RejectCredentials();
        }

        if (!passwords.Verify(user.PasswordHash, request.Password))
        {
            return RejectCredentials();
        }

        var now = timeProvider.GetUtcNow();
        var secret = RefreshTokenSecret.Generate();
        var refreshToken = RefreshToken.Issue(user.Id, RefreshTokenSecret.Hash(secret), now, options.Value.RefreshTokenLifetime);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(cancellationToken);

        return AuthTokensResponse.Create(accessTokens.Create(user), secret, refreshToken.ExpiresAt);
    }

    private static Error RejectCredentials()
    {
        IdentityTelemetry.LoginsFailed.Add(1);
        return IdentityErrors.InvalidCredentials;
    }
}
