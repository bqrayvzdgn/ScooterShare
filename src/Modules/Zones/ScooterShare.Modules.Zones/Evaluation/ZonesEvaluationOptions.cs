using System.ComponentModel.DataAnnotations;

namespace ScooterShare.Modules.Zones.Evaluation;

/// <summary>Bound from <c>Zones:Evaluation</c> and validated at startup.</summary>
internal sealed class ZonesEvaluationOptions
{
    public const string SectionName = "Zones:Evaluation";

    /// <summary>
    /// The most GPS error the end-of-ride check forgives (ARCHITECTURE.md §9.3): a fix reported with 40 m accuracy
    /// still only gets this much slack, so a bad fix cannot open a forbidden zone.
    /// </summary>
    [Range(0, 100)]
    public double EndToleranceMaxM { get; set; }
}
