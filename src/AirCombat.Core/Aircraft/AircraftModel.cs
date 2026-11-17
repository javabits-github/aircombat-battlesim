namespace AirCombat.Core.Air;

/// <summary>
/// Static performance definition of an aircraft type. Values are fictional but in
/// the ballpark of modern 4th/5th gen fighters so the physics behaves plausibly.
/// </summary>
public sealed class AircraftModel
{
    public required string Name { get; init; }

    /// <summary>Empty-ish mass in kg (airframe + crew + average fuel).</summary>
    public required double Mass { get; init; }

    /// <summary>Wing reference area in m².</summary>
    public required double WingArea { get; init; }

    /// <summary>Parasitic drag coefficient (Cd0).</summary>
    public required double Cd0 { get; init; }

    /// <summary>Induced drag factor (k). Drag = q·S·(Cd0 + k·n²).</summary>
    public required double KInduced { get; init; }

    /// <summary>
    /// Lift-curve slope (per radian) in the linear region, used to derive the angle of
    /// attack from the required lift coefficient: AoA ≈ CL / CLα. A real wing is ~2π
    /// (thin-airfoil) to ~5–6 per radian; 0.1 would be 10× too small.
    /// </summary>
    public double ClAlpha { get; init; } = 6.0;

    /// <summary>
    /// Stall angle of attack (rad). The lift curve is linear up to this point and
    /// saturates beyond it, so the derived AoA is capped here.
    /// </summary>
    public double StallAoA { get; init; } = 0.35; // ~20°

    /// <summary>Max thrust in N (afterburner, sea level).</summary>
    public required double MaxThrust { get; init; }

    /// <summary>Military (dry) thrust in N, sea level.</summary>
    public required double MilitaryThrust { get; init; }

    /// <summary>Sustained max load factor (g).</summary>
    public required double MaxG { get; init; }

    /// <summary>Max airspeed in m/s (drag-divergence cap).</summary>
    public required double MaxSpeed { get; init; }

    /// <summary>Stall speed in m/s.</summary>
    public required double StallSpeed { get; init; }

    /// <summary>Fuel capacity in kg.</summary>
    public required double FuelCapacity { get; init; }

    /// <summary>Fuel burn in kg/s at full throttle, sea level (scales with throttle and altitude).</summary>
    public required double FuelBurn { get; init; }

    /// <summary>Below this fuel (kg) the pilot declares emergency and heads home.</summary>
    public required double FuelReserve { get; init; }

    /// <summary>Max service ceiling in m.</summary>
    public required double MaxAltitude { get; init; }

    /// <summary>Radar detection range in m (for a conventional, non-stealth target).</summary>
    public required double RadarRange { get; init; }

    /// <summary>Visual detection range in m.</summary>
    public required double VisualRange { get; init; }

    /// <summary>
    /// Relative radar cross-section. 1.0 = conventional. Radar detection range scales
    /// with RCS to the 1/4 power, so a stealth airframe (RCS 0.05) is detected at
    /// roughly half the range of a conventional one.
    /// </summary>
    public double Rcs { get; init; } = 1.0;

    /// <summary>Effective range of the ECM jammer in m. 0 = no jammer fitted.</summary>
    public double JammerRange { get; init; } = 0;

    /// <summary>
    /// Whether this airframe has a tactical data link (shares its sensor picture with
    /// the whole faction). Modern networked fighters do; older types do not.
    /// </summary>
    public bool HasDataLink { get; init; } = false;
}

/// <summary>
/// Built-in aircraft types. The prototype ships a single type (Fencer); adding a new
/// type is just adding another data instance here — no code changes required.
/// </summary>
public static class AircraftModels
{
    /// <summary>Agile air-superiority fighter: guns + IR missiles, high G, good turn.</summary>
    public static AircraftModel Fencer { get; } = new()
    {
        Name = "Fencer",
        Mass = 9500,
        WingArea = 42,
        Cd0 = 0.020,
        KInduced = 0.10,
        MaxThrust = 115_000,
        MilitaryThrust = 70_000,
        MaxG = 8.0,
        MaxSpeed = 590,
        StallSpeed = 130,
        FuelCapacity = 3200,
        FuelBurn = 0.85,
        FuelReserve = 400,
        MaxAltitude = 16_000,
        RadarRange = 45_000,
        VisualRange = 6_000,
        Rcs = 0.05,        // stealth airframe: detected at ~half the conventional range
        JammerRange = 35_000,
        HasDataLink = true,
    };
}
