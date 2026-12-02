using System.Collections.Frozen;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ScooterShare.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Stores an enum as its snake_case name (<c>OnTrip</c> → <c>on_trip</c>), the spelling MDS and GBFS use, so a
/// row read in <c>psql</c> already speaks the standard. Names instead of numbers also keep the data valid when
/// enum members are reordered.
/// </summary>
public sealed class SnakeCaseEnumConverter<TEnum> : ValueConverter<TEnum, string>
    where TEnum : struct, Enum
{
    private static readonly FrozenDictionary<TEnum, string> Names =
        Enum.GetValues<TEnum>().ToFrozenDictionary(v => v, v => JsonNamingPolicy.SnakeCaseLower.ConvertName(v.ToString()));

    private static readonly FrozenDictionary<string, TEnum> Values =
        Names.ToFrozenDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    public SnakeCaseEnumConverter()
        : base(value => ToName(value), stored => FromName(stored))
    {
    }

    private static string ToName(TEnum value) => Names[value];

    private static TEnum FromName(string stored) =>
        Values.TryGetValue(stored, out var value)
            ? value
            : throw new InvalidOperationException($"'{stored}' is not a known {typeof(TEnum).Name} value.");
}
