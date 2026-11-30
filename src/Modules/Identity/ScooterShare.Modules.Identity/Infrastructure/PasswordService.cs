using Microsoft.AspNetCore.Identity;

namespace ScooterShare.Modules.Identity.Infrastructure;

/// <summary>
/// Hashes and checks passwords with ASP.NET Core's <see cref="PasswordHasher{TUser}"/> (PBKDF2 with a random
/// salt per password; the algorithm and iteration count are stored inside the hash, so they can be raised later
/// without breaking existing accounts). Only this hasher is used from ASP.NET Core Identity, not the full framework.
/// </summary>
internal sealed class PasswordService
{
    // The default hasher ignores the "user" argument; a constant keeps it independent of our User type.
    private const string UnusedUser = "";

    private readonly PasswordHasher<string> _hasher = new();
    private readonly string _dummyHash;

    public PasswordService()
    {
        _dummyHash = _hasher.HashPassword(UnusedUser, Guid.NewGuid().ToString("N"));
    }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        return _hasher.HashPassword(UnusedUser, password);
    }

    public bool Verify(string passwordHash, string password)
    {
        ArgumentNullException.ThrowIfNull(passwordHash);
        ArgumentNullException.ThrowIfNull(password);
        return _hasher.VerifyHashedPassword(UnusedUser, passwordHash, password) != PasswordVerificationResult.Failed;
    }

    /// <summary>
    /// Burns the same time as a real check. Without it, "unknown e-mail" answers noticeably faster than
    /// "wrong password", and the difference reveals which addresses have an account.
    /// </summary>
    public void SpendTimeLikeAVerification(string password) => _ = Verify(_dummyHash, password);
}
