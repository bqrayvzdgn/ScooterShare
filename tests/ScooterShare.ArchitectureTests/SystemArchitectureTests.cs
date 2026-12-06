using System.Reflection;

namespace ScooterShare.ArchitectureTests;

/// <summary>Runs every rule against the real system. A violation in any module fails CI.</summary>
[Trait("Category", "Unit")]
public sealed class SystemArchitectureTests
{
    [Fact]
    public void Discovery_FromApiHost_FindsBuildingBlocks()
    {
        // Guards against the other tests passing vacuously because nothing was discovered.
        var names = SystemAssemblies.Everything.Select(a => a.GetName().Name).ToList();

        names.ShouldContain("ScooterShare.Api");
        names.ShouldContain("ScooterShare.BuildingBlocks.Contracts");
        names.ShouldContain("ScooterShare.BuildingBlocks.Domain");
        names.ShouldContain("ScooterShare.BuildingBlocks.Infrastructure");
    }

    [Fact]
    public void Modules_References_OnlyBuildingBlocksAndContracts() =>
        AssertNoViolations(SystemAssemblies.ModuleImplementations, ArchitectureRules.ModuleReferencesOnlyBuildingBlocksAndContracts);

    [Fact]
    public void ModuleContracts_References_OnlyOtherContracts() =>
        AssertNoViolations(SystemAssemblies.ModuleContracts, ArchitectureRules.ContractsReferenceOnlyContracts);

    [Fact]
    public void Modules_PublicTypes_OnlyRegistrationClass() =>
        AssertNoViolations(SystemAssemblies.ModuleImplementations, ArchitectureRules.OnlyRegistrationClassIsPublic);

    [Fact]
    public void Modules_Publishing_OnlyThroughOutbox() =>
        AssertNoViolations(SystemAssemblies.ModuleImplementations, ArchitectureRules.NoDirectPublish);

    [Fact]
    public void Monolith_Dependencies_HaveNoMqtt() =>
        AssertNoViolations(SystemAssemblies.Everything, ArchitectureRules.NoMqtt);

    [Fact]
    public void TelemetryService_References_OnlyBuildingBlocksAndOwnContracts() =>
        ArchitectureRules.ServiceReferencesOnlyBuildingBlocksAndOwnContracts(SystemAssemblies.TelemetryService, SystemAssemblies.TelemetryContractsName)
            .ShouldBeEmpty();

    [Fact]
    public void Simulator_References_OnlyTheDeviceContract() =>
        ArchitectureRules.ReferencesOnly(
                SystemAssemblies.Simulator,
                new HashSet<string>(StringComparer.Ordinal) { SystemAssemblies.TelemetryContractsName, SystemAssemblies.BuildingBlocksContractsName })
            .ShouldBeEmpty();

    [Fact]
    public void TelemetryContracts_References_OnlyOtherContracts() =>
        ArchitectureRules.ContractsReferenceOnlyContracts(SystemAssemblies.TelemetryContracts).ShouldBeEmpty();

    [Fact]
    public void TelemetryContracts_Dependencies_HaveNoInfrastructure() =>
        ArchitectureRules.HasNoInfrastructureDependencies(SystemAssemblies.TelemetryContracts).ShouldBeEmpty();

    [Fact]
    public void BuildingBlocks_References_HaveNoModulesOrHost() =>
        AssertNoViolations(SystemAssemblies.BuildingBlocks, ArchitectureRules.BuildingBlockIsIndependent);

    [Fact]
    public void DomainAndContractsBuildingBlocks_References_HaveNoInfrastructure() =>
        AssertNoViolations(
            SystemAssemblies.BuildingBlocks.Where(a => !a.GetName().Name!.EndsWith(".Infrastructure", StringComparison.Ordinal)),
            ArchitectureRules.HasNoInfrastructureDependencies);

    private static void AssertNoViolations(IEnumerable<Assembly> assemblies, Func<Assembly, IReadOnlyList<string>> rule)
    {
        var violations = assemblies.SelectMany(rule).ToList();
        violations.ShouldBeEmpty(string.Join(Environment.NewLine, violations));
    }
}
