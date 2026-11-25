# ScooterShare

An open-source backend for electric scooter sharing: a .NET 10 modular monolith
(`Identity`, `Fleet`, `Zones`, `Rentals`, `Billing`, `Notifications`), a separate
MQTT `Telemetry` service and a scooter `Simulator`.

> Status: work in progress — milestone **M1 (core version)**.
> The architecture (in Turkish) lives in [ARCHITECTURE.md](ARCHITECTURE.md); coding rules in [CLAUDE.md](CLAUDE.md).

## Stack

PostgreSQL 17 + PostGIS · Redis 7 · RabbitMQ + MassTransit 8 · Mosquitto (MQTT 5) + MQTTnet ·
OpenTelemetry → Aspire Dashboard · xUnit + Testcontainers.

## Getting started

Requirements: .NET 10 SDK, Docker.

```bash
docker compose -f deploy/docker-compose.yml up -d     # infrastructure
dotnet build
dotnet test                                           # needs Docker (Testcontainers)
```

## Hard problems solved (and tested)

- Two people renting the same scooter at the same time
- Unlock command without an acknowledgement from the device

More (duplicate/out-of-order MQTT messages, GPS drift, lost connectivity) arrive in milestone M2.

## License

[MIT](LICENSE)
