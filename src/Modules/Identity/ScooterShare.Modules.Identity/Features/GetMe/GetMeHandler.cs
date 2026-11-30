using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Contracts;
using ScooterShare.Modules.Identity.Domain;
using ScooterShare.Modules.Identity.Features.Shared;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Features.GetMe;

internal sealed class GetMeHandler(IdentityDbContext db)
{
    public async Task<Result<UserResponse>> HandleAsync(UserId userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is null ? IdentityErrors.UserNotFound : UserResponse.From(user);
    }
}
