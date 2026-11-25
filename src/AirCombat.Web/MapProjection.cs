namespace AirCombat.Web;

/// <summary>
/// Projects local world coordinates (meters) into the square SVG viewBox. The map is fit
/// uniformly (no distortion) and centered; +Y (north) maps to the top of the view. Pure
/// math with no rendering, so the projection is unit-testable.
/// </summary>
public sealed class MapProjection
{
    /// <summary>The viewBox edge length (SVG user units).</summary>
    public double View { get; }

    /// <summary>World meters per SVG unit (uniform scale that fits the map).</summary>
    public double Scale { get; }

    private readonly double _offX, _offY;

    public MapProjection(double mapWidth, double mapDepth, double view = 1000)
    {
        View = view;
        Scale = Math.Min(view / mapWidth, view / mapDepth);
        _offX = (view - mapWidth * Scale) / 2;
        _offY = (view - mapDepth * Scale) / 2;
    }

    /// <summary>Project a world X (east, meters) to an SVG x coordinate.</summary>
    public double X(double worldX) => _offX + worldX * Scale;

    /// <summary>Project a world Y (north, meters) to an SVG y coordinate (north = up).</summary>
    public double Y(double worldY) => View - _offY - worldY * Scale;
}
