using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace ScooterShare.Modules.Fleet.Infrastructure.Migrations
{
    /// <inheritdoc />
    internal partial class AddVehicleLocation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.AddColumn<int>(
                name: "battery_pct",
                schema: "fleet",
                table: "vehicles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Point>(
                name: "last_location",
                schema: "fleet",
                table: "vehicles",
                type: "geometry(Point,4326)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_vehicles_battery_pct",
                schema: "fleet",
                table: "vehicles",
                sql: "battery_pct BETWEEN 0 AND 100");

            // The PostGIS fallback of GET /vehicles/nearby asks "which available vehicles are within N metres?".
            // A GiST index is PostgreSQL's index for spatial data. It is built on the geography cast because
            // ST_DWithin on geography measures in metres on the earth's surface (geometry in 4326 would measure
            // in degrees), and it is partial: only available vehicles are ever searched.
            migrationBuilder.Sql("""
                CREATE INDEX ix_vehicles_available_location
                ON fleet.vehicles USING gist ((last_location::geography))
                WHERE vehicle_state = 'available';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX fleet.ix_vehicles_available_location;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_vehicles_battery_pct",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "battery_pct",
                schema: "fleet",
                table: "vehicles");

            migrationBuilder.DropColumn(
                name: "last_location",
                schema: "fleet",
                table: "vehicles");

            // The postgis extension is deliberately left installed: it is database-wide and Zones (3.1) uses it too.
        }
    }
}
