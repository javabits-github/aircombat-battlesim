using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Entities;
using AirCombat.Core.Vectors;
using AirCombat.Core.Sensors;

namespace AirCombat.Core.Air;

/// <summary>The two opposing sides. A pilot only ever sees and fights the other faction.</summary>
public enum Faction
{
    /// <summary>The blue side (the player's / first faction).</summary>
    Blue,
    /// <summary>The red side (the adversary).</summary>
    Red,
}

/// <summary>
/// What kind of entity this is, independent of which coalition it flies for (I3). A
/// <see cref="Military"/> airframe is a combatant; a <see cref="Civilian"/> one is
/// non-combatant traffic (airliner, patrol, private) that the rules of engagement are
/// meant to protect. Faction answers <i>whose</i> side an entity is on; classification
/// answers <i>what</i> it is. Defaults to <see cref="Military"/>, so every existing
/// entity is unchanged.
/// </summary>
public enum Classification
{
    /// <summary>A combatant (a military airframe - the default).</summary>
    Military,
    /// <summary>Non-combatant traffic (a civilian airframe).</summary>
    Civilian,
}

/// <summary>
/// A single aircraft: kinematic state + performance + damage.
/// The pilot (AI) writes the control commands each tick; the flight model integrates them.
/// Implements <see cref="IEntity"/> so it is a first-class dynamic object.
/// </summary>
public sealed class Aircraft : IEntity
{
    /// <summary>Unique entity id (assigned by the simulation).</summary>
    public int Id { get; }
    /// <summary>Radio callsign - the aircraft's display name.</summary>
    public required string Callsign { get; init; }
    /// <summary>Which side this aircraft fights for.</summary>
    public required Faction Faction { get; init; }
    /// <summary>
    /// What kind of entity this is (I3): a combatant or civilian traffic. Defaults to
    /// <see cref="Classification.Military"/>, so every existing aircraft is unchanged; a
    /// civilian scenario spawns aircraft with <see cref="Classification.Civilian"/>.
    /// </summary>
    public Classification Classification { get; init; } = Classification.Military;
    /// <summary>
    /// Whether this aircraft's IFF transponder is answering (I3). When on, an interrogating
    /// observer identifies a same-coalition aircraft as <see cref="Sensors.Identification.Friendly"/>
    /// rather than unknown; when off (silent running, a failure, or no transponder) the
    /// observer cannot confirm it is friendly and the contact stays unidentified. Runtime
    /// state - a pilot (or a scenario) can switch it off. Defaults on; the equipment side
    /// (whether the airframe <i>has</i> IFF) is <see cref="AircraftModel.HasIff"/>.
    /// </summary>
    public bool IffOn { get; set; } = true;
    /// <summary>The static performance definition of this airframe.</summary>
    public required AircraftModel Model { get; init; }
    /// <summary>The current weapons/countermeasure inventory (mutated as it is spent).</summary>
    public required Loadout Loadout { get; init; }

    /// <summary>World position (meters; Z = altitude).</summary>
    public Vec3 Pos { get; set; }
    /// <summary>Position at the start of the last physics step (for swept-path tests).</summary>
    public Vec3 PrevPos { get; set; }
    /// <summary>Heading at the start of the last physics step, for the swept airframe envelope.</summary>
    public double PrevHeading { get; set; }
    /// <summary>Pitch at the start of the last physics step, for the swept airframe envelope.</summary>
    public double PrevPitch { get; set; }
    /// <summary>Total roll at the start of the last physics step, for the swept airframe envelope.</summary>
    public double PrevRoll { get; set; }
    /// <summary>Whether the flight model captured the complete previous state. Synthetic/directly
    /// stepped and landed aircraft use the current position and attitude at both ends.</summary>
    public bool PrevStateValid { get; set; }
    /// <summary>Heading (rad, 0 = north, increasing clockwise).</summary>
    public double Heading { get; set; }
    /// <summary>Horizontal speed (m/s).</summary>
    public double Speed { get; set; }
    /// <summary>Climb rate (m/s; negative = descending).</summary>
    public double ClimbRate { get; set; }
    /// <summary>Coordinated-turn bank (rad, + = right wing down); drives the yaw.</summary>
    public double Bank { get; set; }
    /// <summary>
    /// The maneuver roll attitude (rad, 0 = wings level, +/-π = inverted), integrated by the
    /// flight model from the pilot's <c>RollCommand</c>. This is the rotation around the
    /// longitudinal axis used by roll-based combat maneuvers (barrel rolls, splits,
    /// immelmanns); it is distinct from <see cref="Bank"/> (the sustained coordinated-turn
    /// bank that drives the yaw). See <see cref="FlightModel.Step"/>.
    /// </summary>
    public double RollAttitude { get; set; }
    /// <summary>
    /// Unwrapped cumulative roll (rad, signed) integrated alongside <see cref="RollAttitude"/>.
    /// <see cref="RollAttitude"/> is wrapped to (-π, π], so a complete 360° roll returns to 0;
    /// this accumulator lets roll-based maneuvers detect that a full turn has actually been
    /// flown. Deterministic flight-model state; it does not feed any physics.
    /// </summary>
    public double RollAccum { get; set; }
    /// <summary>Throttle setting 0..1 (set by the pilot each tick).</summary>
    public double Throttle { get; set; } = 0.8;
    /// <summary>Whether the afterburner is lit (set by the pilot each tick).</summary>
    public bool Afterburner { get; set; }
    /// <summary>Fuel remaining (kg).</summary>
    public double Fuel { get; set; }

    /// <summary>
    /// Current mass (kg) - <b>state, not a constant</b> (G3 - mass as state): the model's
    /// baseline mass (full fuel, default loadout) minus the fuel burned and the stores
    /// spent since takeoff. At t = 0 it equals <see cref="AircraftModel.Mass"/> exactly
    /// (the physics calibration is anchored there); as fuel burns the airframe gets
    /// lighter and turns measurably better - the acceptance effect of G3 (a bingo-fuel
    /// jet out-turns the same jet at full fuel). The sim never refuels and fuel never
    /// exceeds capacity, so mass only ever falls. Stores that leave the rails shed their
    /// weight the moment they are spent (<see cref="Loadout.SpentStoreMass"/>); gun ammo
    /// and countermeasures stay in the baseline (rounds are a few kg, and countermeasures
    /// are not spent at runtime). A squadron loadout heavier than the airframe default is
    /// the one way spent mass could exceed the stores baked into the baseline - no
    /// scenario fields one today, and the baseline keeps it honest.
    /// </summary>
    public double Mass => Model.Mass - (Model.FuelCapacity - Fuel) - Loadout.SpentStoreMass;

    /// <summary>
    /// Fuel flow (kg/s) at the reference condition the airframe's <see cref="AircraftModel.Tsfc"/>
    /// is calibrated on - full throttle at military power, sea level (props: full shaft
    /// power). The pilot's time-to-home estimate (<c>Pilot.BingoFuel</c>) uses it in place
    /// of the old flat <c>fuelBurn</c> rate: the same conservative reference (the live burn
    /// is lower at cruise throttle and altitude), now expressed through the thrust the
    /// engine actually produces.
    /// </summary>
    public double MilitaryFuelFlow => Model.Propeller
        ? Model.Tsfc * Model.PropPower / 3600.0
        : Model.Tsfc * Model.MilitaryThrust / (FlightModel.G * 3600.0);
    /// <summary>Structural integrity 1..0 (1 = pristine, 0 = destroyed).</summary>
    public double Integrity { get; set; } = 1.0;
    /// <summary>
    /// The subsystems' health (I1 - subsystem damage): engine, radar, flight controls,
    /// pilot, each 0..1. A damaging hit rolls a location and the struck subsystem takes
    /// the damage on top of the structural channel - the two fail on their own scales
    /// (the airframe at <see cref="Integrity"/> &lt;= 0, a subsystem at its own &lt;= 0, where
    /// its mission effect fires). Zeroed with the airframe on destruction.
    /// </summary>
    public AircraftSubsystems Subsystems { get; set; } = new();
    /// <summary>Whether the aircraft is still flying (false once destroyed or crashed).</summary>
    public bool Alive { get; set; } = true;
    /// <summary>
    /// Whether the aircraft is in a controlled landing flare-down (the final approach to
    /// its base). Set by the pilot during <c>Rtb</c>. While landing, the terrain-avoidance
    /// pull-up is suppressed (the jet is deliberately descending to the ground) and a
    /// touchdown retires the jet as <see cref="Landed"/> (safe) rather than a crash.
    /// </summary>
    public bool Landing { get; set; }
    /// <summary>
    /// Whether the aircraft has landed (returned to base and retired). A landed jet is
    /// still <see cref="Alive"/> (it is not a loss) but is no longer flying: the flight
    /// model skips it and the pilot no longer issues orders. This is the safe outcome of
    /// a successful <c>Rtb</c> - the jet made it home instead of crashing into the
    /// sea-level base (the dominant cause of death in large battles).
    /// </summary>
    public bool Landed { get; set; }
    /// <summary>Whether the engine is running (cut when fuel is exhausted).</summary>
    public bool EngineOn { get; set; } = true;

    /// <summary>Pilot skill 0..1: affects reaction time, aim accuracy, evasion, countermeasures.</summary>
    public double Skill { get; set; } = 0.5;

    /// <summary>Contacts from this aircraft's own sensors (before data-link sharing).</summary>
    public List<Sensors.Contact> OwnContacts { get; set; } = new();

    /// <summary>
    /// The full sensor picture the pilot acts on: own contacts plus any shared via
    /// data link from allies.
    /// </summary>
    public List<Sensors.Contact> Contacts { get; set; } = new();

    /// <summary>
    /// Ground emitters (radiating ground stations: SAM sites, fire-control and early-warning
    /// radars) the aircraft's own radar detects (T3.2(c), SEAD). Kept <i>separate</i> from
    /// <see cref="OwnContacts"/>/<see cref="Contacts"/> on purpose: those hold aircraft and
    /// feed the air-to-air logic (target acquisition, weapon selection, data-link sharing),
    /// which must not see ground units. Only the SEAD trigger reads this list. A detected
    /// ground unit is stationary and fixed, so its contact holds the true position (no
    /// sensor-noise draw - the detection is a pure function of geometry, keeping the battle
    /// deterministic).
    /// </summary>
    public List<Sensors.Contact> GroundContacts { get; set; } = new();

    /// <summary>
    /// Surface ships the aircraft's own radar detects (I2 - the naval-strike picture).
    /// Kept <i>separate</i> from <see cref="OwnContacts"/>/<see cref="Contacts"/> on the
    /// same principle as <see cref="GroundContacts"/>: ships are not aircraft, so they
    /// never feed the air-to-air logic or the data link - only the anti-ship side action
    /// reads this list. The detection is a pure function of geometry (range + LOS; no
    /// sensor-noise draw), so it keeps the battle deterministic - the SEAD loop's
    /// template. Unlike a ground emitter, a ship needs no radar of its own to be seen:
    /// the return is off the <i>hull</i> (its radar cross-section, clutter-scaled by
    /// <see cref="Tuning.Naval.SurfaceRcsFactor"/>), so a dark ship is still detectable.
    /// The ship moves, so the contact carries its exact velocity (no noise draw).
    /// </summary>
    public List<Sensors.Contact> SeaContacts { get; set; } = new();

    /// <summary>
    /// The ids of enemy aircraft that have a live long-range (radar-guided, air-launched)
    /// missile this aircraft launched at. Rebuilt every tick by the data link from the live
    /// missile list, so it can never drift out of sync with the world. A target leaves the
    /// set the moment its missile resolves (hit, miss, or expired) - which is what lets a
    /// pilot re-engage a target it failed to kill.
    /// </summary>
    public HashSet<int> EngagedTargets { get; set; } = new();

    /// <summary>
    /// The faction-wide set of engaged targets shared over the data link: the union of
    /// every allied data-linked airframe's <see cref="EngagedTargets"/>. This is the
    /// "networked fire control" effect - one plane's long-range shot is known to the whole
    /// squadron, so they don't pile redundant missiles onto a target that is already
    /// engaged. An airframe without a data link gets its own <see cref="EngagedTargets"/>
    /// here (it only knows its own shots, so it is never blocked by a mate).
    /// </summary>
    public HashSet<int> AlliedEngagedTargets { get; set; } = new();

    /// <summary>Altitude above the origin (meters) - the Z component of <see cref="Pos"/>.</summary>
    public double Altitude => Pos.Z;

    /// <summary>Total airspeed (horizontal + vertical), m/s.</summary>
    public double Airspeed => Math.Sqrt(Speed * Speed + ClimbRate * ClimbRate);

    /// <summary>Current load factor derived from bank, in g.</summary>
    public double LoadFactor => 1.0 / Math.Cos(Bank);

    // --- IEntity: the unified dynamic-object view -------------------------------

    /// <summary>Always <see cref="EntityKind.Aircraft"/>.</summary>
    public EntityKind Kind => EntityKind.Aircraft;

    /// <summary>The airframe name (e.g. "Fencer") is the entity's name; the radio callsign is <see cref="Callsign"/>.</summary>
    public string Name => Model.Name;

    /// <summary>
    /// Velocity vector (m/s): horizontal from heading/speed + vertical from climb.
    /// This is <b>air-relative</b> (no wind): the flight model integrates wind into
    /// <see cref="Pos"/> separately, so the ground-relative velocity is this plus the
    /// wind vector. The TacView exporter reports this air-relative velocity (L19).
    /// </summary>
    public Vec3 Velocity => Vec3.FromHeading(Heading) * Speed + new Vec3(0, 0, ClimbRate);

    /// <summary>
    /// Roll - the total roll attitude (rad, + = right wing down): the coordinated-turn
    /// <see cref="Bank"/> plus the maneuver <see cref="RollAttitude"/>, wrapped to (-π, π].
    /// With no maneuver roll (the common case) this is just the bank, as before.
    /// </summary>
    public double Roll => MathUtil.WrapAngle(Bank + RollAttitude);

    /// <summary>Pitch (rad, + = nose up), derived from the flight-path angle.</summary>
    public double Pitch => Math.Atan2(ClimbRate, Math.Max(1.0, Speed));

    /// <summary>Yaw - the aircraft's heading (rad, 0 = north, clockwise).</summary>
    public double Yaw => Heading;

    /// <summary>Angle of attack (rad); updated by the flight model each step.</summary>
    public double AngleOfAttack { get; set; }

    /// <summary>State of the aircraft's own radar; updated by the sensor system.</summary>
    public RadarState RadarState { get; set; } = RadarState.Search;

    /// <summary>
    /// Whether the aircraft's radar is transmitting (T2.4b emission control). The pilot
    /// sets it each tick: a stealth airframe (<see cref="AircraftModel.Stealth"/>) flies
    /// silent - radar off - except while in <c>Attack</c>, when it turns the radar on to
    /// get a fire-control fix and launch; a non-stealth airframe keeps it on at all
    /// times. The sensor system, the RWR picture, and the jammer gate read it with a
    /// one-tick lag (the pilots run after them in the tick), the same deliberate-lag
    /// pattern as the jammer read.
    /// </summary>
    public bool RadarOn { get; set; } = true;

    /// <summary>
    /// Whether the aircraft's ECM jammer is transmitting (T3.2(b) jammer scheduling).
    /// The pilot sets it each tick: a jet jams while a radar threat is present (RWR /
    /// ground-RWR alert or an inbound missile) and keeps jamming briefly after the last
    /// alert (a quiet window), then goes dark. Emission discipline applies as for the
    /// radar: a silent stealth jet (radar off) keeps its jammer dark, except when a
    /// missile is inbound (self-protection beats stealth). The EW suite reads it with a
    /// one-tick lag (the pilots run after the suites in the tick), the same deliberate-
    /// lag pattern as <see cref="RadarOn"/>. Default off: a jammer transmits only when
    /// the pilot turns it on.
    /// </summary>
    public bool JammerOn { get; set; } = false;

    /// <summary>Create an aircraft with the given id. The <c>required</c> properties are set in the object initializer.</summary>
    public Aircraft(int id) => Id = id;
    // Note: Fuel is set in the object initializer (Model is a required init property,
    // assigned after the ctor body runs, so it cannot be read here).

    /// <summary>
    /// The airframe's damage-limited maneuvering authority (0..1): the structural
    /// channel (<see cref="Integrity"/>, the 0.45-floor ramp it has always carried)
    /// times the flight-controls channel (I1 - damaged control runs / hydraulics cost
    /// authority on the same 0.5-floor ramp as the sensor suite; lost controls crash the
    /// jet outright, so the floor is all a wounded-control jet ever sees). 1.0 for an
    /// undamaged airframe. Shared by <see cref="EffectiveMaxG"/> (the limit load), the
    /// hard-G transient ceiling (<see cref="HardMaxG"/>), and the flight model's roll /
    /// bank-response limits so structural and control damage degrade the whole maneuver
    /// envelope, not just the sustained G limit.
    /// </summary>
    public double DamageManeuverFactor =>
        (0.45 + 0.55 * Integrity) * (0.5 + 0.5 * Math.Max(0.0, Subsystems.FlightControls));

    /// <summary>
    /// Effective max G after damage: the structural and controls damage factor times the
    /// airframe's design limit (<see cref="AircraftModel.MaxG"/>). 1.0 x 1.0 = unchanged
    /// for an undamaged one.
    /// </summary>
    public double EffectiveMaxG =>
        Model.MaxG * DamageManeuverFactor;

    /// <summary>
    /// The hard (transient) G ceiling after damage: the airframe's pristine hard ceiling
    /// (<c>min(MaxG x 1.8, 13)</c>, the shared <c>DefenderProfile</c> skeleton) scaled by
    /// the damage factor <i>squared</i> - structural/control damage erodes both the limit
    /// load and the transient margin above it (an intact airframe's 1.8x buffer assumes
    /// intact structure; a badly damaged one no longer has that reserve). The old
    /// <c>min(EffectiveMaxG x 1.8, 13)</c> let a 20%-integrity jet still pull ~9 g (the
    /// factor cancelled against the fixed 13 g cap), so damaged jets kept evading missiles
    /// like pristine ones. Floors at 1 g (level flight remains possible; a wrecked airframe
    /// simply cannot maneuver). Matches <see cref="FlightModel.Step"/>'s bank law.
    /// </summary>
    public double HardMaxG =>
        Math.Max(1.0,
            Math.Min(Model.MaxG * DefenderProfile.HardGFactor, DefenderProfile.StructuralGCap)
            * DamageManeuverFactor * DamageManeuverFactor);

    /// <summary>
    /// Effective sensor-suite reach after damage (T4.3c): a wounded airframe's radar,
    /// IRST, and IR seeker lose reach - the suite keeps at least half of it (a linear
    /// damage ramp with a 0.5 floor, the same doctrine as <see cref="EffectiveMaxG"/>:
    /// systems degrade with integrity, never below a floor while the jet flies). Visual
    /// range is the pilot's eyes and is not damageable. The fire gate's sensor-range term
    /// (the pilot's <c>InEnvelope</c>) reads the same factor, so the decision and the
    /// gate agree (the T4.3(b) agreement rule). Representative doctrine coefficients, no
    /// published anchor (the representative-data convention).
    /// </summary>
    public double EffectiveSensorFactor => 0.5 + 0.5 * Integrity;

    /// <summary>
    /// Effective gun rate of fire after damage (T4.3c): a damaged gun mount jams - the
    /// cyclic rate falls with integrity on the same 0.5-floor ramp as the sensor suite.
    /// The gun never stops firing entirely short of death (the jet is destroyed at
    /// Integrity &lt;= 0), so the floor only ever binds wounded jets.
    /// </summary>
    public double EffectiveGunRate => Model.GunRatePerSecond * (0.5 + 0.5 * Integrity);

    /// <summary>
    /// Whether the missile launch/arming systems still work (T4.3c): a jet hit by a
    /// missile (fuze damage 0.5-0.9) that survives takes the launch bar and arming wiring
    /// with it - below half integrity the air-to-air missiles cannot be fired at all (the
    /// gun still does, at a degraded rate). A jet hit that hard also aborts its mission
    /// (the pilot's abort threshold, <c>Pilot.AbortIntegrity</c>, sits below this one, so
    /// the two lines agree: a glancing missile hit strips the missiles but leaves the jet
    /// fighting with its gun; a heavier hit ends the sortie). Binary, like the real
    /// systems: the launch controls either work or they do not. Representative doctrine
    /// value, no published anchor.
    /// </summary>
    public bool MissilesServiceable => Integrity >= 0.5;

    /// <summary>
    /// Whether the radar still works (I1 - subsystem damage): binary, like the real
    /// systems - a wounded radar degrades its reach (<see cref="EffectiveRadarFactor"/>)
    /// but a <b>lost</b> one is dark: the jet transmits nothing, fires no radar-guided
    /// weapon, and a SARH missile already in flight loses its illumination. The fire
    /// gate (<c>MissileEmployment</c>) and the pilot's envelope carry the same check
    /// (the decision/gate agreement rule, as <see cref="MissilesServiceable"/>).
    /// </summary>
    public bool RadarServiceable => Subsystems.Radar > 0;

    /// <summary>
    /// Effective radar detection reach after subsystem damage (I1): the same 0.5-floor
    /// ramp as <see cref="EffectiveSensorFactor"/> (which carries the structural channel
    /// over the whole suite), times this radar-only term - a wounded radar sees less, a
    /// lost one is dark (0). The air sensors' radar range and the SEAD ground picture
    /// read it; the IR seeker and IRST do not (they are not radars).
    /// </summary>
    public double EffectiveRadarFactor =>
        Subsystems.Radar <= 0 ? 0.0 : 0.5 + 0.5 * Subsystems.Radar;

    /// <summary>
    /// The turn-limit inputs at the current state (T4.2c): dynamic pressure, available
    /// thrust, and parasitic drag at the standard-atmosphere density (the weather's
    /// sea-level variation is a second-order effect, as in <see cref="CornerSpeed"/>).
    /// Shared by the pilot-facing turn rates below - and by <see cref="FlightModel.Step"/>'s
    /// bank law, which uses the weather-adjusted density of the live state.
    /// </summary>
    private (double q, double thrust, double drag0) TurnInputs()
    {
        var v = Math.Max(1.0, Airspeed);
        var rho = FlightModel.AirDensity(Altitude);
        var q = 0.5 * rho * v * v;
        var mach = v / FlightModel.SpeedOfSound(Altitude);
        var thrust = EngineOn ? EffectiveThrust(Afterburner, rho / FlightModel.SeaLevelDensity, v) : 0;
        var drag0 = FlightModel.ParasiticDrag(Model, q, Integrity, mach, Loadout.StoreDragArea);
        return (q, thrust, drag0);
    }

    /// <summary>
    /// Maximum <b>sustained</b> turn rate (rad/s) at the current airspeed and altitude:
    /// the yaw rate while holding the sustained bank - the G-limited bank further limited
    /// by what level flight can hold here (T4.2c): thin air raises the induced cost of a
    /// given bank while thrust falls off, so the rate falls with altitude. Free except
    /// for the induced-drag energy bleed of holding the turn.
    /// </summary>
    public double SustainedTurnRate
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var (q, thrust, drag0) = TurnInputs();
            var maxBank = Math.Acos(1.0 / Math.Max(1.01, FlightModel.SustainedLoadFactor(this, q, thrust, drag0)));
            return FlightModel.G * Math.Tan(maxBank) / v;
        }
    }

    /// <summary>Sustained turn radius (m) at the current airspeed and altitude: v^2 / (g*tan(bank)).</summary>
    public double SustainedTurnRadius
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var (q, thrust, drag0) = TurnInputs();
            var maxBank = Math.Acos(1.0 / Math.Max(1.01, FlightModel.SustainedLoadFactor(this, q, thrust, drag0)));
            return v * v / (FlightModel.G * Math.Tan(maxBank));
        }
    }

    /// <summary>
    /// Maximum <b>instantaneous</b> turn rate (rad/s): a transient bank beyond the
    /// sustained limit, bought with excess energy - capped at the hard G-limit and the
    /// wing's lift capacity (the AoA limit, T4.2c): below the corner speed for that
    /// load the wing cannot hold it. Faster than the sustained rate but bleeds speed and
    /// altitude hard (see <see cref="FlightModel.Step"/>). It uses the live
    /// <see cref="HardMaxG"/> limit (the pristine hard ceiling eroded by damage) through
    /// the shared <see cref="DefenderProfile.HardBank"/> skeleton, so the pilot's F-pole
    /// decision reads the same limit the flight model enforces.
    /// </summary>
    public double InstantaneousTurnRate
    {
        get
        {
            var (q, _, _) = TurnInputs();
            var liftCap = FlightModel.LiftLimit(Model, q, Mass);
            // The live hard-G limit is <see cref="HardMaxG"/>: the pristine ceiling scaled
            // by the squared damage factor (the same bank law <see cref="FlightModel.Step"/>
            // resolves), capped by the wing's lift capacity.
            var load = Math.Min(HardMaxG, liftCap);
            return FlightModel.G * Math.Tan(DefenderProfile.HardBank(load)) / Math.Max(1.0, Airspeed);
        }
    }

    /// <summary>Instantaneous turn radius (m) at the current airspeed and altitude.</summary>
    public double InstantaneousTurnRadius
    {
        get
        {
            var v = Math.Max(1.0, Airspeed);
            var (q, _, _) = TurnInputs();
            var liftCap = FlightModel.LiftLimit(Model, q, Mass);
            var load = Math.Min(HardMaxG, liftCap);
            return v * v / (FlightModel.G * Math.Tan(DefenderProfile.HardBank(load)));
        }
    }

    /// <summary>
    /// Corner speed (m/s) at the current altitude: the airspeed at which the aircraft can
    /// pull its full (damage-adjusted) max G without stalling - the speed at which the
    /// lift required for a max-G turn equals the wing's maximum lift coefficient. Above
    /// this speed a max-G turn is limited by energy (induced drag bleeds it); below it,
    /// the wing cannot hold the load factor and the turn stalls out. This is the energy
    /// threshold for the BFM logic (T2.5): a jet flying above its corner speed has excess
    /// energy to spend on turns and yo-yos; one at or below it must manage its energy
    /// before it can turn hard. Uses the standard-atmosphere density at the current
    /// altitude (the weather's sea-level density variation is a second-order effect on
    /// this threshold).
    /// </summary>
    public double CornerSpeed
    {
        get
        {
            var m = Model;
            // The saturated lift curve (as in FlightModel.Step: the induced-drag term is
            // capped at ClAlpha*StallAoA) is the wing's maximum lift coefficient.
            var clMax = FlightModel.ClMax(m);
            var rho = FlightModel.AirDensity(Altitude);
            // Lift for a max-G turn: q*S*clMax = m*g*nMax -> solve for q, then v. The mass
            // is the live state (G3): a jet that has burned fuel has a lower corner speed -
            // the wing holds the same G at a slower speed.
            var qCorner = Mass * FlightModel.G * EffectiveMaxG / (clMax * m.WingArea);
            return Math.Sqrt(Math.Max(0.0, 2.0 * qCorner / rho));
        }
    }

    /// <summary>
    /// Effective thrust after damage. <paramref name="densityRatio"/> is the local air
    /// density relative to standard sea level (weather/altitude already folded in) and
    /// <paramref name="speed"/> the current airspeed (m/s).
    ///
    /// <para>Jets: constant-N thrust (afterburner swaps to the max figure) with the
    /// √(ρ/ρ_0) turbine falloff. Propeller aircraft (T4.2a): the constant-power branch -
    /// <see cref="PropThrust"/> - the afterburner flag is inert for them (a supercharged
    /// engine has no afterburner; the data keeps maxThrust = militaryThrust).</para>
    ///
    /// <para>Two damage channels multiply in (I1 keeps them separate on purpose): the
    /// <b>structural</b> one - <c>0.35 + 0.65 x Integrity</c>, the airframe's damage ramp
    /// (an intact jet is unaffected) - and the <b>engine</b> one - the engine subsystem's
    /// health, <i>pure proportionally</i> (an engine is the most damage-sensitive system
    /// on the jet: a 50%-damaged engine makes half the thrust, and a lost one makes
    /// none - the jet glides, and the pilot's engine-loss response decides glide-home
    /// vs eject). The fuel burn rides the live thrust, so a wounded engine also sips
    /// less - the G3 TSFC model needs no change.</para>
    /// </summary>
    public double EffectiveThrust(bool afterburner, double densityRatio, double speed)
        => FullPowerThrust(afterburner, densityRatio, speed) * Throttle;

    /// <summary>
    /// Thrust at full power - the military (or afterburner) rating at this density,
    /// with the structural-damage and engine-health factors - with the live throttle
    /// excluded. This is the <i>available</i> side of the sustained-turn inverse
    /// (<see cref="FlightModel.ThrottleForSustainedTurn"/>): dividing the required
    /// thrust by a throttle-scaled available is self-referential - the returned floor
    /// ratchets (a low current throttle inflates the floor, the floor pins the
    /// throttle, and the aircraft never decelerates). <see cref="EffectiveThrust"/>
    /// is this times the live throttle.
    /// </summary>
    public double FullPowerThrust(bool afterburner, double densityRatio, double speed)
    {
        var damageFactor = 0.35 + 0.65 * Integrity;
        var engineFactor = Math.Max(0.0, Subsystems.Engine);
        if (Model.Propeller)
            return PropThrustFullPower(damageFactor * engineFactor, speed);
        var baseThrust = afterburner ? Model.MaxThrust : Model.MilitaryThrust;
        var densityFactor = Math.Sqrt(Math.Max(0.0, densityRatio));
        return baseThrust * densityFactor * damageFactor * engineFactor;
    }

    /// <summary>
    /// Propeller thrust (T4.2a): constant power - T = P*η/v - capped at the peak
    /// (static) thrust. A supercharged piston engine holds its shaft power with altitude
    /// (no density falloff, unlike the turbine's √ρ), and the P/v relation is
    /// density-independent: a propeller trades thrust for speed. The cap binds below the
    /// design speed (MaxSpeed), where the 1/v curve would otherwise diverge; above it,
    /// thrust falls as 1/v and the top speed emerges from thrust = drag.
    /// </summary>
    public double PropThrust(double damageFactor, double speed)
        => PropThrustFullPower(damageFactor, speed) * Throttle;

    /// <summary>The constant-power prop curve at full throttle - the same cap and
    /// 1/v trade as <see cref="PropThrust"/>, without the live-throttle factor.</summary>
    private double PropThrustFullPower(double damageFactor, double speed)
    {
        var v = Math.Max(1.0, speed);
        var power = Model.PropPower * 1000.0; // kW -> W
        var curve = power * FlightModel.PropellerEfficiency / v;
        return Math.Min(Model.MaxThrust, curve) * damageFactor;
    }

    /// <summary>3D distance (meters) from this aircraft to a world point.</summary>
    public double DistanceTo(Vec3 other) => (Pos - other).Length;

    /// <summary>3D distance (meters) from this aircraft to another aircraft.</summary>
    public double DistanceTo(Aircraft other) => DistanceTo(other.Pos);

    /// <summary>
    /// Angle (rad, -π..π) between our nose and the target as seen from us.
    /// 0 = dead ahead, +/-π = dead behind.
    /// </summary>
    public double AspectTo(Aircraft target) => AspectToPosition(target.Pos);

    /// <summary>
    /// Angle (rad, -π..π) between our nose and a *position* as seen from us.
    /// 0 = dead ahead, +/-π = dead behind. Used to gate aspect-limited sensors (the IR lock)
    /// on an *estimated* position rather than a target's true one (Q4).
    /// </summary>
    public double AspectToPosition(Vec3 pos)
    {
        var toTarget = Vec3.HeadingOf(pos - Pos);
        return MathUtil.WrapAngle(toTarget - Heading);
    }
}
