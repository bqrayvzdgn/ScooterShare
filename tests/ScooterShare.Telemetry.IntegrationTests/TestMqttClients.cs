using MQTTnet;
using MQTTnet.Adapter;
using MQTTnet.Formatter;
using Microsoft.Extensions.DependencyInjection;
using ScooterShare.Telemetry.Contracts.Devices;
using ScooterShare.Telemetry.Contracts.Mqtt;
using ScooterShare.Telemetry.Provisioning;

namespace ScooterShare.Telemetry.IntegrationTests;

/// <summary>Real MQTT 5 clients that play a scooter or the Telemetry service against the test broker.</summary>
internal static class TestMqttClients
{
    public static Task<IMqttClient> ConnectDeviceAsync(TelemetryServiceFixture fixture, Guid vehicleId, CancellationToken cancellationToken) =>
        ConnectAsync(
            fixture,
            DeviceCredentials.Username(vehicleId),
            DeviceCredentials.DerivePassword(TelemetryServiceFixture.ProvisioningSecret, vehicleId),
            cancellationToken);

    public static Task<IMqttClient> ConnectServiceAsync(TelemetryServiceFixture fixture, CancellationToken cancellationToken) =>
        ConnectAsync(fixture, TelemetryServiceFixture.ServiceUsername, TelemetryServiceFixture.ServicePassword, cancellationToken);

    public const string ObserverUsername = "test-observer";
    private const string ObserverPassword = "integration-test-observer-password";

    /// <summary>
    /// A test-only client that may read every device topic directly. The Telemetry service itself only reads through
    /// <c>$share</c> subscriptions, and MQTT never delivers retained messages to shared subscriptions, so checking the
    /// retained <c>status</c> needs a plain subscriber.
    /// </summary>
    public static async Task<IMqttClient> ConnectObserverAsync(TelemetryServiceFixture fixture, CancellationToken cancellationToken)
    {
        var brokerAccess = fixture.Services.GetRequiredService<BrokerAccessManager>();
        await brokerAccess.EnsureRoleAsync(
            new BrokerRole(
                ObserverUsername,
                "Integration tests: reads every device topic.",
                AllowWildcardSubscriptions: true,
                [
                    new BrokerAcl("subscribePattern", $"{MqttTopics.Root}/#"),
                    new BrokerAcl("publishClientReceive", $"{MqttTopics.Root}/#"),
                ]),
            cancellationToken);
        await brokerAccess.EnsureClientAsync(ObserverUsername, ObserverPassword, "Test observer", [ObserverUsername], cancellationToken);
        return await ConnectAsync(fixture, ObserverUsername, ObserverPassword, cancellationToken);
    }

    /// <summary>Connects and fails the test if the broker refuses the login.</summary>
    public static async Task<IMqttClient> ConnectAsync(TelemetryServiceFixture fixture, string? username, string? password, CancellationToken cancellationToken)
    {
        var (client, result) = await TryConnectAsync(fixture, username, password, cancellationToken);
        if (result != MqttClientConnectResultCode.Success)
        {
            client.Dispose();
            throw new InvalidOperationException($"The broker refused the login of '{username}': {result}");
        }

        return client;
    }

    /// <summary>
    /// Attempts a login and returns the broker's CONNACK reason code. MQTTnet 5 reports a refused login through the
    /// result (or, depending on the reason, an exception carrying the same information), so both are mapped here.
    /// </summary>
    public static async Task<MqttClientConnectResultCode> TryConnectResultAsync(
        TelemetryServiceFixture fixture, string? username, string? password, CancellationToken cancellationToken)
    {
        var (client, result) = await TryConnectAsync(fixture, username, password, cancellationToken);
        client.Dispose();
        return result;
    }

    private static async Task<(IMqttClient Client, MqttClientConnectResultCode Result)> TryConnectAsync(
        TelemetryServiceFixture fixture, string? username, string? password, CancellationToken cancellationToken)
    {
        var client = new MqttClientFactory().CreateMqttClient();
        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(fixture.MqttHost, fixture.MqttPort)
            .WithClientId($"test-{Guid.CreateVersion7():N}")
            .WithProtocolVersion(MqttProtocolVersion.V500)
            .WithCleanStart();
        if (username is not null)
        {
            options = options.WithCredentials(username, password);
        }

        try
        {
            var result = await client.ConnectAsync(options.Build(), cancellationToken);
            return (client, result.ResultCode);
        }
        catch (MqttConnectingFailedException)
        {
            return (client, MqttClientConnectResultCode.NotAuthorized);
        }
    }
}
