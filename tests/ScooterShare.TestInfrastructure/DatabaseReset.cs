using Npgsql;
using Respawn;

namespace ScooterShare.TestInfrastructure;

/// <summary>
/// Empties every table in the given schemas between tests (Respawn), so tests in a collection share the
/// containers but not their data. Schema and migration history tables are kept.
/// </summary>
public sealed class DatabaseReset
{
    private readonly string _connectionString;
    private readonly string[] _schemas;
    private Respawner? _respawner;

    public DatabaseReset(string connectionString, params string[] schemas)
    {
        _connectionString = connectionString;
        _schemas = schemas;
    }

    public async Task ResetAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        _respawner ??= await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = _schemas,
            TablesToIgnore = ["__ef_migrations_history"],
        });

        await _respawner.ResetAsync(connection);
    }
}
