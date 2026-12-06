using System.Reflection;

namespace ScooterShare.ArchitectureTests;

/// <summary>
/// Discovers the real system by walking the references of the API host: every module is registered
/// there, so a new module is picked up automatically without touching these tests. The fixture modules
/// are not referenced by the API and therefore never show up here.
/// </summary>
internal static class SystemAssemblies
{
    private static readonly Lazy<Assembly[]> All = new(Discover);

    public static IReadOnlyList<Assembly> Everything => All.Value;

    public static Assembly Api => typeof(Program).Assembly;

    /// <summary>The separate Telemetry host; loaded by name because it is not referenced by the API.</summary>
    public static Assembly TelemetryService => Assembly.Load("ScooterShare.Telemetry");

    public static Assembly TelemetryContracts => Assembly.Load(TelemetryContractsName);

    public const string TelemetryContractsName = "ScooterShare.Telemetry.Contracts";

    /// <summary>The scooter simulator; loaded by name like the Telemetry service.</summary>
    public static Assembly Simulator => Assembly.Load("ScooterShare.Simulator");

    public const string BuildingBlocksContractsName = "ScooterShare.BuildingBlocks.Contracts";

    public static IEnumerable<Assembly> BuildingBlocks =>
        All.Value.Where(a => a.GetName().Name!.StartsWith("ScooterShare.BuildingBlocks.", StringComparison.Ordinal));

    public static IEnumerable<Assembly> ModuleImplementations =>
        All.Value.Where(a => IsModule(a) && !IsContracts(a));

    public static IEnumerable<Assembly> ModuleContracts =>
        All.Value.Where(a => IsModule(a) && IsContracts(a));

    private static bool IsModule(Assembly a) => a.GetName().Name!.StartsWith("ScooterShare.Modules.", StringComparison.Ordinal);

    private static bool IsContracts(Assembly a) => a.GetName().Name!.EndsWith(".Contracts", StringComparison.Ordinal);

    private static Assembly[] Discover()
    {
        var found = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        var pending = new Stack<Assembly>([Api]);
        while (pending.TryPop(out var assembly))
        {
            if (!found.TryAdd(assembly.GetName().Name!, assembly))
            {
                continue;
            }

            foreach (var reference in assembly.GetReferencedAssemblies().Where(r => r.Name!.StartsWith("ScooterShare.", StringComparison.Ordinal)))
            {
                pending.Push(Assembly.Load(reference));
            }
        }

        return [.. found.Values.OrderBy(a => a.GetName().Name, StringComparer.Ordinal)];
    }
}
