using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using ScooterShare.BuildingBlocks.Domain;
using ScooterShare.BuildingBlocks.Infrastructure.Persistence;
using ScooterShare.BuildingBlocks.Tests.Domain;

namespace ScooterShare.BuildingBlocks.Tests.Persistence;

/// <summary>
/// Checks the conventions <see cref="ModuleDbContext"/> applies. Building the model and generating SQL
/// needs the Npgsql provider but no running database, so these stay unit tests.
/// </summary>
[Trait("Category", "Unit")]
public sealed class ModuleDbContextTests
{
    [Fact]
    public void Model_DefaultSchema_IsModuleSchema()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var schema = context.Model.GetDefaultSchema();

        // Assert
        schema.ShouldBe(SampleDbContext.SchemaName);
    }

    [Fact]
    public void CreateScript_TablesAndColumns_AreSnakeCaseInModuleSchema()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var script = context.Database.GenerateCreateScript();

        // Assert
        script.ShouldContain("CREATE TABLE sample_module.parked_vehicles");
        script.ShouldContain("display_name text NOT NULL");
        script.ShouldContain("CONSTRAINT pk_parked_vehicles PRIMARY KEY (id)");
    }

    [Fact]
    public void CreateScript_StronglyTypedIds_AreUuidColumns()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var script = context.Database.GenerateCreateScript();

        // Assert
        script.ShouldContain("id uuid NOT NULL");
        script.ShouldContain("replaced_by_id uuid"); // nullable ID
        script.ShouldNotContain("replaced_by_id uuid NOT NULL");
    }

    [Fact]
    public void MigrationsHistory_Table_LivesInModuleSchema()
    {
        // Arrange
        using var context = CreateContext();

        // Act
        var script = context.GetService<IHistoryRepository>().GetCreateScript();

        // Assert
        script.ShouldContain($"CREATE TABLE {SampleDbContext.SchemaName}.{ModuleDbContext.MigrationsHistoryTable}");
    }

    [Fact]
    public void StronglyTypedId_RoundTrip_ThroughConverter_KeepsValue()
    {
        // Arrange
        var converter = new StronglyTypedIdConverter<TestId>();
        var id = TestId.New();

        // Act
        var stored = (Guid)converter.ConvertToProvider(id)!;
        var restored = (TestId)converter.ConvertFromProvider(stored)!;

        // Assert
        stored.ShouldBe(id.Value);
        restored.ShouldBe(id);
    }

    private static SampleDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SampleDbContext>()
            .UseNpgsql("Host=localhost;Database=unused")
            .Options);

    private sealed class ParkedVehicle : AggregateRoot<TestId>
    {
        public ParkedVehicle(TestId id, string displayName)
            : base(id)
        {
            DisplayName = displayName;
        }

        public string DisplayName { get; private set; }

        public TestId? ReplacedById { get; private set; }
    }

    private sealed class ParkedVehicleConfiguration : IEntityTypeConfiguration<ParkedVehicle>
    {
        public void Configure(EntityTypeBuilder<ParkedVehicle> builder)
        {
            builder.ToTable("parked_vehicles");
            builder.HasKey(v => v.Id);
            builder.Property(v => v.DisplayName).IsRequired();
            builder.Ignore(v => v.DomainEvents);
        }
    }

    private sealed class SampleDbContext(DbContextOptions<SampleDbContext> options) : ModuleDbContext(options)
    {
        public const string SchemaName = "sample_module";

        public override string Schema => SchemaName;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfiguration(new ParkedVehicleConfiguration());
        }
    }
}
