using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace ScooterShare.TestInfrastructure;

/// <summary>
/// A real Mosquitto broker for integration tests, started with the repository's own
/// <c>deploy/mosquitto/mosquitto.conf</c> (copied next to the test binaries), so the tests exercise exactly the
/// configuration that runs in Docker Compose: no anonymous access, Dynamic Security plugin, admin password from
/// <c>MOSQUITTO_DYNSEC_PASSWORD</c>.
/// </summary>
/// <remarks>
/// Testcontainers has no Mosquitto module, so the generic <see cref="ContainerBuilder"/> is used: image, port, file
/// and a wait strategy ("ready when this line appears in the log") are all a module would add.
/// </remarks>
public sealed class MosquittoContainer : IAsyncDisposable
{
    /// <summary>Same image as deploy/docker-compose.yml; 2.1+ is needed for <c>%u</c> in Dynamic Security ACLs.</summary>
    public const string Image = "eclipse-mosquitto:2.1.4-alpine";

    public const string AdminUsername = "admin";

    /// <summary>Mosquitto requires at least 12 characters for the generated admin.</summary>
    public const string AdminPassword = "integration-test-mqtt-admin";

    private const int MqttPort = 1883;

    private readonly IContainer _container = new ContainerBuilder(Image)
        .WithEnvironment("MOSQUITTO_DYNSEC_PASSWORD", AdminPassword)
        .WithResourceMapping(
            FilePath.Of(Path.Combine(AppContext.BaseDirectory, "Mosquitto", "mosquitto.conf")),
            DirectoryPath.Of("/mosquitto/config/"))
        .WithPortBinding(MqttPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("mosquitto version .* running"))
        .Build();

    public string Host => _container.Hostname;

    public int Port => _container.GetMappedPublicPort(MqttPort);

    public Task StartAsync(CancellationToken cancellationToken = default) => _container.StartAsync(cancellationToken);

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
