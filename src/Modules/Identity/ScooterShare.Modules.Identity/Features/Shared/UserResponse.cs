using ScooterShare.Modules.Identity.Domain;

namespace ScooterShare.Modules.Identity.Features.Shared;

internal sealed record UserResponse(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt)
{
    public static UserResponse From(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new UserResponse(user.Id.Value, user.Email, user.DisplayName, user.CreatedAt);
    }
}
