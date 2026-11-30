using System.Net.Mail;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.Modules.Identity.Contracts;

namespace ScooterShare.Modules.Identity.Domain;

internal sealed record UserRegisteredDomainEvent(UserId UserId, string Email, string DisplayName, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>
/// An account. The aggregate only ever sees the password <em>hash</em>: hashing is a cost-heavy
/// infrastructure concern, and the plain password must never reach the domain model.
/// </summary>
internal sealed class User : AggregateRoot<UserId>
{
    /// <summary>The longest valid e-mail address (RFC 5321); also the width of the database column.</summary>
    public const int MaxEmailLength = 254;

    public const int MaxDisplayNameLength = 80;

    private User(UserId id, string email, string passwordHash, string displayName, DateTimeOffset createdAt)
        : base(id)
    {
        Email = email;
        PasswordHash = passwordHash;
        DisplayName = displayName;
        CreatedAt = createdAt;
    }

    public string Email { get; private set; }

    public string PasswordHash { get; private set; }

    public string DisplayName { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>E-mail addresses are compared case-insensitively, so they are stored in one canonical form.</summary>
    public static string NormalizeEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToLowerInvariant();
    }

    public static Result<User> Register(string email, string passwordHash, string displayName, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);

        var normalizedEmail = NormalizeEmail(email ?? string.Empty);
        if (!IsValidEmail(normalizedEmail))
        {
            return IdentityErrors.InvalidEmail;
        }

        var trimmedName = displayName?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > MaxDisplayNameLength)
        {
            return IdentityErrors.InvalidDisplayName;
        }

        var user = new User(UserId.New(), normalizedEmail, passwordHash, trimmedName, now);
        user.Raise(new UserRegisteredDomainEvent(user.Id, normalizedEmail, trimmedName, now));
        return user;
    }

    private static bool IsValidEmail(string email) =>
        email.Length is > 0 and <= MaxEmailLength
        && MailAddress.TryCreate(email, out var parsed)
        && parsed.Address == email;
}
