using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>Tests <see cref="GeoTransform"/>: local meters &lt;-> WGS84 conversion.</summary>
public class GeoTransformTests
{
    [Fact]
    public void Origin_Maps_To_Origin()
    {
        var geo = new GeoTransform(52.0, 4.0, 100);
        var (lat, lon, alt) = geo.ToGeo(new Vec3(0, 0, 0));
        Assert.Equal(52.0, lat, 9);
        Assert.Equal(4.0, lon, 9);
        Assert.Equal(100, alt, 9);
    }

    [Fact]
    public void North_Is_PositiveY_Increases_Latitude()
    {
        var geo = new GeoTransform(52.0, 4.0, 0);
        var (lat, lon, _) = geo.ToGeo(new Vec3(0, 1_000, 0)); // 1 km north
        Assert.True(lat > 52.0);
        Assert.Equal(4.0, lon, 9); // no east-west motion
    }

    [Fact]
    public void East_Is_PositiveX_Increases_Longitude()
    {
        var geo = new GeoTransform(52.0, 4.0, 0);
        var (lat, lon, _) = geo.ToGeo(new Vec3(1_000, 0, 0)); // 1 km east
        Assert.Equal(52.0, lat, 9); // no north-south motion
        Assert.True(lon > 4.0);
    }

    [Fact]
    public void Altitude_Adds_OriginAlt()
    {
        var geo = new GeoTransform(0, 0, 50);
        var (_, _, alt) = geo.ToGeo(new Vec3(0, 0, 1_000));
        Assert.Equal(1_050, alt, 9);
    }

    [Fact]
    public void RoundTrip_Is_Identity()
    {
        var geo = new GeoTransform(52.0, 4.0, 100);
        var local = new Vec3(12_345, -6_789, 9_000);
        var (lat, lon, alt) = geo.ToGeo(local);
        var back = geo.ToLocal(lat, lon, alt);
        Assert.Equal(local.X, back.X, 3);
        Assert.Equal(local.Y, back.Y, 3);
        Assert.Equal(local.Z, back.Z, 3);
    }

    [Fact]
    public void A_Km_North_Is_About_9E3_Degrees_Lat()
    {
        // 1 km / Earth radius (6371 km) ~ 1.57e-4 rad ~ 8.99e-3 degrees
        // (1° of latitude ~ 111 km, so 1 km ~ 1/111° ~ 9e-3°).
        var geo = new GeoTransform(52.0, 4.0, 0);
        var (lat, _, _) = geo.ToGeo(new Vec3(0, 1_000, 0));
        var dLat = lat - 52.0;
        Assert.InRange(dLat, 8.5e-3, 9.5e-3);
    }
}
