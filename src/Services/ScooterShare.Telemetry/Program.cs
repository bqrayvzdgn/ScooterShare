using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Observability;
using ScooterShare.Telemetry;

// The Telemetry service: the only component that talks MQTT to the scooters (ARCHITECTURE.md §3).
// 2.1: broker access control and device provisioning; 2.2: the device list the simulator reads.
var builder = WebApplication.CreateBuilder(args);

builder.AddScooterShareObservability("scootershare-telemetry", [TelemetryService.Name, MessagingTelemetry.Name]);
builder.Services.AddScooterShareApiDefaults();
builder.AddTelemetryService();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "ScooterShare Telemetry v1"));

app.MapScooterShareHealthChecks();
app.MapEndpointsFromAssembly(typeof(Program).Assembly);

await app.RunAsync();
