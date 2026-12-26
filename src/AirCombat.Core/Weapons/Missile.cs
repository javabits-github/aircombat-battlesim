using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The warhead class (F3, Track F): the lethality <i>mechanism</i> of a missile's warhead,
/// which shapes how the terminal Pk falls off with the miss distance. The class is data on
/// the type (each missile file declares its own), not a per-type subclass - the same
/// data-driven rule as the guidance flags. Three classes, matching the review's taxonomy
/// ("fragmentation vs blast vs continuous-rod differ"):
/// <list type="bullet">
/// <item><b>Fragmentation</b> - a high-explosive warhead whose killing mechanism is the
/// casing fragments: a finite cloud that disperses, so the effective lethality collapses
/// beyond the nominal lethal radius faster than inverse-square (the cubic tail,
/// <see cref="Tuning.Warhead.FragmentationExponent"/>). The small IR/SARH AAM warheads.</item>
/// <item><b>ContinuousRod</b> - a shaped-charge warhead that jets into an expanding ring
/// (the AIM-120D's WDU-41/B): high lethality within the ring, carried by the lethal radius.
/// The historical inverse-square geometry (<see cref="Tuning.Warhead.ContinuousRodExponent"/>).</item>
/// <item><b>Blast</b> - a large high-explosive warhead whose blast/impulse does the damage
/// (the SAM / ARM / bomb class): a wide lethal radius that carries the shot. The historical
/// inverse-square geometry (<see cref="Tuning.Warhead.BlastExponent"/>).</item>
/// </list>
/// The class shapes the <i>falloff</i> of the miss-distance geometry term
/// (<c>Lethality.GeometryTerm</c>); the lethal radius itself stays the per-type data that
/// carries each warhead's reach (<see cref="MissileType.LethalRadius"/>).
/// </summary>
public enum WarheadClass
{
    /// <summary>A high-explosive fragmentation warhead (the casing-fragment cloud).</summary>
    Fragmentation,

    /// <summary>A continuous-rod (shaped-charge, expanding-ring) warhead.</summary>
    ContinuousRod,

    /// <summary>A large high-explosive blast/impulse warhead (SAM / ARM / bomb).</summary>
    Blast,
}

/// <summary>
/// Static definition of a missile type. Fully self-describing: the guidance category
/// (radar vs IR) and the Fox call number are data on the type, so a new missile - even a
/// new guidance category - is a new data instance (or a JSON file in <c>data/missiles</c>),
/// not a new enum value or a new class. The weapons, EW, radio, and sensor code all read
/// these two flags instead of switching on a fixed kind.
/// </summary>
public sealed class MissileType
{
    /// <summary>Display name (e.g. "IR", "SARH", "SAM").</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The Fox call number for this missile (1 = IR, 2 = SARH, 3 = ARH), or 0 if it makes
    /// no Fox call (a ground-launched SAM). Data-driven: each missile declares its own.
    /// </summary>
    public int FoxNumber { get; init; }

    /// <summary>
    /// Whether this missile is radar-guided (SARH, ARH, or SAM). Drives the EW
    /// countermeasure choice (chaff vs flares), the evasion model, and the seeker's radar
    /// state. An IR (heat-seeking) missile is not radar-guided.
    /// </summary>
    public bool IsRadarGuided { get; init; }

    /// <summary>
    /// Whether this missile's seeker is an <b>anti-radiation</b> seeker (T3.2(c)): it can
    /// home on a <i>radiating emitter</i> (a strong passive signal) rather than relying
    /// only on its target's radar cross-section. Two roles share the flag:
    /// <list type="bullet">
    /// <item>A <b>ground-launched</b> anti-radiation missile (a SAM) homes on its target's
    /// <i>jammer</i> when the target is jamming - <b>home-on-jam</b>. The jammer is a bright
    /// beacon, so the seeker holds a tighter lock than the RCS return alone: jamming is a
    /// double-edged sword (it blinds the enemy's <i>sensors</i> but beacons its <i>missiles</i>).</item>
    /// <item>An <b>air-launched</b> anti-radiation missile (an ARM, e.g. a HARM) <i>selects</i>
    /// and homes on the best radiating emitter (a ground SAM site, or a radiating aircraft) -
    /// the <b>SEAD</b> role. It prefers ground emitters, then the nearest.</item>
    /// </list>
    /// A normal radar-guided missile (SARH, ARH) is <c>false</c>: its seeker tracks the
    /// target's RCS return and is not affected by the target's own emissions.
    /// </summary>
    public bool IsAntiRadiation { get; init; }

    /// <summary>
    /// Whether this missile is an <b>anti-ship</b> weapon (I2): its designated targets are
    /// surface ships. The flag drives the employment side - the pilot's anti-ship side
    /// action (<c>PilotWeaponEmployment.TryAntiShip</c>) fires it at radar-detected ships
    /// inside the launch envelope, and the weapon choice keeps it out of the air-to-air
    /// shot (like the ARM and the bomb). The missile itself is an ordinary radar-guided
    /// type: its seeker homes on the ship's surface return exactly like an ARH on an
    /// aircraft - the difference is the <i>target</i>, not the seeker. (Anti-ship <b>bombs</b>
    /// are not modelled - the bomb path resolves against ground units only; a future unit
    /// would add the waterline blast there.)
    /// </summary>
    public bool IsAntiShip { get; init; }

    /// <summary>
    /// Whether this type is an unguided <b>bomb</b> (C5): a gravity-delivered munition
    /// released from the carrier aircraft with no motor, no guidance, and no seeker. A
    /// bomb flies a ballistic parabola under gravity (it inherits the release aircraft's
    /// velocity), has no proximity fuse, and detonates on <b>impact</b> - its warhead
    /// or submunitions spray over an area, so <see cref="LethalRadius"/> carries the
    /// bomb's <b>blast radius</b> (the area-damage extent; the terminal-Pk model reads
    /// it exactly like a warhead's lethal radius: full effect at the impact point, half
    /// at the edge). The weapons system steps bombs on their own ballistic branch and
    /// resolves them at terrain impact; the pilot releases them through a computed
    /// ballistic (CCIP-style) release solution rather than a launch envelope. Everything
    /// else a missile declares - seeker, guidance limits, energy model - is absent (0)
    /// for a bomb: the guidance-category flags stay false, and the loader exempts the
    /// missile-only fields (speed, ranges, proximity fuse, guidance limit) while
    /// requiring the blast radius instead.
    /// </summary>
    public bool IsBomb { get; init; }

    /// <summary>
    /// Whether this missile's seeker is <b>semi-active</b> radar homing (SARH): a passive
    /// receiver that can only track the target while the <i>launcher's</i> radar keeps
    /// illuminating it. Derived from the Fox convention (2 = SARH) so a new missile is
    /// self-describing: an active (ARH, Fox 3) or IR (Fox 1) seeker is <c>false</c> - it
    /// homes autonomously, fire-and-forget, independent of the launcher.
    ///
    /// <para>A semi-active missile that loses the launcher's illumination (the target jacks
    /// out of the radar's range/aspect, is jammed past burn-through, or the launcher turns
    /// away) goes blind: its seeker can no longer track, so it flies pitbull to its last
    /// intercept solution and - because the target has maneuvered off that stale point -
    /// misses (see <c>WeaponsSystem</c>). This is the core of why a fire-and-forget ARH
    /// (the F-16's AIM-120) outperforms a SARH (the MiG-29's R-27) against a maneuvering,
    /// jamming defender: the F-16 can launch and then turn away freely, while the MiG-29 is
    /// constrained to keep its radar on the F-16 or its own shot is lost.</para>
    /// </summary>
    public bool IsSemiActive => IsRadarGuided && FoxNumber == 2;

    /// <summary>
    /// Whether this missile is <b>fire-and-forget</b>: an active-radar (ARH, Fox 3) seeker
    /// that acquires and homes on the target autonomously after launch - the launcher's
    /// radar is not needed for the kill. Derived from the Fox convention, like
    /// <see cref="IsSemiActive"/>: an ARH (or an anti-radiation missile, Fox 3) is
    /// <c>true</c>; a SARH (Fox 2 - its terminal homing rides the launcher's
    /// illumination), an IR (Fox 1), or a command-guided SAM (Fox 0) is <c>false</c>.
    ///
    /// <para>The flag relaxes the <i>launcher's</i> track-quality requirement at the
    /// launch decision (the <c>fireAndForget</c> exemption in
    /// <see cref="Contact.IsLaunchWorthy"/>): the launcher's track cues the missile and
    /// feeds its midcourse updates, but the terminal acquisition is the missile's own
    /// seeker - a jamming-degraded yet <i>fresh</i> (non-coasted) radar fix is enough
    /// to launch one. A SARH keeps the full quality bar: a poor launcher track predicts
    /// a poor illumination the missile's semi-active seeker cannot work with.</para>
    /// </summary>
    public bool IsFireAndForget => IsRadarGuided && FoxNumber == 3;

    /// <summary>Flight speed (m/s).</summary>
    public required double Speed { get; init; }
    /// <summary>Maximum range (m, energy-limited).</summary>
    public required double MaxRange { get; init; }
    /// <summary>Maximum launch range (m).</summary>
    public required double LaunchRange { get; init; }
    /// <summary>Maximum lock range (m).</summary>
    public required double LockRange { get; init; }
    /// <summary>Maximum aspect for lock (rad, tail-chase limit).</summary>
    public required double MaxAspect { get; init; }
    /// <summary>
    /// Maximum guidance load factor (g): the hardest the missile's control surfaces can
    /// pull. The achievable *turn rate* follows from this and the current speed (see
    /// <see cref="MaxTurnRate"/>), so a fast missile turns through a smaller angle per
    /// second than a slow one for the same airframe limit. Real values run ~10-20 g for
    /// early IR/SARH seekers, 40-60 g for modern imaging-IR seekers, and 20-40 g for
    /// modern radar missiles.
    /// </summary>
    public required double MaxTurnG { get; init; }

    /// <summary>
    /// The maximum turn rate (rad/s) at <paramref name="speed"/> (m/s): a load-factor
    /// limit converts to an angular rate as ω = <c>MaxTurnG * g / speed</c>. At 850 m/s
    /// and 40 g that is ~0.46 rad/s (26°/s) - physical control-surface authority. (Before
    /// T1.2 this quantity was stored directly as rad/s with values of 8-28, implying
    /// ~1 900 g at 850 m/s, so guidance authority was effectively infinite and no target
    /// could out-turn a missile.)
    /// </summary>
    public double MaxTurnRate(double speed) => MaxTurnG * FlightModel.G / Math.Max(1.0, speed);

    /// <summary>
    /// Base hit probability (0..1): the *maximum* Pk (at a 0 m miss - a warhead that
    /// detonates against the airframe is a near-certain kill, so the shipped missiles are
    /// all calibrated to 0.95; T2.2(c)). The actual terminal Pk is this scaled down by the
    /// miss distance (the warhead's lethal radius), the target's peak load factor (a
    /// hard-maneuvering defender is a harder kill; T2.2(c)), the weather, and - for IR -
    /// the approach aspect; see <c>WeaponsSystem.TerminalPk</c>.
    /// </summary>
    public required double Pk { get; init; }
    /// <summary>Proximity fuse radius (m): the distance at which the proximity fuze detonates.</summary>
    public required double Proximity { get; init; }
    /// <summary>
    /// The warhead's lethal radius (m): the miss distance at which the Pk is halved. Optional -
    /// if 0, a default is derived from the proximity fuse radius (the blast is lethal well
    /// inside the fuze's detonation radius). See <see cref="EffectiveLethalRadius"/> (T2.2).
    /// </summary>
    public double LethalRadius { get; init; }

    /// <summary>
    /// The effective lethal radius (m): the declared <see cref="LethalRadius"/> if set, else a
    /// default of 70% of the proximity fuse radius (floored at 1 m so a degenerate 0 m fuse
    /// cannot produce a NaN geometry term). The miss-distance lethality model (T2.2) falls
    /// the terminal Pk off with the miss distance relative to this radius.
    /// </summary>
    public double EffectiveLethalRadius =>
        LethalRadius > 0 ? LethalRadius : Math.Max(Proximity * 0.7, 1.0);

    /// <summary>
    /// The warhead class (F3): the lethality mechanism that shapes the miss-distance
    /// falloff of the terminal Pk (see <see cref="WarheadClass"/>). The lethal radius
    /// (<see cref="LethalRadius"/>) carries the warhead's <i>reach</i>; the class carries
    /// its <i>falloff shape</i> - a fragmentation cloud collapses beyond the radius, a
    /// rod/blast lethality is carried by the radius itself. Optional in the data file;
    /// it defaults to <see cref="WarheadClass.Fragmentation"/> (the most common class -
    /// every shipped file declares it explicitly).
    /// </summary>
    public WarheadClass WarheadClass { get; init; } = WarheadClass.Fragmentation;

    /// <summary>
    /// Proximity-fuze arming time (s) (F3): the fuze is inert for this long after launch
    /// (the setback-arming delay) - a missile that reaches the fuze radius before the fuze
    /// has armed flies past it undetonated. 0 = armed at launch (the legacy behaviour, and
    /// the default): <b>every shipped type omits the field</b> - under the launch gates
    /// (the IR <see cref="MinLaunchRange"/>, the universal 100 m floor, the SAM site's
    /// 200 m floor) the delay is inert for every air-launched shot, the gates already carry
    /// the warhead arming (T4.3(b)), and no sourced per-type setback numbers exist, so a
    /// live value would be complexity without fidelity (the F3 measurement-first rule).
    /// The mechanism binds only where a gate allows a launch close enough that the fuze
    /// cannot arm before the missile reaches the target; a future sourced type can declare it.
    /// </summary>
    public double FuzeArmTime { get; init; }

    /// <summary>
    /// Seeker acquisition range (m): the seeker can only track the target while it is
    /// this close. Beyond it the missile is on midcourse guidance (radar-guided: the
    /// launcher's radar via datalink; IR: inertial coast) - the seeker itself can't
    /// re-converge on truth from far away.
    /// </summary>
    public required double SeekerRange { get; init; }

    /// <summary>
    /// Base seeker position error (m), scaled up by range in the weapons system. The
    /// seeker is a dedicated, high-quality sensor, so this is smaller than an air radar's.
    /// </summary>
    public required double SeekerError { get; init; }

    /// <summary>
    /// The seeker's gimbal limit / look angle (rad, half-angle): the seeker is fixed on the
    /// missile's axis (boresight) and can only track while the target stays within this
    /// cone around it. When the target swings outside - a hard break at close range, an
    /// overshoot - the seeker loses lock and the missile falls through to the guidance
    /// fallbacks (midcourse datalink for a radar-guided missile, pitbull, or a coast); the
    /// seeker re-acquires when the target re-enters the cone (and the range gate). 0 = no
    /// gimbal limit (the legacy/unlimited sentinel, like the zero ranges).
    ///
    /// <para>F1: the cone is floored by the type's <see cref="MaxAspect"/> - the launch
    /// gate already permits launching at up to that aspect, and a missile launched along
    /// the launcher's heading starts with the target exactly that far off its axis, so a
    /// seeker narrower than the launch gate would waste legal launches. The shipped data
    /// takes the wider of a sourced seeker field-of-regard and that floor (the AMRAAM
    /// family +/-60°, the R-73's +/-75° in-flight limit, the HOBS IIRs' 90°+); where no source
    /// binds, the floor does.</para>
    /// </summary>
    public double GimbalLimit { get; init; }

    /// <summary>
    /// Seconds after a successful decoy before the seeker re-acquires the true target;
    /// 0 means the missile cannot re-acquire (a decoy is permanent - it coasts off).
    /// Real seekers vary: modern IRSTs (AIM-9X, IRIS-T) and active-radar seekers can
    /// re-lock once the decoy burns out, while older/semi-active seekers lock onto the
    /// decoy and are lost. Data-driven so each missile declares its own capability.
    /// </summary>
    public double ReacquireDelay { get; init; }

    /// <summary>
    /// Minimum launch range (m) (T4.3(b)): closer than this, a launch is not taken - the
    /// warhead has not armed, the seeker has not acquired, and the launcher is inside the
    /// motor's blast/fragment zone. 0 = absent (the universal 100 m physical floor in
    /// <c>WeaponsSystem.TryLaunchMissile</c> applies); the IR missiles declare a
    /// representative arming + acquisition distance. A doctrine floor on top of the
    /// physics, not a replacement for it.
    /// </summary>
    public double MinLaunchRange { get; init; }

    // --- Energy model (T2.1) -------------------------------------------------------
    // The boost/sustain/coast energy model. All of these default to 0, which means
    // "absent": a missile type without them falls back to the legacy constant-speed model
    // (see <c>MissileKinematics.HasEnergyModel</c>). A missile that declares them gets a
    // physical energy model: mass flow, thrust, drag (with a Mach factor), gravity, and an
    // aero-g-limited turn, with a physical end condition instead of a range timer.

    /// <summary>Total mass at launch, propellant included (kg).</summary>
    public double LaunchMass { get; init; }
    /// <summary>Propellant mass (kg); burns over <see cref="TotalBurnTime"/>.</summary>
    public double PropellantMass { get; init; }
    /// <summary>Thrust during the boost phase (N).</summary>
    public double BoostThrust { get; init; }
    /// <summary>Boost-phase duration (s).</summary>
    public double BoostTime { get; init; }
    /// <summary>Thrust during the sustain phase (N).</summary>
    public double SustainThrust { get; init; }
    /// <summary>Sustain-phase duration (s).</summary>
    public double SustainTime { get; init; }
    /// <summary>Reference area for the drag calculation (m^2).</summary>
    public double ReferenceArea { get; init; }
    /// <summary>Zero-lift drag coefficient (dimensionless).</summary>
    public double Cd0 { get; init; }
    /// <summary>Maximum lift coefficient (dimensionless); bounds the available aero g.</summary>
    public double ClMax { get; init; }
    /// <summary>
    /// Loft climb angle (rad) for long shots: the missile flies a climb profile during
    /// boost to trade speed for altitude (a lofted shot out-ranges a direct one). 0 = no
    /// loft (fly level). Used by the launch profile (T2.1c).
    /// </summary>
    public double LoftAngle { get; init; }

    /// <summary>
    /// Whether this missile steers its thrust vector as well as its aerodynamic surfaces.
    /// During boost, TVC course adjustments do not subtract zero-lift drag from the
    /// sustained-turn budget (see <see cref="MissileAero.SustainedLoadFactor"/>).
    /// Optional in JSON and false by default; this does not alter speed integration or
    /// the instantaneous aero-g limit.
    /// </summary>
    public bool ThrustVectoring { get; init; }

    /// <summary>Total propellant burn time (boost + sustain, seconds).</summary>
    public double TotalBurnTime => BoostTime + SustainTime;
}

/// <summary>
/// Built-in missile types. The prototype ships four (IR, SARH, ARH, SAM); adding a new
/// weapon system is just adding another data instance here (or a JSON file in
/// <c>data/missiles</c>) - the weapons system is data-driven.
/// </summary>
public static class MissileTypes
{
    /// <summary>
    /// Short-range infrared homing missile: fast lock, tight turn (45 g), big aspect limit.
    /// <b>Speed is ~Mach 2 (700 m/s)</b> - deliberately faster than a fighter's afterburner
    /// speed (~590 m/s). An IR missile that is slower than its target can never close on one
    /// that turns directly away and lights the afterburner (the standard evade), so it would
    /// expire at a few km off the target with a 0% hit rate regardless of seeker quality (P3).
    /// The speed is kept moderate (not Mach 2.5) so the missile does not overshoot a turning
    /// target and fly out of the battle area; the range budget is sized so the missile has the
    /// energy to close from the launch range on a fleeing target.
    /// </summary>
    public static MissileType Ir { get; } = new()
    {
        Name = "IR",
        FoxNumber = 1,
        IsRadarGuided = false,
        Speed = 850,
        MaxRange = 28_000,
        LaunchRange = 8_000,
        LockRange = 4_000,
        MaxAspect = 1.2,      // ~69°
        MaxTurnG = 45,
        Pk = 0.95,            // T2.2(c): max Pk at a 0 m miss (a near-certain kill)
        Proximity = 18,
        LethalRadius = 4.8,   // T2.2(c): mirrors the calibrated data file (ir.json)
        WarheadClass = WarheadClass.Fragmentation, // F3: mirrors ir.json
        SeekerRange = 4_000,   // IR seekers have a short acquisition range
        SeekerError = 15,
        GimbalLimit = 1.4,     // ~80°: mirrors ir.json (a generic modern IR seeker)
        MinLaunchRange = 500,  // T4.3(b): arming + seeker-acquisition distance (mirrors ir.json)
        // Energy model (T2.1): a short-range IR missile (AIM-9-like).
        LaunchMass = 88,
        PropellantMass = 60,
        BoostThrust = 50_000,
        BoostTime = 2.0,
        SustainThrust = 12_000,
        SustainTime = 4.0,
        ReferenceArea = 0.02,
        Cd0 = 0.15,
        ClMax = 3.0,
    };

    /// <summary>
    /// Medium-range semi-active radar homing (SARH) air-to-air missile - Fox 2. The
    /// launcher's radar illuminates the target: longer reach than IR but less agile, and
    /// countered by chaff (not flares) plus maneuvers. Radar seekers track from further out
    /// than IR but with more error.
    /// </summary>
    public static MissileType Sarh { get; } = new()
    {
        Name = "SARH",
        FoxNumber = 2,
        IsRadarGuided = true,
        Speed = 1_200,
        MaxRange = 24_000,
        LaunchRange = 12_000,
        LockRange = 10_000,
        MaxAspect = 0.9,
        MaxTurnG = 22,
        Pk = 0.95,            // T2.2(c): max Pk at a 0 m miss (a near-certain kill)
        Proximity = 20,
        LethalRadius = 10,    // T2.2(c): mirrors the calibrated data file (sarh.json)
        WarheadClass = WarheadClass.Fragmentation, // F3: mirrors sarh.json
        SeekerRange = 15_000,
        SeekerError = 25,
        GimbalLimit = 1.05,    // ~60°: mirrors sarh.json (the radar-seeker band)
        // Energy model (T2.1): a medium-range SARH missile.
        LaunchMass = 110,
        PropellantMass = 70,
        BoostThrust = 80_000,
        BoostTime = 2.0,
        SustainThrust = 20_000,
        SustainTime = 5.0,
        ReferenceArea = 0.025,
        Cd0 = 0.18,
        ClMax = 3.0,
    };

    /// <summary>
    /// Long-range active radar homing (ARH) air-to-air missile - Fox 3. Fire-and-forget
    /// beyond visual range: the missile carries its own radar. The longest reach of the AAMs
    /// with a lower turn limit than a short-range IR missile (35 g vs 45 g); countered by
    /// chaff and jamming as well as by hard turns at the endgame.
    /// </summary>
    public static MissileType Arh { get; } = new()
    {
        Name = "ARH",
        FoxNumber = 3,
        IsRadarGuided = true,
        Speed = 1_500,
        MaxRange = 30_000,
        LaunchRange = 18_000,
        LockRange = 18_000,
        MaxAspect = 1.0,
        MaxTurnG = 35,
        Pk = 0.95,            // T2.2(c): max Pk at a 0 m miss (a near-certain kill)
        Proximity = 25,
        LethalRadius = 8.8,   // T2.2(c): mirrors the calibrated data file (arh.json)
        WarheadClass = WarheadClass.Fragmentation, // F3: mirrors arh.json
        SeekerRange = 20_000,
        SeekerError = 30,
        GimbalLimit = 1.05,    // ~60°: mirrors arh.json (the AMRAAM-band sourced figure)
        ReacquireDelay = 3.0,   // modern ARH seekers re-lock once the chaff burns out
        // Energy model (T2.1): a long-range ARH missile (AIM-120-like).
        LaunchMass = 160,
        PropellantMass = 100,
        BoostThrust = 100_000,
        BoostTime = 2.0,
        SustainThrust = 25_000,
        SustainTime = 6.0,
        ReferenceArea = 0.03,
        Cd0 = 0.2,
        ClMax = 3.0,
        LoftAngle = 0.6,   // ~34°: a long shot climbs during boost, then dives (T2.1c)
    };

    /// <summary>
    /// Surface-to-air missile (radar-guided): fast, launched from a SAM site. A 25 g limit
    /// makes a hard, late turn a real (if risky) counter, with chaff as the primary one.
    /// Short/medium range so the site's envelope is a zone to avoid rather than the whole map.
    /// </summary>
    public static MissileType Sam { get; } = new()
    {
        Name = "SAM",
        FoxNumber = 0,
        IsRadarGuided = true,
        // T3.2(c) home-on-jam: when its (aircraft) target is jamming, the seeker locks onto
        // the jammer - a bright beacon - for a tighter lock than the RCS return alone.
        IsAntiRadiation = true,
        Speed = 1_400,
        MaxRange = 30_000,
        LaunchRange = 25_000,
        LockRange = 20_000,
        MaxAspect = 1.5,      // ground can engage most aspects
        MaxTurnG = 25,
        Pk = 0.95,            // T2.2(c): max Pk at a 0 m miss (a near-certain kill)
        Proximity = 30,
        LethalRadius = 15,    // T2.2(c): mirrors the calibrated data file (sam.json)
        WarheadClass = WarheadClass.Blast, // F3: mirrors sam.json (the SAM/ARM/bomb class)
        SeekerRange = 20_000,  // radar seekers track from much further out
        SeekerError = 20,
        GimbalLimit = 1.5,     // ~86°: mirrors sam.json (the launch-aspect floor; ground-launched)
        // Energy model (T2.1): a surface-to-air missile (heavier, higher thrust).
        LaunchMass = 200,
        PropellantMass = 120,
        BoostThrust = 150_000,
        BoostTime = 2.5,
        SustainThrust = 40_000,
        SustainTime = 8.0,
        ReferenceArea = 0.04,
        Cd0 = 0.2,
        ClMax = 3.0,
    };

    /// <summary>All built-in missile types (the default <see cref="MissileCatalog"/>).</summary>
    public static IReadOnlyList<MissileType> All { get; } = new[] { Ir, Sarh, Arh, Sam };
}

/// <summary>
/// A missile's place in a loadout: the type it is and how many are carried. The type is a
/// reference to a shared <see cref="MissileType"/> (from the battle's catalog), so the
/// loadout, the pilot, and the weapons system all agree on the same definition.
/// </summary>
public sealed class MissileLoad
{
    /// <summary>The missile type carried.</summary>
    public required MissileType Type { get; init; }
    /// <summary>How many are carried (decrements as they are spent).</summary>
    public int Count { get; set; }
}

/// <summary>
/// A missile reference in an airframe's default weapons: the missile's name (resolved
/// against the battle's <see cref="MissileCatalog"/> at load time) and how many are
/// carried. This is what lets an aircraft's JSON name its missiles without the core
/// knowing the specific types - a new missile is a JSON file, and an airframe that wants
/// it just names it.
/// </summary>
public sealed class MissileLoadSpec
{
    /// <summary>The missile's name (matched against the catalog, case-insensitive).</summary>
    public string Name { get; set; } = "";
    /// <summary>How many are carried.</summary>
    public int Count { get; set; }
}

/// <summary>
/// The set of missile types available in a battle. Held by the <see cref="BattleSimulation"/>
/// (defaulting to the four built-ins) and overridable by a catalog loaded from
/// <c>data/missiles</c>. This is the injection point that makes missiles data-driven: a new
/// missile type (even a new guidance category) is a JSON file, not code.
/// </summary>
public sealed class MissileCatalog
{
    /// <summary>All missile types in the catalog.</summary>
    public IReadOnlyList<MissileType> Missiles { get; }

    private readonly Dictionary<string, MissileType> _byName;

    /// <summary>Create a catalog from the given missile types (indexed by name).</summary>
    public MissileCatalog(IEnumerable<MissileType> missiles)
    {
        var list = missiles.ToList();
        Missiles = list;
        _byName = new Dictionary<string, MissileType>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in list)
            _byName[m.Name] = m;
    }

    /// <summary>The built-in catalog (the four prototype missiles).</summary>
    public static MissileCatalog Default { get; } = new(MissileTypes.All);

    /// <summary>Find a missile type by name (case-insensitive), or null if absent.</summary>
    public MissileType? Find(string name) =>
        _byName.TryGetValue(name, out var m) ? m : null;

    /// <summary>
    /// The first non-radar-guided (IR) missile, or null if the catalog has none. A bomb
    /// (C5) is not an IR missile - it has no seeker at all - so it never wins this lookup
    /// (the sensors read it for the IR lock range; a bomb's zero fields would blank it).
    /// </summary>
    public MissileType? FindIr() => Missiles.FirstOrDefault(m => !m.IsRadarGuided && !m.IsBomb);
}

/// <summary>The flight phase of a live missile.</summary>
public enum MissileState
{
    /// <summary>Coasting straight on the launch aim (seeker not yet active).</summary>
    Coast,
    /// <summary>Seeking the target (guided).</summary>
    Seek,
    /// <summary>Expired, hit, or decoyed - no longer live.</summary>
    Dead,
}

/// <summary>A live missile in the world. Implements <see cref="IEntity"/>.</summary>
public sealed class Missile : IEntity
{
    /// <summary>Unique entity id (assigned by the simulation).</summary>
    public int Id { get; }
    /// <summary>The static definition of this missile type.</summary>
    public required MissileType Type { get; init; }
    /// <summary>The id of the unit (aircraft or ground unit) that launched it.</summary>
    public required int LauncherId { get; init; }

    /// <summary>The launching faction (set at launch).</summary>
    public Faction Faction { get; init; }

    /// <summary>True if launched from a ground unit (SAM); false if from an aircraft.</summary>
    public bool LauncherIsGround { get; init; }

    /// <summary>The id of the target, or null if the track was lost.</summary>
    public int? TargetId { get; set; }
    /// <summary>World position (meters).</summary>
    public Vec3 Pos { get; set; }
    /// <summary>Velocity vector (m/s).</summary>
    public Vec3 Vel { get; set; }
    /// <summary>Distance travelled since launch (meters).</summary>
    public double Travelled { get; set; }
    /// <summary>Time since launch (seconds).</summary>
    public double Age { get; set; }
    /// <summary>
    /// The missile's speed at the moment of launch (m/s) (T4.1a). An air-launched missile
    /// inherits the launcher's velocity, so this is the launcher's airspeed (plus the climb
    /// component); a ground-launched one is the design speed (the ground adds nothing). The
    /// motor then boosts the missile to its design max (<see cref="MissileType.Speed"/>) and
    /// the energy model caps the speed at the peak <c>max(Type.Speed, LaunchSpeed)</c> -
    /// normally the design max, or the inherited speed when a fast launcher hands the
    /// missile more energy than its motor can add. Set in the object initializer at launch
    /// (after the constructor, per the init-property rule).
    /// </summary>
    public double LaunchSpeed { get; set; }

    /// <summary>
    /// The launcher-to-target distance (m) at the moment of launch - the engagement
    /// geometry the shot was fired from. Set in the object initializer at every launch
    /// path (the <b>true</b> distance: the fire gate's decision uses the sensor estimate,
    /// the record reports the physical fact). 0 when the missile was built outside a
    /// launch path (a test fixture). Diagnostic only: read at resolution into the
    /// <see cref="Shot"/> record, never by the flight or guidance logic (the <see
    /// cref="Shot"/> contract - it cannot affect the deterministic outcome).
    /// </summary>
    public double LaunchRange { get; set; }

    /// <summary>The current flight phase (defaults to Coast).</summary>
    public MissileState State { get; set; } = MissileState.Coast;
    /// <summary>Seconds of coasting before the seeker activates.</summary>
    public double CoastTime { get; set; } = 1.2;
    /// <summary>Whether a countermeasure decoyed this missile.</summary>
    public bool Decoyed { get; set; }

    /// <summary>
    /// Whether this shot was launched through the no-escape fire gate (T4.1c): the gate's
    /// two-body intercept predicted the missile would reach the target, so the shot is a
    /// data point for the gate/flyout agreement diagnostic (the <c>Shot</c> record copies
    /// the flag; the validation harness tallies it per weapon). False for force-launched
    /// (canary) shots, SAMs (their gate is the simple range/altitude envelope, not the
    /// no-escape model), and ARMs (no gate). Diagnostic only: it is read at resolution,
    /// never by the flight or guidance logic.
    /// </summary>
    public bool GatePredictedHit { get; set; }

    /// <summary>
    /// The peak load factor (g) the target has pulled since launch, capped at 10 (T2.2(c)).
    /// The weapons system updates it every tick while the target is alive; the terminal Pk
    /// is scaled down by it (<c>WeaponsSystem.TerminalPk</c>): a target that pulled hard g
    /// anywhere during the engagement is a hard-maneuvering defender, even if it is flying
    /// straight at the moment the fuze fires (a pilot's defensive burst usually ends before
    /// the intercept). 1.0 until the missile has observed a live target.
    /// </summary>
    public double TargetG { get; set; } = 1.0;

    /// <summary>
    /// The per-tick closest approach to the target over the flight (m), reported by the
    /// endgame instrumentation (F0) via the shot record's <see cref="Endgame"/>. A
    /// dimensional aircraft uses the swept oriented-surface distance (certified synchronized
    /// geometry while it rotates); a zero-dimension synthetic model retains the legacy
    /// point-to-point minimum. Updated every tick the target is alive; diagnostic only (it
    /// never feeds back into the guidance or flight logic, and never touches the RNG).
    /// Null until the missile has had a live target to approach; bombs (which bypass the
    /// guidance loop) never set it.
    /// </summary>
    public double? MinDistToTarget { get; set; }

    /// <summary>
    /// The target this missile was launched at. Unlike <see cref="TargetId"/> (which a
    /// successful decoy nulls), this is fixed at launch so a seeker that can re-acquire
    /// knows which target to re-lock onto once the decoy burns out.
    /// </summary>
    public int? OriginalTargetId { get; set; }

    /// <summary>
    /// The target this missile was designated against at launch (C5) - unlike
    /// <see cref="OriginalTargetId"/> (which an ARM re-selection updates to the current
    /// designation for the decoy re-lock), this is never overwritten: the mismatch between
    /// the two is a midcourse re-selection, and the shot record's overkill evidence reads
    /// it (a shot whose launch designation was destroyed by a sibling weapon before this
    /// one resolved was overkill, not a dead flyout - the dead-weapon guard's exemption).
    /// </summary>
    public int? LaunchTargetId { get; set; }

    /// <summary>
    /// The missile's <see cref="Age"/> at the moment it was decoyed, so the weapons
    /// system knows when the <see cref="MissileType.ReacquireDelay"/> has elapsed.
    /// </summary>
    public double DecoyAge { get; set; }

    /// <summary>
    /// The missile's own seeker track on the target: a maneuvering-aware Kalman filter
    /// (constant-acceleration model with adaptive process noise) built from the seeker's
    /// noisy measurements. The missile steers on this estimate (not the target's true
    /// state), so sensor error propagates through the whole shot - the seeker cannot
    /// re-converge on truth the way a god-view guidance would. The CA model + adaptive gain
    /// is what lets the seeker keep up with a turning/evading target (P3).
    /// </summary>
    public KalmanTrack? SeekerTrack { get; set; }

    /// <summary>
    /// The last guidance estimate the missile was steered on (position / velocity /
    /// acceleration, from the midcourse datalink picture or the seeker track), and the
    /// missile age at which it was last updated. This is the starting point for the
    /// pitbull: when the datalink picture is lost the missile extrapolates this solution
    /// to a fixed intercept point and flies to it (inertial flight) instead of coasting
    /// straight on a stale velocity - matching a real missile that keeps flying to where
    /// its target was last predicted to be after the datalink drops ("go pitbull").
    /// </summary>
    public Vec3 LastEstPos { get; set; }
    /// <summary>The velocity part of the last guidance estimate (see <see cref="LastEstPos"/>).</summary>
    public Vec3 LastEstVel { get; set; }
    /// <summary>The acceleration part of the last guidance estimate (see <see cref="LastEstPos"/>).</summary>
    public Vec3 LastEstAcc { get; set; }
    /// <summary>The missile age at which <see cref="LastEstPos"/> was last updated.</summary>
    public double LastEstTime { get; set; }
    /// <summary>Whether the missile has ever received a guidance estimate (so the pitbull
    /// has a valid starting point).</summary>
    public bool HasEstimate { get; set; }

    /// <summary>
    /// The fixed intercept point the missile flies to in pitbull mode: the last guidance
    /// estimate extrapolated to the intercept, computed ONCE when the datalink drops. It
    /// is fixed (not re-aimed every tick) so a shot already on a clean closing path stays
    /// on it (no over-correction) while an off-course shot turns once toward the solution.
    /// </summary>
    public Vec3 PitbullPoint { get; set; }
    /// <summary>Whether the missile is currently in pitbull mode (datalink lost, flying to
    /// <see cref="PitbullPoint"/>). Cleared when the seeker activates or the datalink
    /// re-acquires.</summary>
    public bool PitbullActive { get; set; }

    /// <summary>
    /// Whether this missile is lofting (T2.1c): it was launched at a long-range target and
    /// climbs at <see cref="MissileType.LoftAngle"/> during the boost phase to trade speed
    /// for altitude, then dives down on the target after boost. The high-altitude coast is
    /// in thinner air (less drag), so a lofted long shot out-ranges a direct one. Set at
    /// launch; a no-loft type (<c>LoftAngle == 0</c>) or a short shot never sets it.
    /// </summary>
    public bool Lofting { get; set; }

    /// <summary>Current guidance load factor in g (set by the weapons system while steering).</summary>
    public double LoadFactor { get; set; } = 1.0;

    /// <summary>Create a missile with the given id. The <c>required</c> properties are set in the object initializer.</summary>
    public Missile(int id) { Id = id; }

    /// <summary>Speed (m/s).</summary>
    public double Speed => Vel.Length;

    // --- IEntity: the unified dynamic-object view -------------------------------

    /// <summary>A generated name, e.g. "IR-0007" or "SAM-0012".</summary>
    public string Name => $"{Type.Name}-{Id:D4}";

    /// <summary>Always <see cref="EntityKind.Missile"/>.</summary>
    public EntityKind Kind => EntityKind.Missile;

    /// <summary>Velocity vector (m/s).</summary>
    public Vec3 Velocity => Vel;

    /// <summary>Always 0 - a missile does not roll.</summary>
    public double Roll => 0.0;

    /// <summary>Pitch (rad, + nose up), derived from the velocity vector.</summary>
    public double Pitch
    {
        get
        {
            var hSpeed = Math.Sqrt(Vel.X * Vel.X + Vel.Y * Vel.Y);
            return Math.Atan2(Vel.Z, Math.Max(1.0, hSpeed));
        }
    }

    /// <summary>Yaw (rad, 0 = north, clockwise), derived from the velocity vector.</summary>
    public double Yaw => Vec3.HeadingOf(Vel);

    /// <summary>Whether the missile is still live (false once it hits, expires, or is decoyed).</summary>
    public bool Alive => State != MissileState.Dead;

    /// <summary>1 while live, 0 once dead.</summary>
    public double Integrity => Alive ? 1.0 : 0.0;

    /// <summary>Speed (m/s).</summary>
    public double Airspeed => Vel.Length;

    /// <summary>Always 0 - a missile has no angle of attack.</summary>
    public double AngleOfAttack => 0.0;

    /// <summary>
    /// Remaining propellant as a 0..1 fraction. With the energy model (T2.1) this is the
    /// propellant fraction (1 until the burn starts, 0 at burnout); without it (the legacy
    /// constant-speed model) it is the range-budget fraction (1 - Travelled/MaxRange).
    /// </summary>
    public double Fuel =>
        MissileKinematics.HasEnergyModel(Type)
            ? Math.Max(0.0, 1.0 - Math.Min(1.0, Age / Math.Max(1e-9, Type.TotalBurnTime)))
            : Math.Max(0.0, 1.0 - Travelled / Math.Max(1.0, Type.MaxRange));

    /// <summary>A radar-guided missile in its seek phase is tracking; otherwise no radar.</summary>
    public RadarState RadarState =>
        State == MissileState.Seek && Type.IsRadarGuided
            ? RadarState.Track
            : RadarState.Off;
}
