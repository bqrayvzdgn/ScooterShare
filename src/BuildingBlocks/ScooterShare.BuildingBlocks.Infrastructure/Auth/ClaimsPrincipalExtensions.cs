using System.Security.Claims;

namespace ScooterShare.BuildingBlocks.Infrastructure.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The authenticated user's id from the <c>sub</c> claim, or <c>null</c> when absent or malformed.</summary>
    public static Guid? GetUserId(this ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var value = principal.FindFirstValue(AuthenticationExtensions.SubjectClaim);
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
