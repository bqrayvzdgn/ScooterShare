using ScooterShare.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Api;
using ScooterShare.BuildingBlocks.Infrastructure.Messaging;
using ScooterShare.BuildingBlocks.Infrastructure.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.AddScooterShareObservability("scootershare-api", Modules.ActivitySourceAndMeterNames);
builder.Services.AddScooterShareApiDefaults();

var postgres = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Connection string 'Postgres' is missing.");
var redis = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Connection string 'Redis' is missing.");

builder.Services.AddHealthChecks()
    .AddNpgSql(postgres, name: "postgres")
    .AddRedis(redis, name: "redis");

// RabbitMQ via MassTransit; modules pass their assemblies so their consumers are registered.
builder.AddScooterShareMessaging(Modules.Assemblies);
builder.AddModules();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "ScooterShare API v1"));

app.MapScooterShareHealthChecks();
app.MapModules();

await app.RunAsync();

/// <summary>Entry point; public so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
