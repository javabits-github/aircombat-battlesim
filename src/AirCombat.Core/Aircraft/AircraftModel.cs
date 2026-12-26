using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Air;

/// <summary>
/// The operational role of an airframe (K1 - decision 7: a role-tagged aircraft, not a
/// new entity kind). The role shapes what the airframe's pilot may do and what the
/// airframe contributes; everything else about it (the flight model, the entity model,
/// the damage model) is the plain aircraft it always was.
/// </summary>
public enum AirframeRole
{
    /// <summary>
    /// A fighter/attack airframe - the default, and every airframe that existed before
    /// K1: it searches, engages, and RTBs exactly as before.
    /// </summary>
    Fighter,
    /// <summary>
    /// An airborne early warning airframe - a big-radar C2 platform. Its long-range
    /// picture feeds the faction data link through the existing sensor/data-link
    /// machinery (no new C2 system), and its crew takes no targets (the acquisition
    /// discipline gate in the AI): it holds its station area instead of charging into
    /// a fight it cannot - or should not - fight.
    /// </summary>
    Aew,
    /// <summary>
    /// A tanker - an aerial-refueling platform. It offloads fuel to friendly
    /// receivers inside <see cref="Tuning.Refueling.Envelope"/> (the refueling step);
    /// a fuel-critical fighter within <see cref="Tuning.Refueling.DiversionRange"/>
    /// diverts to it instead of returning to base.
    /// </summary>
    Tanker,
}

/// <summary>
/// Static performance definition of an aircraft type. Values are fictional but in
/// the ballpark of modern 4th/5th gen fighters so the physics behaves plausibly.
/// </summary>
public sealed class AircraftModel
{
    /// <summary>Display name of the airframe (e.g. "F-35C").</summary>
    public required string Name { get; init; }

    /// <summary>Empty-ish mass in kg (airframe + crew + average fuel).</summary>
    public required double Mass { get; init; }

    /// <summary>Wing reference area in m^2.</summary>
    public required double WingArea { get; init; }

    /// <summary>
    /// Overall nose-to-tail length in m. Together with <see cref="Wingspan"/> and
    /// <see cref="Height"/>, this declares the oriented airframe envelope used by the
    /// terminal weapon geometry. All three are zero for a synthetic/legacy model, which
    /// deliberately retains the old center-point target behavior.
    /// </summary>
    public double Length { get; init; }

    /// <summary>Tip-to-tip wingspan in m; declared together with <see cref="Length"/> and <see cref="Height"/>.</summary>
    public double Wingspan { get; init; }

    /// <summary>Overall vertical height in m; declared together with <see cref="Length"/> and <see cref="Wingspan"/>.</summary>
    public double Height { get; init; }

    /// <summary>Whether this model declares a physical airframe envelope (all three dimensions are positive).</summary>
    public bool HasDimensions => Length > 0 && Wingspan > 0 && Height > 0;

    /// <summary>Parasitic drag coefficient (Cd0).</summary>
    public required double Cd0 { get; init; }

    /// <summary>Induced drag factor (k). Drag = q*S*(Cd0 + k*n^2).</summary>
    public required double KInduced { get; init; }

    /// <summary>
    /// Lift-curve slope (per radian) in the linear region, used to derive the angle of
    /// attack from the required lift coefficient: AoA ~ CL / CLα. A real wing is ~2π
    /// (thin-airfoil) to ~5-6 per radian; 0.1 would be 10x too small.
    /// </summary>
    public double ClAlpha { get; init; } = 6.0;

    /// <summary>
    /// Stall angle of attack (rad). The lift curve is linear up to this point and
    /// saturates beyond it, so the derived AoA is capped here.
    /// </summary>
    public double StallAoA { get; init; } = 0.35; // ~20°

    /// <summary>
    /// Max thrust in N, sea level. For a jet: the afterburner figure (the flight model
    /// uses <see cref="MilitaryThrust"/> without it). For a propeller (T4.2a): the peak
    /// (static) thrust - the cap on the constant-power curve T = P*η/v.
    /// </summary>
    public required double MaxThrust { get; init; }

    /// <summary>Military (dry) thrust in N, sea level. For a propeller this equals maxThrust (a supercharged engine has no afterburner); the propeller branch ignores it.</summary>
    public required double MilitaryThrust { get; init; }

    /// <summary>
    /// Whether this airframe is propeller-driven (true) or a jet (false, the default).
    /// The flight model branches on it (T4.2a): a jet gets constant-N thrust, a prop
    /// the constant-power branch (<see cref="PropPower"/> turned into T = P*η/v, capped
    /// at <see cref="MaxThrust"/>).
    /// </summary>
    public bool Propeller { get; init; }

    /// <summary>
    /// Rated shaft power in kW (propeller aircraft only; 0 for jets). The propeller
    /// branch of the flight model (T4.2a) turns this into thrust: T = P*η/v, capped at
    /// <see cref="MaxThrust"/> (the peak/static thrust).
    /// </summary>
    public double PropPower { get; init; }

    /// <summary>
    /// Critical Mach number (T4.2a): the Mach number at which the wave-drag rise in
    /// <see cref="Cd0"/> begins (the shared shape is
    /// <see cref="FlightModel.WaveDragFraction"/>). Zero below it; for a WWII prop
    /// (~0.7) the rise sits far outside its envelope, for a jet it is what sets the top
    /// speed (no clamp). Default 0.8 = a generic jet.
    /// </summary>
    public double CriticalMach { get; init; } = 0.8;

    /// <summary>Sustained max load factor (g).</summary>
    public required double MaxG { get; init; }

    /// <summary>
    /// Published top speed in m/s. The flight model no longer clamps to it (T4.2a: the
    /// top speed emerges from thrust = drag); pilots and the BFM still use it as their
    /// reference for "fast" (yo-yo and energy-management triggers).
    /// </summary>
    public required double MaxSpeed { get; init; }

    /// <summary>Stall speed in m/s.</summary>
    public required double StallSpeed { get; init; }

    /// <summary>Fuel capacity in kg.</summary>
    public required double FuelCapacity { get; init; }

    /// <summary>
    /// Thrust-specific fuel consumption (G3 - mass as state), in place of the old flat
    /// <c>fuelBurn</c> rate: the fuel flow now follows the thrust the engine actually
    /// produces, so it scales with throttle, air density, damage, and the afterburner
    /// instead of a fixed kg/s. <b>Units depend on the propulsion branch</b> (the same
    /// split a real fuel model makes):
    /// <list type="bullet">
    /// <item><b>Jets</b> (<see cref="Propeller"/> false): kg of fuel per kilogram-force of
    /// thrust per hour (the conventional TSFC unit, 1/h). Fuel flow
    /// (kg/s) = <c>Tsfc * T / 9.81 / 3600</c> with T the effective thrust in newtons; the
    /// afterburner multiplies by <see cref="FlightModel.AfterburnerTsfcFactor"/> (the
    /// afterburner's ~2x TSFC penalty, applied to the real afterburner thrust).</item>
    /// <item><b>Propellers</b>: kg of fuel per kilowatt-hour of shaft power (a piston's
    /// bsfc; thrust is power/speed, so a thrust-based figure is meaningless for them).
    /// Fuel flow (kg/s) = <c>Tsfc * PropPower / 3600</c> at the commanded throttle.</item>
    /// </list>
    /// <para><b>Provenance - derived, not published.</b> Each airframe's value is derived
    /// from its <i>established</i> fuel-flow calibration (the old flat rate at full
    /// throttle, military power, sea level - jets: <c>fuelBurn*9.81*3600/militaryThrust</c>;
    /// props: <c>fuelBurn*3600/propPower</c>), so the reference-condition fuel flow - and
    /// with it the battle pacing measured over the project's history - is preserved
    /// exactly while the model becomes thrust-proportional. The jet figures therefore sit
    /// below published dry TSFC (~0.75-1.2 1/h) for the modern types and above it for the
    /// low-thrust cold-war jets, and the prop figures sit ~12x above published piston bsfc
    /// (~0.25-0.30 kg/kWh): the established calibration is a game-pacing figure, and
    /// re-calibrating fuel flow to published engine data is a separate data unit, not a
    /// silent side effect of this one. The loader rejects <c>tsfc &lt;= 0</c> - every airframe
    /// must declare it (the G5 completeness invariant).</para>
    /// </summary>
    public required double Tsfc { get; init; }

    /// <summary>Below this fuel (kg) the pilot declares emergency and heads home.</summary>
    public required double FuelReserve { get; init; }

    /// <summary>Max service ceiling in m.</summary>
    public required double MaxAltitude { get; init; }

    /// <summary>Radar detection range in m (for a conventional, non-stealth target).</summary>
    public required double RadarRange { get; init; }

    /// <summary>Visual detection range in m.</summary>
    public required double VisualRange { get; init; }

    /// <summary>
    /// Infrared search (IRST) detection range in m for a target of average signature:
    /// the effective range is scaled down by the target's aspect (rear = exhaust plume,
    /// hottest; nose-on, coolest), altitude (near-ground blends into the warm ground
    /// background), and weather (clouds/rain absorb IR) - see <c>IrPhysics</c>. It is
    /// independent of RCS, so a stealth target is visible to it. 0 = no IRST fitted
    /// (the pre-IRST eras: WWII props and early cold-war jets).
    /// </summary>
    public double IrstRange { get; init; } = 0;

    /// <summary>
    /// Nominal relative radar cross-section. 1.0 = conventional. Radar detection range
    /// scales with RCS to the 1/4 power, so a stealth airframe (RCS 0.05) is detected at
    /// roughly half the range of a conventional one. This is the fallback used for every
    /// aspect when no aspect values are set - a conventional airframe's RCS is roughly
    /// aspect-independent, so the single scalar is the honest approximation for it.
    /// </summary>
    public double Rcs { get; init; } = 1.0;

    /// <summary>Relative RCS seen from the front (0° off the nose). 0 = not set (use <see cref="Rcs"/>).</summary>
    public double RcsFront { get; init; }

    /// <summary>Relative RCS seen from the side (90° off the nose). 0 = not set (use <see cref="Rcs"/>).</summary>
    public double RcsSide { get; init; }

    /// <summary>Relative RCS seen from the rear (180° off the nose). 0 = not set (use <see cref="Rcs"/>).</summary>
    public double RcsRear { get; init; }

    /// <summary>
    /// The RCS for a given aspect angle (rad, 0 = dead ahead, +/-π = dead astern): linear
    /// interpolation between the front (0°), side (90°), and rear (180°) anchors. A radar
    /// sees a stealth airframe very differently nose-on than broadside, and the 1/4-power
    /// range law turns that RCS contrast into a detection-range contrast (T2.3). When no
    /// aspect values are set (all zero) the nominal scalar <see cref="Rcs"/> is returned
    /// for every aspect. The result is clamped to >= 0 so invalid data cannot make the
    /// 1/4-power range scale NaN.
    /// </summary>
    public double RcsAt(double aspect)
    {
        if (RcsFront <= 0 && RcsSide <= 0 && RcsRear <= 0)
            return Math.Max(0, Rcs);

        var theta = Math.Abs(MathUtil.WrapAngle(aspect)); // 0..π
        var halfPi = Math.PI / 2;
        var t = theta < halfPi ? theta / halfPi : (theta - halfPi) / halfPi;
        var r = theta < halfPi
            ? RcsFront + (RcsSide - RcsFront) * t
            : RcsSide + (RcsRear - RcsSide) * t;
        return Math.Max(0, r);
    }

    /// <summary>Effective range of the ECM jammer in m (the envelope within which it transmits). 0 = no jammer fitted.</summary>
    public double JammerRange { get; init; } = 0;

    /// <summary>
    /// Radiated power of the ECM jammer in watts (T3.2(a)). 0 = no jammer fitted. The
    /// power sets how hard the jammer loads the enemy radar - see
    /// <see cref="EW.JammingPhysics"/> for the burn-through range and quality factor it
    /// produces; <see cref="JammerRange"/> is the envelope within which it transmits.
    /// </summary>
    public double JammerPower { get; init; } = 0;

    /// <summary>
    /// Whether this airframe has a tactical data link (shares its sensor picture with
    /// the whole faction). Modern networked fighters do; older types do not.
    /// </summary>
    public bool HasDataLink { get; init; } = false;

    /// <summary>
    /// Whether this airframe is a true-stealth design (T2.4b). A stealth airframe flies
    /// under emission control: its pilot keeps the radar off (silent running) except
    /// while actually attacking, so it is absent from the enemy's RWR picture until it
    /// commits - see <see cref="Aircraft.RadarOn"/> for the runtime state and
    /// <c>AI.Pilot.Update</c> for the discipline. Non-stealth airframes keep their radar
    /// on at all times (the flag is a no-op for them). This is the emission-control
    /// behaviour, distinct from the RCS values, which govern how hard the airframe is to
    /// *see* when something does emit at it.
    /// </summary>
    public bool Stealth { get; init; } = false;

    /// <summary>
    /// Whether this airframe carries a working IFF transponder (I3). Modern military
    /// airframes do; the equipment side of identification is distinct from the runtime
    /// <see cref="Aircraft.IffOn"/> state (whether the transponder is answering right now).
    /// An airframe without IFF can never be confirmed friendly - its own coalition sees it
    /// as <see cref="Sensors.Identification.Unknown"/> - but classification still governs: a
    /// civilian is <see cref="Sensors.Identification.Neutral"/> regardless. Defaults to true
    /// (equipped), so every existing military airframe is unchanged; a civilian type turns it
    /// off in its JSON.
    /// </summary>
    public bool HasIff { get; init; } = true;

    /// <summary>
    /// The operational role (K1): <see cref="AirframeRole.Fighter"/> is the default and
    /// the pre-K1 behavior - a fighter/attack airframe that searches, engages, and RTBs
    /// as before. <see cref="AirframeRole.Aew"/> and <see cref="AirframeRole.Tanker"/>
    /// are the support roles: their pilots take no targets (the AI's acquisition
    /// discipline gate), and a tanker's fuel offloads to receivers inside the
    /// refueling envelope (the refueling step). Declared in the airframe's JSON as
    /// <c>"role"</c>; absent = <see cref="AirframeRole.Fighter"/>, so every airframe
    /// that existed before K1 is unchanged.
    /// </summary>
    public AirframeRole Role { get; init; } = AirframeRole.Fighter;

    // --- Default weapons (the airframe's standard load) -------------------------
    //
    // These are the weapons an aircraft of this type fields by default. A scenario may
    // override them per squadron (SquadronSpec.Loadout), but when it doesn't, each
    // aircraft carries its airframe's profile - so an F-35 (IR + ARH, no SARH) fights
    // differently from an F-15 (ARH + SARH, no IR). Guns default to 0 (a weaponless
    // airframe); countermeasures default to 200 each, matching Loadout. The missiles are
    // named (not typed) so the airframe's JSON can reference any missile in the battle's
    // catalog - a new missile is a JSON file, and an airframe that wants it just names it.

    /// <summary>Default gun rounds carried (the airframe's standard cannon load).</summary>
    public int GunAmmo { get; init; }

    // --- Gun specification (T4.2b) -------------------------------------------------
    //
    // The airframe's cannon, as published: a mixed installation (a Spitfire's four .303s
    // plus two .50s) is represented by a single <i>representative</i> round - one whose
    // energy reproduces the installation's published per-pass energy - fired at the
    // installation's total cyclic rate. All four fields are all-or-nothing (the loader
    // rejects a partial spec): zero everywhere means the airframe has no gun spec and
    // fights with the generic gun (see <see cref="GunPhysics"/>).

    /// <summary>
    /// Gun caliber in mm - the largest caliber in the installation (a descriptor: the
    /// damage comes from the round's energy, not its size). 0 = no gun spec.
    /// </summary>
    public double GunCaliber { get; init; }

    /// <summary>
    /// The gun's cyclic rate in rounds per minute (all barrels combined). 0 = no gun
    /// spec (the generic gun's 1200 rpm = 20 rounds/s).
    /// </summary>
    public double RoundsPerMinute { get; init; }

    /// <summary>
    /// Muzzle velocity in m/s of the representative round. 0 = no gun spec
    /// (the generic gun's 1000 m/s).
    /// </summary>
    public double MuzzleVelocity { get; init; }

    /// <summary>
    /// Mass in kg of the representative round. 0 = no gun spec (the generic
    /// gun's .303-equivalent round).
    /// </summary>
    public double BurstMass { get; init; }

    /// <summary>Where the gun is mounted (a wing mount scatters wider; nose is the default).</summary>
    public GunMounting GunMounting { get; init; } = GunMounting.Nose;

    /// <summary>Whether the airframe declares a real gun spec (any of the four gun fields set).</summary>
    public bool HasGunSpec => RoundsPerMinute > 0;

    /// <summary>
    /// The gun's cyclic rate in rounds/s - the spec's rate, or the generic gun's 20.
    /// </summary>
    public double GunRatePerSecond =>
        HasGunSpec ? RoundsPerMinute / 60.0 : GunPhysics.GenericRatePerSecond;

    /// <summary>
    /// The round's muzzle velocity in m/s - the spec's, or the generic gun's 1000.
    /// </summary>
    public double EffectiveMuzzleVelocity =>
        HasGunSpec ? MuzzleVelocity : GunPhysics.GenericMuzzleVelocity;

    /// <summary>
    /// Damage per direct hit (T4.2b): the reference round's 0.02, scaled by the round's
    /// kinetic energy (1/2*mass*v^2) - a 20 mm round (~17x the .303's energy) does ~17x
    /// the damage. A spec-less (generic) gun deals exactly the reference 0.02.
    /// </summary>
    public double RoundDamage => HasGunSpec
        ? GunPhysics.RoundDamageFromEnergy(0.5 * BurstMass * EffectiveMuzzleVelocity * EffectiveMuzzleVelocity)
        : GunPhysics.GenericDamage;

    /// <summary>
    /// The sight-error coefficient (fraction of range at full inaccuracy, T4.2b): the base
    /// 0.15, scaled by the round's time of flight (a slower round lets the target move
    /// off the aim point more: √(1000/v)) and by the mounting (a wing mount scatters
    /// 25% wider). A spec-less (generic) gun is exactly the legacy 0.15. The lead-error
    /// term (W5 - the target's maneuvering during the round's flight time) is added on
    /// top by <see cref="Weapons.GunPhysics.AimError"/>; this coefficient stays the
    /// gun's own sight cone.
    /// </summary>
    public double DispersionFactor =>
        GunPhysics.BaseDispersion
        * Math.Sqrt(GunPhysics.GenericMuzzleVelocity / EffectiveMuzzleVelocity)
        * (GunMounting == GunMounting.Wing ? GunPhysics.WingDispersionFactor : 1.0);

    /// <summary>
    /// The missiles this airframe carries by default, as name references (resolved against
    /// the battle's <see cref="MissileCatalog"/> by <see cref="CreateLoadout"/>).
    /// </summary>
    public List<MissileLoadSpec> Missiles { get; init; } = new();

    /// <summary>Default flares carried (counter IR missiles).</summary>
    public int Flares { get; init; } = 200;

    /// <summary>Default chaff carried (counter radar missiles).</summary>
    public int Chaff { get; init; } = 200;

    /// <summary>
    /// Build a fresh <see cref="Loadout"/> from this airframe's default weapons, resolving
    /// each named missile against <paramref name="catalog"/>. A name that is not in the
    /// catalog is skipped (the airframe simply does not carry that missile). This is what
    /// lets each type field its own realistic load instead of every aircraft sharing one.
    /// </summary>
    public Loadout CreateLoadout(MissileCatalog catalog)
    {
        var loadout = new Loadout(GunAmmo, Flares, Chaff);
        foreach (var spec in Missiles)
        {
            var type = catalog.Find(spec.Name);
            if (type != null)
                loadout.Missiles.Add(new MissileLoad { Type = type, Count = spec.Count });
        }
        return loadout;
    }
}
