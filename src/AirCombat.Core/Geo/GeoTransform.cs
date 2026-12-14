using AirCombat.Core.Vectors;

namespace AirCombat.Core.Geo;

/// <summary>
/// Converts between the simulation's flat local frame (meters; +X = east, +Y = north,
/// +Z = up) and WGS84 geographic coordinates (degrees latitude/longitude + altitude).
///
/// It is an equirectangular projection anchored at a per-map origin: good to well under
/// a kilometre of error across a 40 km battle area, which is all a flat-map sim needs.
/// Every map carries one, so entities can report honest geographic coordinates and the
/// TacView exporter can place them on a real globe.
/// </summary>
public sealed class GeoTransform
{
    /// <summary>Mean Earth radius (m) for the equirectangular projection.</summary>
    public const double EarthRadius = 6_371_000;

    /// <summary>Origin latitude in degrees (the map's local (0,0) point).</summary>
    public double OriginLat { get; }

    /// <summary>Origin longitude in degrees.</summary>
    public double OriginLon { get; }

    /// <summary>Origin altitude in meters (the map's local Z=0 plane).</summary>
    public double OriginAlt { get; }

    private readonly double _originLatRad;
    private readonly double _cosOriginLat;

    /// <summary>
    /// Create a transform anchored at the given WGS84 origin (degrees lat/lon + meters
    /// altitude). The origin must be within +/-90° latitude (the poles are singular for the
    /// equirectangular projection).
    /// </summary>
    public GeoTransform(double originLat, double originLon, double originAlt = 0.0)
    {
        // X8: at latitude +/-90° the equirectangular projection divides by cos(lat) = 0 and
        // produces +/-Infinity/NaN. Validate in the ctor so a bad map origin fails fast at
        // load time instead of silently corrupting every ToGeo/ToLocal result.
        if (Math.Abs(originLat) >= 90.0)
            throw new ArgumentException($"originLat must be within ±90°, got {originLat}", nameof(originLat));

        OriginLat = originLat;
        OriginLon = originLon;
        OriginAlt = originAlt;
        _originLatRad = originLat * Math.PI / 180.0;
        _cosOriginLat = Math.Cos(_originLatRad);
    }

    /// <summary>Local meters -> WGS84 (degrees lat/lon + meters altitude).</summary>
    public (double Lat, double Lon, double Alt) ToGeo(Vec3 local)
    {
        var dLat = local.Y / EarthRadius;                       // radians, north
        var dLon = local.X / (EarthRadius * _cosOriginLat);    // radians, east
        return (
            OriginLat + dLat * 180.0 / Math.PI,
            OriginLon + dLon * 180.0 / Math.PI,
            local.Z + OriginAlt);
    }

    /// <summary>WGS84 (degrees lat/lon + meters altitude) -> local meters.</summary>
    public Vec3 ToLocal(double lat, double lon, double alt)
    {
        var dLat = (lat - OriginLat) * Math.PI / 180.0;
        var dLon = (lon - OriginLon) * Math.PI / 180.0;
        return new Vec3(
            dLon * EarthRadius * _cosOriginLat,
            dLat * EarthRadius,
            alt - OriginAlt);
    }
}
