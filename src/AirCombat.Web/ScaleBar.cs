using System.Globalization;

namespace AirCombat.Web;

/// <summary>
/// Computes the map's scale bar: a "nice" round real-world distance and its on-screen length.
/// Pure (no rendering, no sim access) so the distance-rounding rule is unit-testable.
/// </summary>
public static class ScaleBar
{
    // A horizontal bar lies along the SE-NW ground diagonal. Under the isometric projection
    // that diagonal is foreshortened by sqrt(3/2)x more than an axis (a ground segment of
    // length L in the (1,-1) direction projects to a horizontal bar of length L*sqrt(3/2)),
    // so a horizontal bar of length s represents s / sqrt(3/2) meters of ground distance.
    private static readonly double HorizontalFactor = Math.Sqrt(1.5);

    // T3.4(f): the label is rendered in the user's browser - invariant culture.
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Choose a "nice" round distance (1/2/5 x 10^k meters) whose on-screen length is close to
    /// <paramref name="targetViewLength"/> at the given <paramref name="viewUnitsPerMeter"/>
    /// (the projection's axis scale at the current zoom), and return it with its on-screen
    /// length. The bar is always a comfortable size; its label changes as you zoom.
    /// </summary>
    public static (double Meters, double ViewLength) Choose(double viewUnitsPerMeter, double targetViewLength)
    {
        var viewPerMeter = viewUnitsPerMeter * HorizontalFactor;
        var rawMeters = targetViewLength / viewPerMeter;
        var niceMeters = NiceDistance(rawMeters);
        return (niceMeters, niceMeters * viewPerMeter);
    }

    /// <summary>
    /// Round a distance (meters) to the nearest "nice" value: 1, 2, or 5 times a power of ten.
    /// </summary>
    public static double NiceDistance(double meters)
    {
        if (meters <= 0) return 1_000;
        var exp = Math.Floor(Math.Log10(meters));
        var base_ = Math.Pow(10, exp);
        var frac = meters / base_;
        var nice = frac < 1.5 ? 1 : frac < 3.5 ? 2 : frac < 7.5 ? 5 : 10;
        return nice * base_;
    }

    /// <summary>Format a distance (meters) for the label: "5 km" or "500 m".</summary>
    public static string FormatDistance(double meters) =>
        meters >= 1_000 ? $"{(meters / 1_000).ToString("0.#", Inv)} km" : $"{meters.ToString("0", Inv)} m";
}
