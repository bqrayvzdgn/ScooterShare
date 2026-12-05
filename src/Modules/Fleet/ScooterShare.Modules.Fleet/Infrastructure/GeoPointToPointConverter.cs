using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using ScooterShare.BuildingBlocks.Contracts;

namespace ScooterShare.Modules.Fleet.Infrastructure;

/// <summary>
/// Keeps NetTopologySuite out of the domain: the domain speaks <see cref="GeoPoint"/>, the database column is a
/// PostGIS <c>geometry(Point,4326)</c>.
/// </summary>
/// <remarks>
/// NetTopologySuite (NTS) is the .NET library for geometries (points, lines, polygons); the Npgsql plugin maps its
/// types to PostGIS columns. Watch the axis order: NTS and PostGIS use <c>X = longitude, Y = latitude</c>, the
/// opposite of how people usually say a coordinate. SRID 4326 is the identifier of WGS84, the GPS coordinate system.
/// </remarks>
internal sealed class GeoPointToPointConverter() : ValueConverter<GeoPoint, Point>(
    point => ToPoint(point),
    geometry => new GeoPoint(geometry.Y, geometry.X))
{
    public const int Wgs84Srid = 4326;

    public const string ColumnType = "geometry(Point,4326)";

    private static readonly GeometryFactory Factory = NtsGeometryServices.Instance.CreateGeometryFactory(Wgs84Srid);

    public static Point ToPoint(GeoPoint point) => Factory.CreatePoint(new Coordinate(point.Lon, point.Lat));
}
