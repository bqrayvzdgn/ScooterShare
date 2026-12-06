using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Observability;
using ScooterShare.Telemetry;

// The Telemetry service: the only component that talks MQTT to the scooters (ARCHITECTURE.md §3).
// Step 2.1 brings the skeleton: broker access control and device provisioning. Ingestion follows in 2.3.
var builder = WebApplication.CreateBuilder(args);

builder.AddScooterShareObservability("scootershare-telemetry", [TelemetryService.Name, MessagingTelemetry.Name]);
builder.Services.AddScooterShareApiDefaults();
builder.AddTelemetryService();

var app = builder.Build();

app.UseExceptionHandler();
app.MapScooterShareHealthChecks();

await app.RunAsync();
