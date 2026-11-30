using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Domain;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Features.Logout;

internal sealed record LogoutRequest(string? RefreshToken);

internal sealed class LogoutHandler(IdentityDbContext db, TimeProvider timeProvider)
{
    public async Task<Result> HandleAsync(LogoutRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return IdentityErrors.MissingField;
        }

        // Logging out twice, or with a token that never existed, is not an error: the end state is the same
        // and the answer must not reveal which tokens are real.
        var presentedHash = RefreshTokenSecret.Hash(request.RefreshToken);
        var token = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == presentedHash, cancellationToken);
        if (token is not null)
        {
            token.Revoke(timeProvider.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
