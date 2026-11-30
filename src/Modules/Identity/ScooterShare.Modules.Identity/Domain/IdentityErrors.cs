using ScooterShare.BuildingBlocks.Domain;

namespace ScooterShare.Modules.Identity.Domain;

/// <summary>Every business error the module can return; the code ends up in the response's <c>type</c> field.</summary>
internal static class IdentityErrors
{
    public static readonly Error InvalidEmail = Error.Validation(
        "identity.invalid_email", "The e-mail address is not valid.");

    public static readonly Error InvalidDisplayName = Error.Validation(
        "identity.invalid_display_name", "The display name must not be empty or too long.");

    public static readonly Error MissingField = Error.Validation(
        "identity.missing_field", "A required field is missing.");

    public static Error PasswordTooShort(int minLength) => Error.Validation(
        "identity.password_too_short", $"The password must be at least {minLength} characters long.");

    public static Error PasswordTooLong(int maxLength) => Error.Validation(
        "identity.password_too_long", $"The password must be at most {maxLength} characters long.");

    public static readonly Error EmailAlreadyRegistered = Error.Conflict(
        "identity.email_already_registered", "An account with this e-mail address already exists.");

    // Same answer for "no such user" and "wrong password", so the API cannot be used to find out who has an account.
    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "identity.invalid_credentials", "The e-mail address or password is incorrect.");

    public static readonly Error InvalidRefreshToken = Error.Unauthorized(
        "identity.invalid_refresh_token", "The refresh token is invalid, expired or already used.");

    public static readonly Error UserNotFound = Error.NotFound(
        "identity.user_not_found", "The user does not exist.");
}
