using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// The HUD v1's pure geometry (<c>frontend-shared-core.md</c> section HUD v1 spec - the canonical
/// list both frontends render): heading / speed / altitude tape ticks, the artificial-horizon
/// and gunsight angles, the radar-scope projection, and the auto-range ladder. Every function
/// is pure and platform-agnostic (no MonoGame / UIKit types - the two-consumer rule); the
/// renderer maps the results to pixels.
///
/// <para>Angle conventions match the sim's: heading 0 = north (+Y), increasing clockwise;
/// <see cref="RadPerDeg"/> / <see cref="DegPerRad"/> convert. Screen conventions are
/// documented per function: x = right, y = down.</para>
/// </summary>
public static class HudMath
{
    /// <summary>Degrees per radian.</summary>
    public const double DegPerRad = 180.0 / Math.PI;

    /// <summary>Radians per degree.</summary>
    public const double RadPerDeg = Math.PI / 180.0;

    /// <summary>
    /// The radar's auto-range ladder (km): the scope range steps through these as the
    /// picture grows, so both frontends' scopes range identically.
    /// </summary>
    public static readonly double[] ScopeRangeLadderKm = { 10, 20, 50, 100, 200, 400 };

    /// <summary>A heading in radians -> the display heading in degrees, [0, 360).</summary>
    public static double HeadingDeg(double headingRad)
    {
        var deg = Math.IEEERemainder(headingRad, 2.0 * Math.PI) * DegPerRad;
        if (deg < 0.0)
        {
            deg += 360.0;
        }

        return deg;
    }

    /// <summary>
    /// The world bearing (degrees, 0 = north, clockwise, [0, 360)) from <paramref name="from"/>
    /// to <paramref name="to"/> - the horizontal component only (the scope is a top-down picture).
    /// </summary>
    public static double BearingDeg(Vec3 from, Vec3 to)
    {
        var d = to - from;
        return HeadingDeg(Vec3.HeadingOf(d));
    }

    /// <summary>
    /// The signed shortest difference (degrees) from <paramref name="from"/> to
    /// <paramref name="to"/> on a compass, in (-180, +180] - the heading tape's placement math
    /// (a tick at 350° sits 20° left of a 10° tape center, not 340° right of it).
    /// </summary>
    public static double CompassDeltaDeg(double from, double to)
    {
        var delta = Math.IEEERemainder(to - from, 360.0);
        if (delta <= -180.0)
        {
            delta += 360.0;
        }

        return delta;
    }

    /// <summary>
    /// A contact's bearing relative to the player's nose: 0 = dead ahead, + = right,
    /// wrapped to (-180, +180].
    /// </summary>
    public static double RelativeBearingDeg(double playerHeadingRad, double contactBearingDeg) =>
        CompassDeltaDeg(playerHeadingRad * DegPerRad, contactBearingDeg);

    /// <summary>
    /// Projects a contact onto the radar scope - heading-up: the player's nose is up and the
    /// picture rotates with the aircraft. Screen convention: x = right, y = down. Returns the
    /// position in normalized scope units (the scope's radius = 1.0): dead ahead sits at the
    /// top (0, -r), dead astern at the bottom (0, +r), on the nose's right at (+r, 0). A
    /// contact beyond the scope range is clamped to the rim (<see cref="HudContactProjection.Out"/>).
    /// </summary>
    public static HudContactProjection ProjectToScope(double rangeM, double relativeBearingDeg, double scopeRangeM)
    {
        var normalized = scopeRangeM > 0.0 ? rangeM / scopeRangeM : 0.0;
        var theta = relativeBearingDeg * RadPerDeg; // clockwise from up
        var dx = Math.Sin(theta);
        var dy = -Math.Cos(theta);
        var r = Math.Min(normalized, 1.0);
        return new HudContactProjection(dx * r, dy * r, normalized, normalized > 1.0);
    }

    /// <summary>
    /// The radar's auto-range (m): the smallest ladder step that covers the furthest contact;
    /// the ladder's top when nothing fits. No contacts (a 0 m picture) -> the ladder's base, so
    /// the scope is never dark.
    /// </summary>
    public static double PickScopeRangeM(double furthestContactM)
    {
        var furthestKm = Math.Max(furthestContactM, 0.0) / 1000.0;
        foreach (var stepKm in ScopeRangeLadderKm)
        {
            if (stepKm >= furthestKm)
            {
                return stepKm * 1000.0;
            }
        }

        return ScopeRangeLadderKm[^1] * 1000.0;
    }

    /// <summary>
    /// The tick values a tape shows: multiples of <paramref name="step"/> within +/-
    /// <paramref name="span"/> of <paramref name="center"/> (the tape's window), ascending.
    /// The renderer places them by value; the math decides which ticks exist, so both
    /// frontends' tapes tick identically. A non-positive step or span - or a window finer
    /// than 512 ticks (a misuse guard) - yields no ticks.
    /// </summary>
    public static IReadOnlyList<double> TapeTicks(double center, double span, double step)
    {
        if (step <= 0.0 || span <= 0.0 || double.IsNaN(step) || double.IsNaN(span))
        {
            return Array.Empty<double>();
        }

        var first = Math.Ceiling((center - span) / step);
        var last = Math.Floor((center + span) / step);
        var count = (int)(last - first) + 1;
        if (count <= 0 || count > 512)
        {
            return Array.Empty<double>();
        }

        var ticks = new double[count];
        for (var i = 0; i < count; i++)
        {
            ticks[i] = (first + i) * step;
        }

        return ticks;
    }

    /// <summary>
    /// The pitch angle (degrees) from the flight state: the climb rate against the horizontal
    /// speed. Zero horizontal speed (a hover / a stalled edge case) reads as 0 - the sim's
    /// flight model never truly hovers, but the HUD must not divide by zero or spike.
    /// </summary>
    public static double PitchDeg(double climbRateMs, double horizontalSpeedMs)
    {
        var speed = Math.Max(horizontalSpeedMs, 0.0);
        if (speed == 0.0 && climbRateMs == 0.0)
        {
            return 0.0;
        }

        return Math.Atan2(climbRateMs, speed) * DegPerRad;
    }

    /// <summary>
    /// The elevation angle (degrees) from <paramref name="from"/> to <paramref name="to"/>:
    /// + = above, - = below (the gunsight pip's vertical axis). Zero horizontal distance reads
    /// as straight up / straight down.
    /// </summary>
    public static double ElevationDeg(Vec3 from, Vec3 to)
    {
        var d = to - from;
        var horizontal = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        if (horizontal == 0.0)
        {
            return d.Z >= 0.0 ? 90.0 : -90.0;
        }

        return Math.Atan2(d.Z, horizontal) * DegPerRad;
    }
}
