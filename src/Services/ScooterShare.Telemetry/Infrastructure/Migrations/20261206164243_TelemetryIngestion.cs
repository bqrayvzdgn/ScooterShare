using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScooterShare.Telemetry.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class TelemetryIngestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "last_epoch",
                schema: "telemetry",
                table: "devices",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_reported_at",
                schema: "telemetry",
                table: "devices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "last_reported_lat",
                schema: "telemetry",
                table: "devices",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "last_reported_locked",
                schema: "telemetry",
                table: "devices",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "last_reported_lon",
                schema: "telemetry",
                table: "devices",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "last_seq",
                schema: "telemetry",
                table: "devices",
                type: "bigint",
                nullable: true);


            // xmin is a PostgreSQL system column (every row has it); the model maps it for optimistic concurrency, so
            // there is nothing to add here.

            // telemetry_points: the history of every report, partitioned by day (ARCHITECTURE.md §10). EF Core cannot
            // describe partitioned tables, so this part is hand-written SQL. A partitioned table's primary key must
            // contain the partition key, hence device_ts in the key.
            migrationBuilder.Sql("""
                CREATE TABLE telemetry.telemetry_points (
                    vehicle_id   uuid             NOT NULL,
                    epoch        bigint           NOT NULL,
                    seq          bigint           NOT NULL,
                    device_ts    timestamptz      NOT NULL,
                    received_at  timestamptz      NOT NULL,
                    location     geometry(Point, 4326) NOT NULL,
                    accuracy_m   double precision NOT NULL,
                    speed_kph    double precision NOT NULL,
                    heading      smallint         NULL,
                    battery_pct  smallint         NOT NULL,
                    locked       boolean          NOT NULL,
                    flags        smallint         NOT NULL DEFAULT 0,
                    CONSTRAINT pk_telemetry_points PRIMARY KEY (vehicle_id, epoch, seq, device_ts)
                ) PARTITION BY RANGE (device_ts);

                -- Rows for a day without its own partition land here instead of failing the insert.
                CREATE TABLE telemetry.telemetry_points_default PARTITION OF telemetry.telemetry_points DEFAULT;
                """);

            // Creates the partition for one UTC day if it is missing. DDL cannot take bind parameters, so the
            // statement is assembled here with format(): %I quotes an identifier, %L a literal, which keeps it safe.
            migrationBuilder.Sql("""
                CREATE FUNCTION telemetry.ensure_daily_partition(day date) RETURNS void
                LANGUAGE plpgsql AS $$
                DECLARE
                    partition_name text := 'telemetry_points_' || to_char(day, 'YYYYMMDD');
                BEGIN
                    EXECUTE format(
                        'CREATE TABLE IF NOT EXISTS telemetry.%I PARTITION OF telemetry.telemetry_points FOR VALUES FROM (%L) TO (%L)',
                        partition_name,
                        day::timestamp AT TIME ZONE 'UTC',
                        (day + 1)::timestamp AT TIME ZONE 'UTC');
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION telemetry.ensure_daily_partition(date);");
            migrationBuilder.Sql("DROP TABLE telemetry.telemetry_points;");

            migrationBuilder.DropColumn(
                name: "last_epoch",
                schema: "telemetry",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "last_reported_at",
                schema: "telemetry",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "last_reported_lat",
                schema: "telemetry",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "last_reported_locked",
                schema: "telemetry",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "last_reported_lon",
                schema: "telemetry",
                table: "devices");

            migrationBuilder.DropColumn(
                name: "last_seq",
                schema: "telemetry",
                table: "devices");

        }
    }
}
