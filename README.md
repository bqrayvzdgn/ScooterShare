# ScooterShare

An open-source backend for electric scooter sharing: a .NET 10 modular monolith
(`Identity`, `Fleet`, `Zones`, `Rentals`, `Billing`, `Notifications`), a separate
MQTT `Telemetry` service and a scooter `Simulator`.

> Status: work in progress — milestone **M1 (core version)**.
> The architecture (in Turkish) lives in [ARCHITECTURE.md](ARCHITECTURE.md); coding rules in [CLAUDE.md](CLAUDE.md).

## Stack

**In use:** .NET 10 · ASP.NET Core Minimal API · JWT + refresh tokens · PostgreSQL 17 + EF Core 10 ·
RabbitMQ + MassTransit 8 · hand-written Outbox/Inbox · Redis GEO · PostGIS + NetTopologySuite · OpenTelemetry → Aspire Dashboard ·
MQTT 5 device auth + per-device ACLs (Mosquitto 2.1 Dynamic Security + MQTTnet) ·
xUnit + Shouldly + Testcontainers + Respawn + NetArchTest · Docker Compose · GitHub Actions.

**Planned:** PostGIS zone queries · MQTT telemetry ingestion and device commands · GBFS v3 ·
role-based authorization + rate limiting · k6 load tests · test coverage · Kubernetes (kind) + Helm ·
Terraform · Trivy image scanning · continuous deployment ·
in-cluster monitoring (OTel Collector, Prometheus, Grafana, Loki, Tempo) with dashboards and alerts.

## What this project demonstrates

Each area counts as done only when it has working code, tests and a written explanation.
Full table (in Turkish): [ARCHITECTURE.md §1](ARCHITECTURE.md#yetkinlik-hedefleri).

| Area | How | Status |
|---|---|---|
| Testing | xUnit unit tests, integration tests against real containers (Testcontainers + Respawn), architecture tests, coverage in CI | In progress |
| Messaging | Hand-written Outbox/Inbox, idempotent consumers, `Idempotency-Key`, race conditions proven by tests | In progress |
| Security | JWT + refresh token rotation with reuse detection, role-based authorization, rate limiting | In progress |
| Database & observability | PostGIS geofencing, partitioned telemetry, query analysis, OpenTelemetry tracing across HTTP → RabbitMQ → MQTT, k6 load tests, Grafana dashboards and alerts | In progress |
| Architecture | Domain-Driven Design: modules as bounded contexts, aggregates, domain events, state machines | In progress |
| Infrastructure | Docker Compose, GitHub Actions CI/CD, Helm, Terraform, Kubernetes (kind) | Planned (milestone M3) |

## Getting started

Requirements: .NET 10 SDK, Docker.

```bash
docker compose -f deploy/docker-compose.yml up -d     # infrastructure
dotnet build
dotnet test                                           # needs Docker (Testcontainers)
docker compose -f deploy/docker-compose.yml --profile demo up -d --build   # everything + simulated scooters
```

The broker allows no anonymous clients. Each scooter logs in with its vehicle ID and a password derived from
`DEVICE_PROVISIONING_SECRET` (see `.env.example`); it can only publish to its own `v1/scooters/{id}/...` topics.
After pulling this change into an existing local setup, run `docker compose -f deploy/docker-compose.yml down -v` once
so vehicles registered earlier get device users too.

## Hard problems solved (and tested)

- Two people renting the same scooter at the same time
- Unlock command without an acknowledgement from the device

More (duplicate/out-of-order MQTT messages, GPS drift, lost connectivity) arrive in milestone M2.

## License

[MIT](LICENSE)
