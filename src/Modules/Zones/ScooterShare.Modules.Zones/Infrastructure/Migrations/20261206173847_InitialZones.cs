using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ScooterShare.Modules.Zones.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class InitialZones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "zones");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "global_rules",
                schema: "zones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    vehicle_type_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    ride_start_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    ride_end_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    ride_through_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    maximum_speed_kph = table.Column<int>(type: "integer", nullable: true),
                    station_parking = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_global_rules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "zones",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumer = table.Column<string>(type: "text", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.message_id, x.consumer });
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "zones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    trace_parent = table.Column<string>(type: "text", nullable: true),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zone_imports",
                schema: "zones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zone_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zone_imports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zones",
                schema: "zones",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    name_language = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    priority = table.Column<int>(type: "integer", nullable: false),
                    valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    geom = table.Column<MultiPolygon>(type: "geometry(MultiPolygon, 4326)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zones", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zone_rules",
                schema: "zones",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    position = table.Column<int>(type: "integer", nullable: false),
                    vehicle_type_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    ride_start_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    ride_end_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    ride_through_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    maximum_speed_kph = table.Column<int>(type: "integer", nullable: true),
                    station_parking = table.Column<bool>(type: "boolean", nullable: false),
                    zone_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zone_rules", x => x.id);
                    table.ForeignKey(
                        name: "fk_zone_rules_zones_zone_id",
                        column: x => x.zone_id,
                        principalSchema: "zones",
                        principalTable: "zones",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_global_rules_position",
                schema: "zones",
                table: "global_rules",
                column: "position",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_unprocessed",
                schema: "zones",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_zone_imports_imported_at",
                schema: "zones",
                table: "zone_imports",
                column: "imported_at");

            migrationBuilder.CreateIndex(
                name: "ix_zone_rules_zone_id_position",
                schema: "zones",
                table: "zone_rules",
                columns: new[] { "zone_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_zones_geom",
                schema: "zones",
                table: "zones",
                column: "geom")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_zones_priority",
                schema: "zones",
                table: "zones",
                column: "priority");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "global_rules",
                schema: "zones");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "zones");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "zones");

            migrationBuilder.DropTable(
                name: "zone_imports",
                schema: "zones");

            migrationBuilder.DropTable(
                name: "zone_rules",
                schema: "zones");

            migrationBuilder.DropTable(
                name: "zones",
                schema: "zones");
        }
    }
}
