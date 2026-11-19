namespace AirCombat.Core.Vectors;

/// <summary>Small math helpers shared across the simulation.</summary>
public static class MathUtil
{
    /// <summary>Wrap an angle to (-π, π].</summary>
    public static double WrapAngle(double a)
    {
        a %= 2 * Math.PI;
        if (a > Math.PI) a -= 2 * Math.PI;
        if (a <= -Math.PI) a += 2 * Math.PI;
        return a;
    }

    /// <summary>Clamp <paramref name="v"/> into the inclusive range [min, max].</summary>
    public static double Clamp(double v, double min, double max) =>
        v < min ? min : (v > max ? max : v);

    /// <summary>Linearly interpolate from <paramref name="a"/> to <paramref name="b"/> by <paramref name="t"/> (clamped to 0..1).</summary>
    public static double Lerp(double a, double b, double t) => a + (b - a) * Clamp(t, 0, 1);
}
