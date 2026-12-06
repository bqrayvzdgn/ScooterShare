using System.Net.Http.Json;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.TestInfrastructure;
using FleetVehicleRegistered = ScooterShare.Modules.Fleet.Contracts.VehicleRegistered;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary><c>GET /devices</c>: how the simulator learns which scooters exist (K23).</summary>
[Collection(TelemetryServiceTestGroup.Name)]
[Trait("Category", "Integration")]
public sealed class ListDevicesTests(TelemetryServiceFixture fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListDevices_WhenVehicleIsProvisioned_IncludesItWithItsMqttUsername()
    {
        // Arrange
        var vehicleId = Guid.CreateVersion7();
        await fixture.FleetBus.PublishAsync(
            new FleetVehicleRegistered { VehicleId = vehicleId, VehicleTypeId = Guid.CreateVersion7(), OccurredAt = TimeProvider.System.GetUtcNow() },
            Ct);
        using var http = fixture.CreateClient();

        // Act
        var device = await Eventually.UntilAsync(
            async ct => (await http.GetFromJsonAsync<ProvisionedDevicesResponse>("/devices", ct))!.Devices.SingleOrDefault(d => d.VehicleId == vehicleId),
            d => d is not null,
            Ct,
            because: "the device should be listed once Telemetry has provisioned it");

        // Assert
        device!.MqttUsername.ShouldBe(DeviceCredentials.Username(vehicleId));
    }
}
