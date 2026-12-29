using AirCombat.Core.Squadrons;

namespace AirCombat.Core.AI;

/// <summary>
/// The defender's evasion policy card (B1): the defensive-evasion parameters that both
/// consumers fly - the live closed-loop BFM (<see cref="BfmController"/>, full flight
/// model) and the no-escape gate's two-body defender model
/// (<c>MissileKinematics.Intercept</c>, the launch-filter approximation). Before B1 the
/// two sides carried their own copies of these numbers and the sync was enforced by
/// comments only (T4.3(d) had to update both sides by hand); the gate-vs-live cross-check
/// (<c>DefenderPolicyCrossCheckTests</c>) baselines what each side actually does, and the
/// pinned summary is the regression net for this card.
///
/// <para><b>What is policy and what is fidelity.</b> Everything here is <i>policy</i>:
/// what the defender does - the phase schedule (the notch/break safety caps), the climb
/// rules, the altitude floor, the F-pole turn-capability rule. Each side's <i>integration
/// fidelity</i> stays separate and deliberate: the live pilot resolves this card through
/// the full flight model with its own airframe, sensors, and a skill-scaled reaction
/// (1-3 s); the gate instantiates it in a two-body approximation with a representative
/// airframe (<c>MissileKinematics.DefenderMaxG</c> / <c>DefenderAccel</c> /
/// <c>DefenderMaxSpeed</c>) and a fixed 0.5 s reflex. The gate's stand-ins are
/// conservative where they matter - 0.5 s reacts <i>faster</i> than any live pilot, so
/// the gate's defender escapes sooner and the no-escape range shrinks, the safe direction
/// for a launch filter - and that split is documented, not a drift to close.</para>
///
/// <para><b>Known residual gaps (measured, deliberately not closed here).</b> The live
/// <c>Aircraft.InstantaneousTurnRate</c> caps its hard bank at the wing's lift capacity
/// (the AoA limit, T4.2c) and at the airframe's damage-scaled <c>HardMaxG</c>; the gate's
/// <c>MissileKinematics.DefenderTurnRate</c> - the same skeleton via
/// <see cref="HardBankTurnRate"/> with no lift cap and the gate's pristine representative
/// airframe - does not, so the gate's defender turn is slightly optimistic at low dynamic
/// pressure. Closing that gap would change the gate's verdicts (a deliberate model change:
/// re-pin the cross-check, re-run the validation matrix), so it waits for a decision. And
/// <see cref="FlightModel"/>'s own hard-G bank inside <c>Step</c> is the <i>realization</i>
/// side of the same skeleton (the physics both sides sit on), not a policy consumer - it
/// stays in the flight model, and it reads the airframe's own <c>HardMaxG</c> (which is
/// exactly <see cref="HardLoadFactor"/> for an intact airframe and erodes with damage).</para>
/// </summary>
public static class DefenderProfile
{
    // --- Phase timing (s) ----------------------------------------------------------------

    /// <summary>
    /// The gate's defensive break phase (s): <see cref="Maneuvers.Duration"/> of
    /// <see cref="ManeuverKind.Break"/> (3 s), the historical profile time. The gate's
    /// defender holds this phase before turning cold away from the missile; the live BFM
    /// ends its break on its exit condition with a longer commitment backstop
    /// (<see cref="BfmController.CommitBackstop"/>), a deliberate gate-vs-live fidelity
    /// split (the gate is a conservative launch filter, T4.3(a) boundary).
    /// </summary>
    public static double BreakDuration => Maneuvers.Duration(ManeuverKind.Break);

    /// <summary>
    /// The gate's defensive notch phase (s): <see cref="Maneuvers.Duration"/> of
    /// <see cref="ManeuverKind.Notch"/> (6 s - the notch is a <i>hold</i>, not a discrete
    /// action, so its phase runs longer than the break's). The gate's defender holds the
    /// beam against a radar-guided missile for exactly this long (T4.3(d)) before the same
    /// cold-away escape phase; the live BFM's commitment backstop is separate.
    /// </summary>
    public static double NotchDuration => Maneuvers.Duration(ManeuverKind.Notch);

    // --- Climb rules (m/s, m) ---------------------------------------------------------------

    /// <summary>
    /// The break's climb command magnitude (m/s): a shallow dive above the break-altitude
    /// threshold, a climb below it. The live <see cref="BfmController"/> Break law and the
    /// gate's break phase read this one number. The break spends energy to buy separation;
    /// a low break climbs out instead of diving into the deck.
    /// </summary>
    public const double BreakClimb = 80.0;

    /// <summary>
    /// The altitude (m) at which the break switches from a dive to a climb (3 km): the
    /// live Break law's threshold and the gate's break-phase switch, one number.
    /// </summary>
    public const double BreakClimbAltitude = 3_000.0;

    /// <summary>
    /// The pilot's full climb/dive command authority (m/s): the F-pole extension's dive
    /// (the live <see cref="BfmController"/> YoYo law, <c>+/-MaxClimb</c>) and the clamp on
    /// every maneuver's climb command. When the defender cannot out-turn the missile a
    /// turning maneuver is futile; it trades altitude for the speed to out-run it.
    /// </summary>
    public const double MaxClimb = 150.0;

    // --- Altitude floor (m) -------------------------------------------------------------------

    /// <summary>
    /// The combat-altitude floor (m): <see cref="Squadron.DefaultCombatAltitude"/> (5 km).
    /// The live <c>ApplyCombatAltitudeHold</c> forces a climbing command on any evading jet
    /// below its squadron's combat altitude, so a low defender cannot sustain a dive; the
    /// gate mirrors it with a flat floor - below it the defender's vertical command is
    /// suppressed to level flight. A scenario's per-squadron override moves the live floor;
    /// the gate keeps the default (it does not know the target's squadron).
    /// </summary>
    public const double CombatAltitudeFloor = Squadron.DefaultCombatAltitude;

    // --- The F-pole turn-capability rule --------------------------------------------------------

    /// <summary>The transient-bank factor over the sustained G limit (1.8x).</summary>
    public const double HardGFactor = 1.8;

    /// <summary>The structural G ceiling (13 g) - the hard bank never exceeds it.</summary>
    public const double StructuralGCap = 13.0;

    /// <summary>
    /// The hard bank (rad) for a load factor <paramref name="loadFactor"/>: the shared
    /// <c>acos(1/n)</c> skeleton, floored at 1.01 g (a 1 g load is level flight - the
    /// formula's singularity guard). Used by the gate's defender turn rate, the airframe's
    /// instantaneous turn estimate/radius, and - in realization - the flight model's bank
    /// resolution.
    /// </summary>
    public static double HardBank(double loadFactor) => Math.Acos(1.0 / Math.Max(1.01, loadFactor));

    /// <summary>
    /// The instantaneous (hard-G) load factor for an airframe at a G limit and a lift
    /// capacity: <c>min(min(maxG x <see cref="HardGFactor"/>, <see cref="StructuralGCap"/>),
    /// liftCap)</c> - the transient bank beyond the sustained limit, capped at the
    /// structural ceiling and at what the wing can actually lift (the AoA limit, T4.2c;
    /// pass <see cref="double.MaxValue"/> for no cap - the gate's representative case).
    /// </summary>
    public static double HardLoadFactor(double maxG, double liftCap) =>
        Math.Min(Math.Min(maxG * HardGFactor, StructuralGCap), liftCap);

    /// <summary>
    /// The instantaneous (hard-G-limited) turn rate (rad/s) at a speed and G limit: the
    /// shared skeleton behind the F-pole comparison. The gate's
    /// <c>MissileKinematics.DefenderTurnRate</c> calls it with its representative max G and
    /// no lift cap; the live <c>Aircraft.InstantaneousTurnRate</c> reads the same
    /// <see cref="HardBank"/> skeleton directly over its damage-scaled <c>HardMaxG</c>
    /// (capped at the wing's lift capacity) so the pilot and flight model agree under
    /// damage too. The F-pole rule: the defender can out-turn the missile when its rate
    /// exceeds the missile's - then it turns (notch/break); when it cannot, it escapes
    /// with energy instead (the extension dive).
    /// </summary>
    public static double HardBankTurnRate(double speed, double maxG, double liftCap = double.MaxValue)
    {
        var v = Math.Max(1.0, speed);
        return FlightModel.G * Math.Tan(HardBank(HardLoadFactor(maxG, liftCap))) / v;
    }
}
