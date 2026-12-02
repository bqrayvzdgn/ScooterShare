using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ScooterShare.BuildingBlocks.Infrastructure.Persistence;

public static class PostgresErrors
{
    /// <summary>
    /// True when PostgreSQL rejected the write because a unique index would have been violated (error 23505).
    /// This is how the database settles a race that the application-level "does it exist already?" check lost.
    /// </summary>
    public static bool IsUniqueViolation(DbUpdateException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
    }
}
