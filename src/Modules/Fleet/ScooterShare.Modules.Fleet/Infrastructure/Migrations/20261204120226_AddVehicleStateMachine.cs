using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScooterShare.Modules.Fleet.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddVehicleStateMachine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_contactable",
                schema: "fleet",
                table: "vehicles",
                type: "boolean",
                nullable: false,
                // Existing vehicles have not lost their connection, so they start out contactable.
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "last_event_type",
                schema: "fleet",
                table: "vehicles",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_seen_at",
                schema: "fleet",
                table: "vehicles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "state_before_comms_lost",
                schema: "fleet",
                table: "vehicles",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "vehicle_state_history",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_state = table.Column<string>(type: "text", nullable: false),
                    to_state = table.Column<string>(type: "text", nullable: false),
                    event_type = table.Column<string>(type: "text", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vehicle_state_history", x => x.id);
                    table.ForeignKey(
                        name: "fk_vehicle_state_history_vehicles_vehicle_id",
                        column: x => x.vehicle_id,
                        principalSchema: "fleet",
                        principalTable: "vehicles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_vehicle_state_history_vehicle_id_occurred_at",
                schema: "fleet",
                table: "vehicle_state_history",
                columns: new[] { "vehicle_id", "occurred_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vehicle_state_history",
                schema: "fleet");

            migrationBuilder.DropColumn(
                name: "is_contactable",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_event_type",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_seen_at",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "state_before_comms_lost",
                schema: "fleet",
                table: "vehicles");
        }
    }
}
