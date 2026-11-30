# Contributing to ScooterShare

Thank you for your interest in contributing to **ScooterShare**!

Before you start, please read our [Code of Conduct](CODE_OF_CONDUCT.md).
For architecture details and coding conventions, see [ARCHITECTURE.md](ARCHITECTURE.md) and [CLAUDE.md](CLAUDE.md) (both currently written in Turkish).

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/) (see [global.json](global.json) for the pinned version)
- [Docker](https://www.docker.com/) & Docker Compose (required for infrastructure and Testcontainers integration tests)

## Getting Started

1. **Fork and clone** the repository:
   ```bash
   git clone https://github.com/<your-username>/ScooterShare.git
   cd ScooterShare
   ```

2. **Copy the environment template** if running locally:
   ```bash
   cp .env.example .env
   ```

3. **Start the infrastructure** (PostgreSQL/PostGIS, Redis, RabbitMQ, Mosquitto):
   ```bash
   docker compose -f deploy/docker-compose.yml up -d
   ```

4. **Build and run tests**:
   ```bash
   dotnet build
   dotnet test --filter "Category=Unit"         # Fast unit & architecture tests (no Docker needed)
   dotnet test --filter "Category=Integration"  # Integration tests (uses Testcontainers)
   ```

## Coding & Architecture Rules

CI enforces strict quality and boundary checks (`TreatWarningsAsErrors` is enabled):

- **Module boundaries**: Modules may only reference `BuildingBlocks.*` and other modules' `.Contracts` projects—never another module's implementation.
- **No direct cross-module DB access**: Each module owns its own `DbContext` and PostgreSQL schema.
- **Messaging**: Cross-module state changes happen via integration events published through the Outbox.
- **No commercial-licensed dependencies** without prior discussion (e.g., stay on MassTransit 8.x and Shouldly; avoid MassTransit 9.x or FluentAssertions 8.x).
- **Zero compiler/analyzer warnings**: Do not suppress warnings with `#pragma`; use `[SuppressMessage]` with a justification only when necessary.

## Pull Request Process

1. Create a feature branch from `main` (e.g., `feat/rental-timeout` or `fix/mqtt-reconnect`).
2. Keep each PR focused on a single concern or milestone step.
3. Ensure `dotnet build --configuration Release` passes with zero warnings and all relevant unit, architecture, and integration tests pass.
4. If you add a new NuGet package, document the reason and verify its license in the PR description.
5. Fill out the [Pull Request Template](.github/PULL_REQUEST_TEMPLATE.md) and link any related issues.

## Reporting Issues

- **Bugs & feature requests**: Use the [GitHub Issue Templates](.github/ISSUE_TEMPLATE).
- **Security vulnerabilities**: Please follow our [Security Policy](SECURITY.md) instead of opening a public issue.
