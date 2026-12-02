using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.Modules.Identity.Domain;
using ScooterShare.Modules.Identity.Features.Shared;
using ScooterShare.Modules.Identity.Infrastructure;

namespace ScooterShare.Modules.Identity.Features.Register;

internal sealed record RegisterRequest(string? Email, string? Password, string? DisplayName);

internal sealed class RegisterHandler(
    IdentityDbContext db,
    PasswordService passwords,
    IOptions<IdentityModuleOptions> options,
    TimeProvider timeProvider)
{
    public async Task<Result<UserResponse>> HandleAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Email) || request.Password is null || request.DisplayName is null)
        {
            return IdentityErrors.MissingField;
        }

        var policy = options.Value;
        if (request.Password.Length < policy.MinPasswordLength)
        {
            return IdentityErrors.PasswordTooShort(policy.MinPasswordLength);
        }

        if (request.Password.Length > policy.MaxPasswordLength)
        {
            return IdentityErrors.PasswordTooLong(policy.MaxPasswordLength);
        }

        var registered = User.Register(request.Email, passwords.Hash(request.Password), request.DisplayName, timeProvider.GetUtcNow());
        if (registered.IsFailure)
        {
            return registered.Error;
        }

        var user = registered.Value;

        // Friendly early answer for the common case. It is NOT what guarantees uniqueness: two requests can both
        // pass this check, so the unique index below is the real referee.
        if (await db.Users.AnyAsync(u => u.Email == user.Email, cancellationToken))
        {
            return IdentityErrors.EmailAlreadyRegistered;
        }

        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            return IdentityErrors.EmailAlreadyRegistered;
        }

        IdentityTelemetry.UsersRegistered.Add(1);
        return UserResponse.From(user);
    }
}
