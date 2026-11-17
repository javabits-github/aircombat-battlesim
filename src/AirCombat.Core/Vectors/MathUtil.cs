namespace AirCombat.Core.Vectors;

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

    public static double Clamp(double v, double min, double max) =>
        v < min ? min : (v > max ? max : v);

    public static double Lerp(double a, double b, double t) => a + (b - a) * Clamp(t, 0, 1);
}
