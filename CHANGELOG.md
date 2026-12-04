# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Initial .NET 10 modular monolith structure (`Identity`, `Fleet`, `Zones`, `Rentals`, `Billing`, `Notifications`), `Telemetry` MQTT service, and `Simulator`.
- Docker Compose infrastructure setup (PostgreSQL/PostGIS, Redis, RabbitMQ, Mosquitto).
- CI workflow for build, unit/architecture tests, and Testcontainers integration tests.
- Fleet module: vehicle types, vehicle registration (`VehicleRegistered` via the Outbox) and an idempotent development seed (`Fleet:Seed`).
- Fleet module: MDS vehicle state machine with state history (`vehicle_state_history`) and `VehicleStateChanged` via the Outbox; invalid transitions are rejected with `fleet.invalid_state_transition`.
