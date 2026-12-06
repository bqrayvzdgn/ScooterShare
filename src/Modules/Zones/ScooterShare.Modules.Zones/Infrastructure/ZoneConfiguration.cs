using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;
using ScooterShare.Modules.Zones.Domain;

namespace ScooterShare.Modules.Zones.Infrastructure;

internal sealed class ZoneConfiguration : IEntityTypeConfiguration<Zone>
{
    /// <summary>The shadow property that holds the polygon (K26); the domain class has no geometry.</summary>
    public const string AreaProperty = "Area";

    public const string AreaIndexName = "ix_zones_geom";

    public void Configure(EntityTypeBuilder<Zone> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("zones");
        builder.HasKey(z => z.Id);
        builder.Property(z => z.Name).HasMaxLength(Zone.MaxNameLength).IsRequired();
        builder.Property(z => z.NameLanguage).HasMaxLength(Zone.MaxLanguageLength).IsRequired();
        builder.HasIndex(z => z.Priority);

        // geometry(MultiPolygon, 4326): PostGIS checks the type and SRID on every write. A GiST index is an R-tree
        // over each zone's bounding box; "which zones contain this point?" then reads only the few zones whose box
        // holds the point instead of testing every polygon.
        builder.Property<MultiPolygon>(AreaProperty)
            .HasColumnName("geom")
            .HasColumnType("geometry(MultiPolygon, 4326)")
            .IsRequired();
        builder.HasIndex(AreaProperty).HasMethod("gist").HasDatabaseName(AreaIndexName);

        builder.OwnsMany(z => z.Rules, rules =>
        {
            rules.ToTable("zone_rules");
            rules.WithOwner().HasForeignKey("ZoneId");
            rules.Property<int>("Id");
            rules.HasKey("Id");
            rules.HasIndex("ZoneId", nameof(ZoneRule.Position)).IsUnique();
            rules.Property(r => r.VehicleTypeIds).HasColumnType("uuid[]");
        });
        builder.Navigation(z => z.Rules).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(z => z.DomainEvents);
    }
}

internal sealed class GlobalRuleConfiguration : IEntityTypeConfiguration<GlobalRule>
{
    public void Configure(EntityTypeBuilder<GlobalRule> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("global_rules");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => r.Position).IsUnique();
        builder.Property(r => r.VehicleTypeIds).HasColumnType("uuid[]");
    }
}

internal sealed class ZoneImportConfiguration : IEntityTypeConfiguration<Import.ZoneImport>
{
    public void Configure(EntityTypeBuilder<Import.ZoneImport> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("zone_imports");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Sha256).HasMaxLength(Import.ZoneImport.HashLength).IsFixedLength().IsRequired();
        builder.HasIndex(i => i.ImportedAt);
    }
}
