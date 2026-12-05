using ScooterShare.BuildingBlocks.Contracts;
using ScooterShare.Modules.Fleet.Contracts;

namespace ScooterShare.Modules.Fleet.Infrastructure.Geo;

/// <summary>What the geo index stores about one available vehicle.</summary>
internal sealed record VehicleGeoEntry(VehicleId VehicleId, VehicleTypeId VehicleTypeId, string Code, int? BatteryPct, GeoPoint Location);

/// <summary>One search hit, closest first; <see cref="DistanceM"/> is measured from the search centre.</summary>
internal sealed record NearbyVehicle(VehicleId VehicleId, VehicleTypeId VehicleTypeId, string Code, int? BatteryPct, GeoPoint Location, double DistanceM);
