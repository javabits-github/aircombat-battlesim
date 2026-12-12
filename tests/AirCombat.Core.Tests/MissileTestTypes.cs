using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// The missile types the kinematics tests build on (J2 — extracted from
/// <c>MissileKinematicsTests</c>): a realistic AIM-9-like energy-model IR missile, the same
/// missile without the energy fields (the legacy constant-speed model), and the radar-guided
/// sibling that isolates the gate's notch phase.
/// </summary>
internal static class MissileTestTypes
{
    internal static MissileType EnergyType(double proximity = 18, double gimbalLimit = 0) => new()
    {
        Name = "TestIR",
        FoxNumber = 1,
        IsRadarGuided = false,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,
        MaxTurnG = 45,
        Pk = 0.75,
        Proximity = proximity,
        SeekerRange = 4_000,
        SeekerError = 15,
        GimbalLimit = gimbalLimit, // F1: 0 = the unlimited sentinel (the legacy behavior)
        // Energy model (T2.1):
        LaunchMass = 88,
        PropellantMass = 60,
        BoostThrust = 50_000,
        BoostTime = 2.0,
        SustainThrust = 12_000,
        SustainTime = 4.0,
        ReferenceArea = 0.02,
        Cd0 = 0.15,
        ClMax = 3.0,
        LoftAngle = 0.0,
    };

    /// <summary>The same missile without the energy fields (the legacy constant-speed model).</summary>
    internal static MissileType LegacyType(double gimbalLimit = 0) => new()
    {
        Name = "TestIR",
        FoxNumber = 1,
        IsRadarGuided = false,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,
        MaxTurnG = 45,
        Pk = 0.75,
        Proximity = 18,
        SeekerRange = 4_000,
        SeekerError = 15,
        GimbalLimit = gimbalLimit, // F1: 0 = the unlimited sentinel (the legacy behavior)
    };

    /// <summary>
    /// The same missile as <see cref="EnergyType"/> but <b>radar-guided</b> (T4.3(d)):
    /// every energy-model field verbatim, only the seeker differs — so a no-escape-range
    /// comparison between the two isolates the gate's defender notch phase (the live
    /// pilot notches a radar missile, not an IR one) from any motor/turn difference.
    /// </summary>
    internal static MissileType RadarType(double proximity = 18, double gimbalLimit = 0) => new()
    {
        Name = "TestARH",
        FoxNumber = 3,
        IsRadarGuided = true,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,
        MaxTurnG = 45,
        Pk = 0.75,
        Proximity = proximity,
        SeekerRange = 4_000,
        SeekerError = 15,
        GimbalLimit = gimbalLimit, // F1: 0 = the unlimited sentinel (the legacy behavior)
        // Energy model (T2.1): identical to EnergyType.
        LaunchMass = 88,
        PropellantMass = 60,
        BoostThrust = 50_000,
        BoostTime = 2.0,
        SustainThrust = 12_000,
        SustainTime = 4.0,
        ReferenceArea = 0.02,
        Cd0 = 0.15,
        ClMax = 3.0,
        LoftAngle = 0.0,
    };

    internal static Missile NewMissile(MissileType type, Vec3 pos, Vec3 vel) => new(1)
    {
        Type = type,
        LauncherId = 0,
        Faction = Faction.Blue,
        Pos = pos,
        Vel = vel,
    };
}
