using Microsoft.EntityFrameworkCore;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Infrastructure;

namespace ScooterShare.Telemetry.Features.ListDevices;

/// <summary>
/// <c>GET /devices</c>: the scooters that have a broker user. The simulator reads it to know which vehicle IDs to
/// play (K23); the IDs are random UUIDs from Fleet's seed, so there is no other way to learn them without a monolith
/// reference.
/// </summary>
internal sealed class ListDevicesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/devices", HandleAsync)
            .WithName("ListDevices")
            .WithTags("Devices")
            .WithSummary("List the scooters that have an MQTT broker user")
            .WithDescription("""
                Internal endpoint of the Telemetry service (not exposed to riders). Lists every provisioned device,
                oldest first. Contains no secrets: a device password can only be derived with the provisioning secret.
                Example response: {"devices":[{"vehicleId":"0193a8f2-...","mqttUsername":"0193a8f2-...","provisionedAt":"2026-12-06T12:00:00+00:00"}]}
                """)
            .Produces<ProvisionedDevicesResponse>();
    }

    private static async Task<IResult> HandleAsync(TelemetryDbContext db, CancellationToken cancellationToken)
    {
        var devices = await db.Devices
            .AsNoTracking()
            .OrderBy(d => d.ProvisionedAt)
            .ThenBy(d => d.VehicleId)
            .Select(d => new ProvisionedDevice(d.VehicleId, d.MqttUsername, d.ProvisionedAt))
            .ToListAsync(cancellationToken);

        return Results.Ok(new ProvisionedDevicesResponse(devices));
    }
}
