using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ScooterShare.Simulator.Devices;
using ScooterShare.Simulator.Simulation;

// The scooter simulator: plays every provisioned scooter over MQTT, the way real firmware would (ARCHITECTURE.md §16).
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<SimulatorOptions>()
    .BindConfiguration(SimulatorOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddOptions<ScooterDeviceOptions>()
    .BindConfiguration(ScooterDeviceOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddSingleton<DeviceStateStore>();
builder.Services.AddHttpClient<TelemetryDevicesClient>((services, http) =>
    http.BaseAddress = services.GetRequiredService<IOptions<SimulatorOptions>>().Value.TelemetryBaseUrl);
builder.Services.AddHostedService<SimulationService>();
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health");

await app.RunAsync();
