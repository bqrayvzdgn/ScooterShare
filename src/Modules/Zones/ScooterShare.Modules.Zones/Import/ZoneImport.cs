namespace ScooterShare.Modules.Zones.Import;

/// <summary>A row of <c>zones.zone_imports</c>: which file is loaded, so the same file is not imported twice (K26).</summary>
internal sealed class ZoneImport
{
    /// <summary>SHA-256 as lowercase hex.</summary>
    public const int HashLength = 64;

    private ZoneImport()
    {
        Sha256 = string.Empty;
    }

    public ZoneImport(string sha256, DateTimeOffset importedAt, int zoneCount)
    {
        Id = Guid.CreateVersion7();
        Sha256 = sha256;
        ImportedAt = importedAt;
        ZoneCount = zoneCount;
    }

    public Guid Id { get; private set; }

    public string Sha256 { get; private set; }

    public DateTimeOffset ImportedAt { get; private set; }

    public int ZoneCount { get; private set; }
}
