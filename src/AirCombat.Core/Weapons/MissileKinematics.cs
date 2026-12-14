using System.Collections.Concurrent;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The missile model's stable entry point (J2): the energy model (T2.1), the launch
/// envelope (T2.1b/T4.1b), and the gate's two-body intercept check. The implementation is
/// split across three collaborators, each individually testable and free of hidden state;
/// this class keeps the original public surface as forwarders, so callers and the golden
/// are unchanged by the move.
///
/// <list type="bullet">
/// <item><see cref="MissileAero"/> - the pure energy/drag model: mass flow, thrust,
/// atmosphere, drag, the aero-g limit, the speed integration, and the exhaustion test. A
/// <see cref="MissileType"/> without the energy fields falls back to the legacy
/// constant-speed model.</item>
/// <item><see cref="MissileEnvelope"/> - the launch gate: the integrated max range, the
/// memoized no-escape range, and the geometry-class keying that keeps it a pure function
/// of its inputs.</item>
/// <item><see cref="MissileIntercept"/> - the gate's two-body intercept check: the
/// representative defender (the live <see cref="DefenderProfile"/> card) against the
/// coarse lead-point predictor and the swept proximity fuze.</item>
/// </list>
/// </summary>
public static class MissileKinematics
{
    // The pure energy/drag model now lives in MissileAero (J2). These forwarders keep the
    // public surface of MissileKinematics unchanged.

    /// <summary>The speed floor (m/s) - see <see cref="MissileAero.SpeedFloor"/>.</summary>
    public const double SpeedFloor = MissileAero.SpeedFloor;

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static bool HasEnergyModel(MissileType t) => MissileAero.HasEnergyModel(t);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static double MassAt(MissileType t, double age) => MissileAero.MassAt(t, age);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static bool PropellantExhausted(MissileType t, double age) => MissileAero.PropellantExhausted(t, age);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static double ThrustAt(MissileType t, double age) => MissileAero.ThrustAt(t, age);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static double SpeedOfSound(double altitude) => MissileAero.SpeedOfSound(altitude);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    internal static double WaveDragFraction(double mach) => MissileAero.WaveDragFraction(mach);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static double Drag(MissileType t, double speed, double altitude, double age, Weather weather, double loadFactor)
        => MissileAero.Drag(t, speed, altitude, age, weather, loadFactor);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static double AeroG(MissileType t, double speed, double altitude, double age, Weather weather)
        => MissileAero.AeroG(t, speed, altitude, age, weather);

    /// <summary>Forwarder to <see cref="MissileAero"/> (F2: the energy-aware turn budget).</summary>
    public static double SustainedLoadFactor(MissileType t, double speed, double altitude, double age, Weather weather)
        => MissileAero.SustainedLoadFactor(t, speed, altitude, age, weather);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static void StepSpeed(Missile m, double dt, Weather weather) => MissileAero.StepSpeed(m, dt, weather);

    /// <summary>Forwarder to <see cref="MissileAero"/> (J2).</summary>
    public static bool IsExhausted(Missile m) => MissileAero.IsExhausted(m);

    // --- The launch gate and the intercept model (J2) --------------------------------

    /// <summary>Forwarder to <see cref="MissileEnvelope"/> (J2).</summary>
    public const double EvadeReactionTime = MissileEnvelope.EvadeReactionTime;

    /// <summary>Forwarder to <see cref="MissileIntercept"/> (J2).</summary>
    public const double DefenderMaxG = MissileIntercept.DefenderMaxG;

    /// <summary>Forwarder to <see cref="MissileEnvelope"/> (J2).</summary>
    public static double MaxRange(MissileType t, double launchAltitude, double launchSpeed, double targetAltitude, Weather weather)
        => MissileEnvelope.MaxRange(t, launchAltitude, launchSpeed, targetAltitude, weather);

    /// <summary>Forwarder to <see cref="MissileEnvelope"/> (J2).</summary>
    public static double NoEscapeRange(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather)
        => MissileEnvelope.NoEscapeRange(t, launchPos, launchVel, targetPos, targetVel, reactionTime, weather);

    /// <summary>Forwarder to <see cref="MissileIntercept"/> (J2).</summary>
    public static double DefenderTurnRate(double speed) => MissileIntercept.DefenderTurnRate(speed);

    /// <summary>Forwarder to <see cref="MissileIntercept"/> (J2).</summary>
    internal static bool Intercept(MissileType t, Vec3 launchPos, Vec3 launchVel, Vec3 targetPos, Vec3 targetVel, double reactionTime, Weather weather, List<MissileIntercept.DefenderSample>? defenderTrace = null)
        => MissileIntercept.Intercept(t, launchPos, launchVel, targetPos, targetVel, reactionTime, weather, defenderTrace);
}
