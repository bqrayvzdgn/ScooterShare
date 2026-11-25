using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;

namespace ScooterShare.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Base class for every module's <c>DbContext</c>. It enforces the persistence conventions from
/// ARCHITECTURE.md §4/§10 so modules cannot forget them:
/// <list type="bullet">
/// <item>everything lives in the module's own PostgreSQL schema (<see cref="Schema"/>), including the
/// EF migrations history table, so each module migrates independently;</item>
/// <item><c>snake_case</c> table/column/index names (EFCore.NamingConventions);</item>
/// <item>every strongly-typed ID is stored as a <c>uuid</c> column without per-property configuration;</item>
/// <item>the module's <c>outbox_messages</c> and <c>inbox_messages</c> tables.</item>
/// </list>
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    public const string MigrationsHistoryTable = "__ef_migrations_history";

    private static readonly ConcurrentDictionary<Type, Type[]> IdTypesByContext = new();

    protected ModuleDbContext(DbContextOptions options)
        : base(options)
    {
    }

    /// <summary>The PostgreSQL schema owned by this module, e.g. <c>fleet</c>.</summary>
    public abstract string Schema { get; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        // The connection itself is configured at registration time (AddDbContext(o => o.UseNpgsql(...))).
        // UseNpgsql without a connection string only amends the existing provider options.
        optionsBuilder
            .UseNpgsql(npgsql => npgsql.MigrationsHistoryTable(MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasDefaultSchema(Schema);

        // Every module owns an Outbox and an Inbox inside its own schema (ARCHITECTURE.md §13).
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        foreach (var idType in IdTypesByContext.GetOrAdd(GetType(), FindStronglyTypedIds))
        {
            configurationBuilder
                .Properties(idType)
                .HaveConversion(typeof(StronglyTypedIdConverter<>).MakeGenericType(idType));
        }
    }

    /// <summary>
    /// IDs live in the module itself or in a <c>.Contracts</c> project it references (a rental stores a
    /// <c>VehicleId</c>), so scan the context's assembly plus every referenced ScooterShare assembly.
    /// </summary>
    private static Type[] FindStronglyTypedIds(Type contextType)
    {
        var assemblies = new[] { contextType.Assembly }
            .Concat(contextType.Assembly.GetReferencedAssemblies()
                .Where(a => a.Name?.StartsWith("ScooterShare.", StringComparison.Ordinal) == true)
                .Select(Assembly.Load))
            .Distinct();

        return assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsValueType && !t.IsGenericTypeDefinition && t.GetInterfaces().Any(IsStronglyTypedIdOfItself(t)))
            .ToArray();

        static Func<Type, bool> IsStronglyTypedIdOfItself(Type type) => i =>
            i.IsGenericType
            && i.GetGenericTypeDefinition() == typeof(IStronglyTypedId<>)
            && i.GetGenericArguments()[0] == type;
    }
}
