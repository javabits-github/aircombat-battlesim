using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.AI;

/// <summary>The tactical states of the pilot's state machine.</summary>
public enum PilotState
{
    /// <summary>Flying to the task point.</summary>
    Inbound,
    /// <summary>Searching for / intercepting targets.</summary>
    Engage,
    /// <summary>Weapons free on a target.</summary>
    Attack,
    /// <summary>Missile inbound, breaking hard.</summary>
    Evade,
    /// <summary>Returning to the formation slot.</summary>
    Reform,
    /// <summary>Holding station / following the leader.</summary>
    Loiter,
    /// <summary>Protecting an escorted unit.</summary>
    Escort,
    /// <summary>Returning to base.</summary>
    Rtb,
    /// <summary>The aircraft is destroyed.</summary>
    Dead,
}

/// <summary>
/// An AI pilot. Each aircraft has one. The pilot decides tactics (a state machine) and
/// writes control commands that the flight model resolves against physical limits.
///
/// Crucially, the pilot only knows about the world through its <see cref="Aircraft.Contacts"/>
/// (the sensor picture) — it has no god view. Skill (0..1) shapes reaction time, aim,
/// evasion and countermeasure timing.
/// </summary>
public sealed class Pilot
{
    /// <summary>The aircraft this pilot flies.</summary>
    public required Aircraft Aircraft { get; init; }
    /// <summary>The squadron this pilot belongs to.</summary>
    public required Squadron Squadron { get; init; }

    /// <summary>
    /// The fraction of a missile's launch range at which this pilot will fire (0..1).
    /// 1.0 = fire as soon as the target is in envelope (the full launch range); a lower
    /// value (e.g. 0.9) makes the pilot wait until the target is closer (90% of the launch
    /// range) before firing, trading reach for a better shot. Per-pilot so different pilots
    /// can be more or less aggressive — a leader may fire at the edge of the envelope while
    /// a wingman waits for a closer, higher-probability shot.
    /// </summary>
    public double LaunchRangePct { get; init; } = 1.0;

    /// <summary>
    /// The fraction of the pilot's own radar range at which a long-range (radar-guided)
    /// missile may be launched (0..1). 1.0 = no extra gate (the missile's own launch
    /// range governs); a lower value (e.g. 0.9) makes the pilot wait until the contact is
    /// within 90% of the pilot's own (weather-adjusted) radar range before firing a
    /// radar-guided missile — a target at the edge of the sensor picture is easy to lose,
    /// so the pilot waits for it to be well inside the picture. IR missiles are
    /// unaffected. Per-pilot so different pilots can be more or less conservative.
    /// </summary>
    public double SensorRangePct { get; init; } = 1.0;

    /// <summary>The current tactical state (defaults to Inbound).</summary>
    public PilotState State { get; private set; } = PilotState.Inbound;
    /// <summary>The id of the current target, or null if none.</summary>
    public int? TargetId { get; private set; }
    /// <summary>The point the pilot is flying to (task point, formation slot, or base).</summary>
    public Vec3 TaskPoint { get; set; }
    /// <summary>Time spent in the current state (seconds).</summary>
    public double StateTime { get; private set; }
    /// <summary>The combat maneuver currently being executed (None if none active).</summary>
    public ManeuverKind ActiveManeuver => _maneuver;
    /// <summary>
    /// The reference point (target/threat position) of the active maneuver, or null. Exposed
    /// so a mate can join an element tactic on the same reference (e.g. a free wingman
    /// joining the leader's combat spread or offensive split).
    /// </summary>
    public Vec3? ManeuverReference => _maneuverRef;

    // Control commands consumed by the flight model.
    /// <summary>Desired yaw rate (rad/s, + = right) for this tick.</summary>
    public double TurnCommand { get; private set; }
    /// <summary>Desired climb rate (m/s, + = up) for this tick.</summary>
    public double ClimbCommand { get; private set; }
    /// <summary>
    /// Desired roll rate (rad/s, + = right wing down) for roll-based combat maneuvers
    /// (barrel rolls, splits, immelmanns, lag-displacement rolls). The flight model
    /// integrates this into the aircraft's roll attitude. Zero outside a roll maneuver.
    /// </summary>
    public double RollCommand { get; private set; }
    private double _reaction;
    // The current weather sensor factor (updated each tick from the sim's weather). The
    // pilot's own radar range is Model.RadarRange * this; it is the reference for the
    // sensor-range launch gate (honest sensing: the pilot knows its own radar, not the
    // target's RCS or jamming state). Defaults to 1.0 (clear) so a gate check that runs
    // before the first tick (e.g. during order processing in Build) is still sound.
    private double _sensorFactor = 1.0;

    // Active combat-maneuver execution state (see <see cref="Maneuvers"/>). The pilot
    // selects a maneuver for the current tactical situation, runs it for its duration,
    // then returns to the normal state logic.
    private ManeuverKind _maneuver = ManeuverKind.None;
    private Vec3? _maneuverRef;
    private int _maneuverSide;
    private double _maneuverTime;

    // Radio / communications state (see <see cref="Radio"/>). The pilot reports only what
    // its own sensors + data link show (honest sensing): new contacts from its picture,
    // the MAW's missile type, and its own state transitions. No RNG is used, so the calls
    // are a pure function of the (deterministic) state and never shift the sim's RNG
    // sequence (the battle dynamics are unchanged).
    // The enemy contacts this pilot has already reported. A contact is reported once per
    // appearance: it is "new" while it is in the picture but not yet in this set. (The
    // sensor's coasting window keeps a temporarily-masked target in the picture, so a
    // contact does not flicker in and out and re-trigger the call.)
    private readonly HashSet<int> _reportedContacts = new();
    // The missile type launched this tick (set in DoAttack, read by RadioCall, cleared each
    // tick in Update). Drives the "Fox N" launch call (via the type's FoxNumber). Not
    // squadron-deduped: each pilot calls its own launch.
    private MissileType? _launchedThisTick;
    // Whether the cannon fired this tick (set in DoAttack from FireGuns, cleared each tick
    // in Update) and whether it fired last tick. The "Guns guns guns" call is made on the
    // transition into gun fire (firing this tick but not last) — the cannon fires
    // continuously, so it must not be repeated every tick. Not squadron-deduped.
    private bool _firingGuns;
    private bool _firingGunsLastTick;
    // The maneuver that began this tick (set in StartManeuver on the rising edge — the
    // maneuver was None before — and cleared each tick in Update). Drives the Maneuver
    // event so a maneuver is logged once when it starts, not every tick it runs. No RNG,
    // so it never shifts the sim's RNG sequence (the battle dynamics are unchanged).
    private ManeuverKind? _maneuverStartedThisTick;
    // Whether the jet has called "Bingo fuel" (latched: once it reaches its bingo level it
    // announces it once, never again — a pilot does not re-call bingo as its fuel estimate
    // fluctuates). No RNG, so it never shifts the sim's RNG sequence.
    private bool _hasCalledBingo;
    // Whether the jet had air-to-air weapons last tick (null until the first tick, so a jet
    // that starts unarmed never calls it). The "Winchester" call fires on the armed → unarmed
    // edge (had weapons last tick, none now), mirroring the Guns-call _firingGuns /
    // _firingGunsLastTick pattern. No RNG.
    private bool? _hadWeaponsLastTick;
    // Whether the current target was within visual range last tick. The pre-engagement
    // combat spread (the element getting into position for the close-in fight) fires on the
    // rising edge into WVR — a pilot spreads once when the merge begins, not every tick it
    // is inside visual range. No RNG.
    private bool _wasInVisualRange;

    private const double MaxTurn = 2.2; // rad/s of commanded yaw
    // Minimum safe altitude above the terrain (m AGL). Below this, a descending aircraft
    // pulls up hard (see the terrain-avoidance check in UpdateBody) so a pursuit dive, a
    // maneuver, or a navigation leg never carries it into the ground.
    private const double MinSafeAltitude = 500;

    /// <summary>React to a new squadron order by entering the appropriate state.</summary>
    public void OnNewOrder(BattleSimulation sim)
    {
        var order = Squadron.Order;
        State = order.Kind switch
        {
            OrderKind.Engage => EnterEngage(sim),
            OrderKind.Move => PilotState.Inbound,
            OrderKind.Escort => PilotState.Escort,
            OrderKind.Hold => PilotState.Loiter,
            OrderKind.Rtb => PilotState.Rtb,
            _ => PilotState.Loiter,
        };

        if (order.Kind == OrderKind.Move) TaskPoint = order.Point ?? sim.Area.Center;
        if (order.Kind == OrderKind.Engage) TaskPoint = order.Point ?? SearchPoint(sim);
        if (order.Kind == OrderKind.Rtb) TaskPoint = sim.Area.BasePosition(Squadron.Faction);
        StateTime = 0;
        ClearManeuver(); // a new order supersedes any in-flight maneuver
    }

    private PilotState EnterEngage(BattleSimulation sim)
    {
        // A player-issued "engage target X" names a specific target (L6): adopt it if we
        // can see it (and it's an enemy), otherwise fall back to the usual acquisition.
        if (Squadron.Order.TargetId is { } orderedId)
        {
            var ordered = sim.GetAircraft(orderedId);
            if (ordered is { Alive: true } && ordered.Faction != Aircraft.Faction)
            {
                var c = ContactFor(orderedId);
                if (c != null)
                {
                    TargetId = orderedId;
                    return InWeaponEnvelope(c) ? PilotState.Attack : PilotState.Engage;
                }
            }
        }

        // Wingmen prefer to follow the leader unless they already have a target in envelope.
        if (Squadron.RoleOf(Aircraft) > 0)
        {
            var t = AcquireTarget(sim);
            if (t != null)
            {
                var c = ContactFor(t.Id);
                if (c != null && InWeaponEnvelope(c))
                {
                    TargetId = t.Id;
                    return PilotState.Attack;
                }
            }
            return PilotState.Loiter;
        }
        return PilotState.Engage;
    }

    private Vec3 SearchPoint(BattleSimulation sim) =>
        Squadron.Order.Point ?? sim.Area.Center;

    /// <summary>Advance the pilot by one tick.</summary>
    public void Update(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        // A landed jet is retired (still Alive, but no longer flying): the pilot stops
        // issuing orders. A destroyed jet is dead.
        if (!a.Alive || a.Landed)
        {
            State = PilotState.Dead;
            return;
        }

        var prevState = State;
        _launchedThisTick = null; // reset; DoAttack sets it if a missile launches this tick
        _firingGuns = false;      // reset; DoAttack sets it if the cannon fires this tick
        _maneuverStartedThisTick = null; // reset; StartManeuver sets it if a maneuver begins
        UpdateBody(sim, dt);
        // If the jet left the Rtb state mid-flare-down (e.g. an inbound missile triggered
        // an evade), cancel the landing so the terrain-avoidance pull-up is restored — a
        // jet that is not on a controlled approach must not be allowed to reach the ground.
        if (State != PilotState.Rtb)
            a.Landing = false;
        RadioCall(sim, prevState);
        // Maneuver: a maneuver began this tick (rising edge) → log it once.
        if (_maneuverStartedThisTick is { } m)
            sim.RaiseEvent(SimEventType.Maneuver, $"{a.Callsign} begins {m}");
        _firingGunsLastTick = _firingGuns; // remember for next tick's gun-fire transition
        _hadWeaponsLastTick = a.Loadout.HasAirToAirWeapons; // remember for next tick's Winchester edge
    }

    /// <summary>
    /// The tactical decision logic for one tick (state machine + maneuvers + navigation).
    /// Split from <see cref="Update"/> so the radio step runs after the state settles, even
    /// on the early returns (missile inbound, stall recovery, SAM avoidance).
    /// </summary>
    private void UpdateBody(BattleSimulation sim, double dt)
    {
        var a = Aircraft;

        StateTime += dt;
        if (_reaction > 0) _reaction -= dt;
        // Reset the roll each tick; only an active roll-based maneuver re-sets it.
        RollCommand = 0;
        _sensorFactor = sim.Weather.SensorFactor; // keep the sensor-range gate current

        var ew = sim.GetEwSuite(a.Id);

        // 1. Missile inbound (missile-approach warning from the EW suite) overrides everything.
        var threat = ew?.InboundMissile ?? sim.IncomingMissileOn(a.Id);
        if (threat != null)
        {
            if (State != PilotState.Evade)
            {
                State = PilotState.Evade;
                StateTime = 0;
                ClearManeuver(); // an inbound missile supersedes any attack maneuver
                sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} evades {threat.Type.Name}");
            }
            // X10: evade on the MAW's *estimated* position (bearing + rough range), not the
            // missile's true position — a passive MAW cannot know the missile exactly. (The
            // fallback to the true position only applies to a pilot-less-of-EW-suite aircraft,
            // which the built-in scenarios never create.)
            var estimate = ew?.InboundMissileEstimate ?? threat.Pos;
            DoEvade(sim, estimate, dt);
            ApplyAltitudeSafety(sim); // a low evasion must not dive into the ground
            return;
        }

        // Exiting evade once the threat is gone.
        if (State == PilotState.Evade)
        {
            a.Afterburner = false;
            var stillThreat = TargetId is { } tid && sim.GetAircraft(tid) is { Alive: true };
            State = Squadron.Order.Kind == OrderKind.Engage && stillThreat
                ? PilotState.Engage
                : PilotState.Reform;
            StateTime = 0;
            ClearManeuver(); // the evasion maneuver is over; right the aircraft
        }

        // Stall recovery: below stall speed the wing cannot hold the load factor, and the
        // flight model forces a dive (ClimbRate ≤ -20) until speed recovers. The pilot
        // can't cancel that dive directly — the pull-up command only takes effect through
        // the climb smoothing once the stall clears — so it sets up the recovery instead:
        // wings level to maximise lift, full throttle/afterburner to maximise thrust.
        // (At altitude the afterburner from other states usually recovers speed first, so
        // this only fires low down, where the forced dip must not reach the ground.)
        var stallSpeed = a.Model.StallSpeed * (1.0 + 0.3 * (1.0 - a.Integrity));
        if (a.Airspeed < stallSpeed && a.Altitude < 1_500)
        {
            ClimbCommand = 120;   // pull up once the stall clears (see above)
            TurnCommand = 0;      // wings level to maximise lift
            a.Throttle = 1.0;
            a.Afterburner = true;
            ApplyAltitudeSafety(sim); // a low stall recovery must not reach the ground
            return;
        }

        // 2. SAM-site avoidance: the RWR says an enemy ground radar is tracking us.
        //    If we are inside that site's launch envelope, break away before it fires.
        //    X10: the pilot uses the RWR's *estimated* emitter position (a bearing + rough
        //    range, not the site's true position) for the break-away direction and the
        //    envelope check. Only the missile's launch range comes from intel (a known
        //    weapon spec) — the position is the RWR's own coarse measurement.
        if (ew is { GroundRwrAlert: true, GroundRwrTrackerId: not null, GroundRwrEstimate: not null })
        {
            var site = sim.GetGroundUnit(ew.GroundRwrTrackerId.Value) as SamSite;
            if (site is { Alive: true } && site.Faction != a.Faction)
            {
                var est = ew.GroundRwrEstimate.Value;
                var d = (a.Pos - est).Length;
                if (d < site.Missile.LaunchRange)
                {
                    var away = Vec3.HeadingOf(a.Pos - est);
                    var err = MathUtil.WrapAngle(away - a.Heading);
                    TurnCommand = MathUtil.Clamp(err * 2.5, -MaxTurn, MaxTurn);
                    ClimbCommand = a.Altitude > 12_000 ? -100 : 100; // pop out of the envelope
                    a.Throttle = 1.0;
                    a.Afterburner = true;
                    ApplyAltitudeSafety(sim); // a low break-away must not reach the ground
                    return;
                }
            }
        }

        // 2. Fuel emergency (distance-aware bingo): return to base when the fuel drops below
        // the bingo level — the fuel needed to reach base at the current airspeed plus the
        // reserve to hold on arrival. A jet far from base RTBs earlier than one near it.
        if (a.Fuel < BingoFuel(sim) && State != PilotState.Rtb)
        {
            State = PilotState.Rtb;
            StateTime = 0;
            TaskPoint = sim.Area.BasePosition(Squadron.Faction);
            sim.RaiseEvent(SimEventType.Fuel, $"{a.Callsign} low fuel, returning to base");
        }

        switch (State)
        {
            case PilotState.Inbound:
                NavigateTo(TaskPoint, dt);
                if (CloseEnough(TaskPoint, 1_000)) OnNewOrder(sim);
                break;

            case PilotState.Engage:
                DoEngage(sim, dt);
                break;

            case PilotState.Attack:
                DoAttack(sim, dt);
                break;

            case PilotState.Reform:
            {
                // A free wingman joins a mate's combat spread / offensive split so the
                // element breaks in opposite directions instead of reforming into the
                // counter-attack.
                if (JoinMateElementTactic(sim, dt))
                    break;

                var slot = Squadron.SlotPosition(Squadron.RoleOf(a), sim);
                if (CloseEnough(slot, 400))
                {
                    // The leader resumes the squadron's task; wingmen hold station.
                    State = (Squadron.RoleOf(a) == 0 && Squadron.Order.Kind == OrderKind.Engage)
                        ? PilotState.Engage
                        : PilotState.Loiter;
                    StateTime = 0;
                    ClearManeuver();
                    break;
                }
                // If the slot is behind us, run a 180° repositioning maneuver (a split S
                // from high, an immelmann from low, a wingover at mid altitude) instead
                // of a plain turn; otherwise fly straight to the slot.
                if (_maneuver == ManeuverKind.None)
                    SelectReformManeuver(slot);
                if (_maneuver != ManeuverKind.None && StepManeuver(slot, dt))
                    return;
                NavigateTo(slot, dt);
                break;
            }

            case PilotState.Loiter:
            {
                // The leader never loiters under an Engage order: it resumes the
                // search/intercept so the squadron keeps closing on the enemy.
                if (Squadron.RoleOf(a) == 0 && Squadron.Order.Kind == OrderKind.Engage)
                {
                    State = PilotState.Engage;
                    StateTime = 0;
                    break;
                }

                // A free wingman joins a mate's combat spread / offensive split so the
                // element breaks in opposite directions instead of holding station.
                if (JoinMateElementTactic(sim, dt))
                    break;

                var slot = Squadron.SlotPosition(Squadron.RoleOf(a), sim);
                // On station: fly a circle around the slot (a jet cannot hover).
                // Off station: fly to it.
                if (CloseEnough(slot, 800)) LoiterCircle(sim, slot, dt);
                else NavigateTo(slot, dt);
                if (Squadron.Order.Kind == OrderKind.Engage)
                {
                    var t = AcquireTarget(sim);
                    if (t != null)
                    {
                        var c = ContactFor(t.Id);
                        if (c != null && InWeaponEnvelope(c))
                        {
                            TargetId = t.Id;
                            State = PilotState.Attack;
                            StateTime = 0;
                        }
                    }
                }
                break;
            }

            case PilotState.Escort:
            {
                var escort = Squadron.Order.EscortId.HasValue
                    ? sim.GetAircraft(Squadron.Order.EscortId.Value) : null;
                if (escort is { Alive: true })
                {
                    var offset = Vec3.FromHeading(escort.Heading) * -300 + new Vec3(0, 0, 100);
                    NavigateTo(escort.Pos + offset, dt);
                    var t = AcquireTarget(sim);
                    if (t != null)
                    {
                        var c = ContactFor(t.Id);
                        if (c != null && InWeaponEnvelope(c))
                        {
                            TargetId = t.Id;
                            State = PilotState.Attack;
                            StateTime = 0;
                        }
                    }
                }
                else
                {
                    State = PilotState.Loiter;
                    StateTime = 0;
                }
                break;
            }

            case PilotState.Rtb:
            {
                // Return to base and land. The base sits at sea level (Z=0) on the
                // terrain, so a naive NavigateTo would descend into the ground and crash
                // (the dominant cause of death in large battles). Instead:
                //  1. Approach the base at a safe altitude (above the terrain-avoidance
                //     threshold, so the jet circles there without oscillating).
                //  2. When close to the base and low, begin a controlled flare-down
                //     (slow descent, low speed, aligned with the base).
                //  3. On touchdown the flight model retires the jet as Landed (still
                //     Alive — it made it home, not a loss).
                var baseTerrain = sim.Area.Terrain.HeightAt(TaskPoint.X, TaskPoint.Y);
                var agl = a.Altitude - baseTerrain;
                if (a.Landing)
                {
                    FlareDown(sim, dt);
                }
                else if (CloseEnough(TaskPoint, 1_500) && (agl < 800 || StateTime > 30))
                {
                    // Begin the controlled flare-down: the jet is close to the base and
                    // either already low, or has been circling the approach for a while
                    // (a jet hovering at exactly the approach altitude would otherwise
                    // never dip below it to trigger the flare-down).
                    a.Landing = true;
                    FlareDown(sim, dt);
                }
                else
                {
                    // Approach: descend to a safe altitude above the base and circle it
                    // (a jet cannot hover, so "holding at the base" means a steady turn).
                    var approachAlt = baseTerrain + 800;
                    var target = CloseEnough(TaskPoint, 1_500)
                        ? TaskPoint + Vec3.FromHeading(a.Heading + 0.3) * 800
                        : TaskPoint;
                    NavigateTo(new Vec3(target.X, target.Y, approachAlt), dt);
                }
                break;
            }
        }

        // Head-on aircraft (not our current target): a collision course is a serious
        // threat. With a live mate, run a Thach weave (one breaks, the other flies on,
        // then attacks from behind). This runs after the state logic so a target we are
        // already engaging (now in TargetId) is not mistaken for a head-on threat; the
        // weave supersedes any other active maneuver and is stepped for its duration.
        if (HasLiveMate() && State != PilotState.Evade)
        {
            var headOn = HeadOnAircraft(sim);
            if (headOn != null)
            {
                if (_maneuver != ManeuverKind.ThachWeave)
                    ClearManeuver(); // the head-on threat supersedes any other maneuver
                DoThachWeave(sim, headOn, dt);
                return;
            }
        }

        // 3. Map boundary: if we are near or over the edge, override the navigation
        //    to steer back toward the area center so the aircraft stays in the map.
        //    (Runs after the state logic so it takes priority when we are out of bounds.)
        var margin = 2_000;
        var nearEdge = a.Pos.X < margin || a.Pos.X > sim.Area.Width - margin ||
                       a.Pos.Y < margin || a.Pos.Y > sim.Area.Depth - margin;
        var outOfMap = a.Pos.X < 0 || a.Pos.X > sim.Area.Width ||
                       a.Pos.Y < 0 || a.Pos.Y > sim.Area.Depth;
        if (nearEdge)
        {
            var center = sim.Area.Center;
            var toCenter = Vec3.HeadingOf(center - a.Pos);
            var err = MathUtil.WrapAngle(toCenter - a.Heading);
            TurnCommand = MathUtil.Clamp(err * 2.5, -MaxTurn, MaxTurn);
            ClimbCommand = MathUtil.Clamp((center.Z + 8_000 - a.Altitude) * 0.05, -80, 80);
            a.Throttle = 1.0;
            a.Afterburner = a.Fuel > a.Model.FuelReserve * 2;
            if (outOfMap)
                sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} returning to the battle area");
        }

        // 4. Terrain avoidance: the final safety check (see ApplyTerrainAvoidance).
        ApplyAltitudeSafety(sim);
    }

    /// <summary>
    /// The terrain-avoidance pull-up. If the aircraft is below the minimum safe altitude
    /// above the terrain and descending, override the climb command with a hard pull-up and
    /// level the maneuver roll, so the aircraft climbs out of the ground instead of crashing
    /// into it. The turn command is left alone so any active steering (e.g. the map-boundary
    /// override) is preserved. Called from every path out of <see cref="UpdateBody"/> via
    /// <see cref="ApplyAltitudeSafety"/> — the early-return safety states (missile inbound,
    /// stall recovery, SAM avoidance) and the final check — so no tactical state or maneuver
    /// can carry the aircraft into the terrain. Terrain is public map information (the pilot
    /// knows the map), so this is honest sensing, not a god view.
    /// </summary>
    private void ApplyTerrainAvoidance(BattleSimulation sim)
    {
        var a = Aircraft;
        // A controlled landing flare-down (the Rtb state) is a deliberate descent to the
        // ground; the pull-up would fight it and keep the jet oscillating above the base.
        // Only suppress while actually in Rtb: if the jet leaves Rtb mid-flare-down (an
        // inbound missile triggers an evade) the pull-up must be restored.
        if (a.Landing && State == PilotState.Rtb) return;
        var ground = sim.Area.Terrain.HeightAt(a.Pos.X, a.Pos.Y);
        if (a.Altitude - ground < MinSafeAltitude && a.ClimbRate < 0)
        {
            ClimbCommand = 200;   // hard pull-up (the flight model clamps it to excess power)
            RollCommand = 0;       // level the maneuver roll (self-rights to maximise climb authority)
            a.Throttle = 1.0;
            a.Afterburner = a.Fuel > a.Model.FuelReserve * 2;
        }
    }

    /// <summary>
    /// The combat-altitude hold. A jet that has bled below the squadron's preferred combat
    /// altitude (from the energy bleed of combat turns — a hard turn's induced drag consumes
    /// the excess power that would otherwise hold height) climbs back up to it, using
    /// afterburner to recover the lost energy (a real pilot's yo-yo, at a fuel cost). This
    /// is normal energy management that keeps the fight at a realistic altitude instead of
    /// letting it drift down to the deck; it is distinct from the terrain-avoidance last
    /// resort (<see cref="ApplyTerrainAvoidance"/>), which only fires near the ground.
    /// </summary>
    private void ApplyCombatAltitudeHold(BattleSimulation sim)
    {
        var a = Aircraft;
        if (a.Altitude < Squadron.CombatAltitude && a.ClimbRate < 0)
        {
            ClimbCommand = Math.Max(ClimbCommand, 100);
            a.Throttle = 1.0;
            a.Afterburner = a.Fuel > a.Model.FuelReserve * 2;
        }
    }

    /// <summary>
    /// The altitude-safety pass: the combat-altitude hold (in every state except Rtb, where
    /// the jet is deliberately descending to its base) followed by the terrain-avoidance
    /// pull-up. Called from every path out of <see cref="UpdateBody"/> so no tactical state
    /// or maneuver can carry the aircraft into the ground or let it drift to the deck.
    /// </summary>
    private void ApplyAltitudeSafety(BattleSimulation sim)
    {
        if (State != PilotState.Rtb)
            ApplyCombatAltitudeHold(sim);
        ApplyTerrainAvoidance(sim);
    }

    // --- Radio / communications ---------------------------------------------------
    //
    // The pilot talks over the tactical net. Honest sensing: every call describes only
    // what the pilot's own sensors + data link show (its contact picture) and its own
    // state — never the target's true state. No RNG is used, so the calls are a pure
    // function of the (deterministic) state and never shift the sim's RNG sequence.

    /// <summary>
    /// Make a radio call for this tick, if the situation warrants one. Runs after the
    /// state settles (see <see cref="Update"/>). The tactical call is at most one per
    /// tick, by priority: missile inbound &gt; new contact &gt; state transition. A Fox
    /// launch call and a "Guns guns guns" call are made <b>in addition to</b> the tactical
    /// call — a launch or a gun attack must not preempt "Weapons free" or a contact
    /// call-out, and the contact picture is always refreshed first so an action tick never
    /// leaves it stale. The Guns call fires once on the transition into gun fire (the
    /// cannon fires continuously, so it is not repeated every tick).
    ///
    /// <para><b>Squadron dedup.</b> Contact call-outs are deduped at the squadron level
    /// (<see cref="Squadron.ReportedContacts"/>): the first pilot to detect a contact makes
    /// the call and the rest of the squadron (who see the same contact via the data link)
    /// stay silent, so a contact is called out once, not once per pilot. The first contact
    /// the squadron reports gets the classic "bandit bandit" alert; later new contacts get
    /// a bearing report ("contact at X o'clock"). Fox and Guns calls are not deduped: each
    /// pilot calls its own launch / gun attack.</para>
    /// </summary>
    private void RadioCall(BattleSimulation sim, PilotState prevState)
    {
        var a = Aircraft;
        var ew = sim.GetEwSuite(a.Id);
        var threat = ew?.InboundMissile ?? sim.IncomingMissileOn(a.Id);

        // Always refresh the contact picture first, so the calls below (and the squadron
        // dedup set) reflect the current sensors even on a tick that ends in a Fox call.
        var newContact = UpdateReportedContacts(sim);

        // Tactical call (at most one): missile inbound > new contact > state transition.
        if (State == PilotState.Evade && prevState != PilotState.Evade)
        {
            // Missile inbound / break: on the transition into Evade (safety-critical).
            RaiseRadio(sim, threat != null ? RadioCallKind.MissileInbound : RadioCallKind.Break,
                missile: threat?.Type.Name);
        }
        else if (newContact != null)
        {
            // New enemy contact: "bandit" for the first one the squadron reports, a
            // bearing report ("contact at X o'clock") for each later new contact.
            var clock = Radio.ClockPosition(a.Heading, a.Pos, newContact.EstimatedPosition);
            var kind = Squadron.ReportedContacts.Count == 0 ? RadioCallKind.Bandit : RadioCallKind.Contact;
            RaiseRadio(sim, kind, clock: clock);
            Squadron.ReportedContacts.Add(newContact.TargetId);
        }
        else
        {
            // State transition calls (weapons free/held, RTB, merging).
            var call = DecideTransitionCall(prevState, State);
            if (call != null)
                RaiseRadio(sim, call.Value);
        }

        // Fox: a missile was launched this tick (DoAttack set _launchedThisTick). Made in
        // addition to the tactical call above; each pilot calls its own launch.
        if (_launchedThisTick is { } launched)
            RaiseRadio(sim, RadioCallKind.Fox, fox: launched.FoxNumber);

        // Guns: the cannon started firing this tick (firing now, not last tick). Made in
        // addition to the tactical call; called once per gun attack, not every tick.
        if (_firingGuns && !_firingGunsLastTick)
            RaiseRadio(sim, RadioCallKind.Guns);

        // Bingo fuel: the jet dropped below its (distance-aware) bingo level. A status call
        // made in addition to the tactical call; latched so it is called once, not every tick.
        if (!_hasCalledBingo && a.Fuel < BingoFuel(sim))
        {
            RaiseRadio(sim, RadioCallKind.Bingo);
            _hasCalledBingo = true;
        }

        // Winchester: the jet just spent its last air-to-air weapon (armed → unarmed edge).
        // Made in addition to the tactical call; called once, not every tick it is unarmed.
        var hasWeapons = a.Loadout.HasAirToAirWeapons;
        if (_hadWeaponsLastTick == true && !hasWeapons)
            RaiseRadio(sim, RadioCallKind.Winchester);
    }

    /// <summary>
    /// Refresh <see cref="_reportedContacts"/> to match the current contact picture and
    /// return the first enemy contact worth calling out (or null). Honest: iterates the
    /// pilot's own <see cref="Aircraft.Contacts"/> (sensors + data link), not truth. A
    /// contact is worth calling out only if it is new to this pilot *and* not already in
    /// <see cref="Squadron.ReportedContacts"/> — i.e. no one in the squadron has called it
    /// out yet (squadron dedup: one pilot per contact, no repeats).
    /// </summary>
    private Contact? UpdateReportedContacts(BattleSimulation sim)
    {
        var a = Aircraft;
        var current = new HashSet<int>(a.Contacts.Count);
        Contact? newContact = null;
        foreach (var c in a.Contacts)
        {
            var target = sim.GetAircraft(c.TargetId);
            if (target is not { Alive: true } || target.Faction == a.Faction) continue;
            current.Add(c.TargetId);
            if (newContact == null
                && !_reportedContacts.Contains(c.TargetId)
                && !Squadron.ReportedContacts.Contains(c.TargetId))
                newContact = c;
        }
        _reportedContacts.Clear();
        foreach (var id in current) _reportedContacts.Add(id);
        return newContact;
    }

    /// <summary>
    /// The radio call for a state transition, or null if none. Entering Evade is handled
    /// separately (missile inbound / break); leaving Attack to Reform is "weapons held".
    /// </summary>
    private static RadioCallKind? DecideTransitionCall(PilotState prev, PilotState now)
    {
        if (prev == now) return null;
        if (now == PilotState.Reform)
            return prev == PilotState.Attack ? RadioCallKind.WeaponsHeld : RadioCallKind.Reform;
        return now switch
        {
            PilotState.Attack => RadioCallKind.WeaponsFree,
            PilotState.Rtb => RadioCallKind.Rtb,
            _ => null,
        };
    }

    /// <summary>Raise a radio event: the callsign followed by the phrase (e.g. "Hawkeye 1: Bandit bandit").</summary>
    private void RaiseRadio(BattleSimulation sim, RadioCallKind kind, int clock = 12, string? missile = null, int fox = 1)
    {
        sim.RaiseEvent(SimEventType.Radio, $"{Aircraft.Callsign}: {Radio.Phrase(kind, clock, missile, fox)}");
    }

    /// <summary>
    /// The "bingo" fuel level (kg): the fuel needed to reach the base at the current
    /// airspeed plus the reserve to hold on arrival. Distance-aware — a jet far from base
    /// has a higher bingo than one near it, so it RTBs earlier. Honest: the jet's own
    /// position, airspeed, and burn model, plus the base (public map info). No RNG.
    /// </summary>
    private double BingoFuel(BattleSimulation sim)
    {
        var a = Aircraft;
        var basePos = sim.Area.BasePosition(Squadron.Faction);
        var dist = a.DistanceTo(basePos);
        var speed = Math.Max(a.Airspeed, a.Model.StallSpeed); // avoid a blowup when very slow
        return dist / speed * a.Model.FuelBurn + a.Model.FuelReserve;
    }

    /// <summary>
    /// Whether a contact is within visual range (WVR): the pilot's own weather-adjusted
    /// visual range (the same formula the sensor uses). Honest — the pilot knows its own
    /// eyes, not the target's. BFM (close-in combat maneuvers: the combat spread, the
    /// energy yo-yos) only starts at WVR / after the merge; at BVR the pilot flies a plain
    /// intercept. No RNG.
    /// </summary>
    private bool InVisualRange(BattleSimulation sim, Contact c)
    {
        var a = Aircraft;
        var w = sim.Weather;
        var visualRange = a.Model.VisualRange * w.Visibility * (1.0 - 0.5 * w.Precipitation);
        return (c.EstimatedPosition - a.Pos).Length < visualRange;
    }

    private void DoEngage(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        if (target is not { Alive: true })
        {
            TargetId = null;
            target = AcquireTarget(sim);
        }

        if (target == null)
        {
            // On the task point with nothing to shoot: fly a search circle. A jet
            // cannot hover, so "search the area" means turning, not sitting still.
            if (CloseEnough(TaskPoint, 1_500)) LoiterCircle(sim, TaskPoint, dt);
            else NavigateTo(TaskPoint, dt);
            return;
        }

        var contact = ContactFor(target.Id);
        if (contact == null)
        {
            TargetId = null; // track lost (out of sensor range / masked)
            // Keep searching the task point rather than flying straight off into
            // nothing; the target will be re-acquired next tick if it reappears.
            if (CloseEnough(TaskPoint, 1_500)) LoiterCircle(sim, TaskPoint, dt);
            else NavigateTo(TaskPoint, dt);
            return;
        }

        if (InWeaponEnvelope(contact))
        {
            // Keep TargetId in sync with the (possibly just-acquired) target so DoAttack
            // reads a live target instead of reverting to Reform. Matches Loiter/Escort.
            TargetId = target.Id;
            if (State != PilotState.Attack)
            {
                State = PilotState.Attack;
                StateTime = 0;
            }
            DoAttack(sim, dt);
        }
        else
        {
            // Closing but not yet in envelope. BFM only starts at WVR / after the merge:
            // a pilot does not run close-in combat maneuvers beyond visual range — at BVR
            // it flies a plain intercept.
            var dist = (contact.EstimatedPosition - a.Pos).Length;
            var wvr = InVisualRange(sim, contact);

            // Pre-engagement combat spread: on the rising edge into WVR (the merge
            // begins), with a live mate and not yet at guns range, the element runs a
            // combat spread (the classic 1-mile / 1,500-ft formation) to get into
            // position for the close-in fight. The rising edge (not every tick in WVR)
            // means the element spreads once when the merge begins, then re-closes to
            // attack. Checked before the yo-yo: the spread is a one-shot edge event,
            // while the yo-yo can start on any tick while fast.
            if (_maneuver == ManeuverKind.None && wvr && !_wasInVisualRange &&
                HasLiveMate() && dist >= 1_500)
                StartManeuver(ManeuverKind.CombatSpread, contact.EstimatedPosition, RoleSide());

            // Once inside visual range, shed excess speed with a high yo-yo (climb to
            // convert speed into altitude) so we don't overshoot the merge into the guns
            // envelope.
            if (_maneuver == ManeuverKind.None && wvr &&
                a.Airspeed > a.Model.MaxSpeed * 0.8)
                StartManeuver(ManeuverKind.HighYoYo, null);

            _wasInVisualRange = wvr; // remember for next tick's pre-engagement spread edge
            if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, dt))
                return;
            NavigateTo(InterceptPoint(contact), dt);
        }
    }

    private void DoAttack(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        if (target is not { Alive: true })
        {
            TargetId = null;
            State = PilotState.Reform;
            StateTime = 0;
            ClearManeuver();
            return;
        }

        var contact = ContactFor(target.Id);
        if (contact == null)
        {
            TargetId = null; // lost the track
            State = PilotState.Reform;
            StateTime = 0;
            ClearManeuver();
            return;
        }

        var dist = (contact.EstimatedPosition - a.Pos).Length;
        // Whether the target is within visual range (WVR / after the merge). BFM — the
        // combat spread and the close-in energy work — only starts at WVR; at BVR the
        // element flies a plain intercept. Honest: the pilot's own weather-adjusted visual
        // range, never the target's.
        var wvr = InVisualRange(sim, contact);

        // Fire a missile if in envelope (with a skill-scaled reaction delay). The
        // weapons aim on the sensor contact (estimated position/velocity), not truth.
        var type = ChooseWeapon(contact, dist);
        if (type != null && _reaction <= 0)
        {
            if (sim.Weapons.TryLaunchMissile(a, contact, type, LaunchRangePct))
            {
                _reaction = Math.Max(0.5, 2.0 - a.Skill * 1.5);
                _launchedThisTick = type; // RadioCall turns this into a "Fox N" call
                // After a launch, spread away to dodge the counter-attack. BFM (the combat
                // spread) only starts at WVR / after the merge: at WVR the element runs a
                // combat spread; at BVR (before the merge) it breaks / splits instead. With
                // a live mate the break is role-based (leader one way, wingman the other) so
                // the element separates; a lone aircraft breaks away from the contact. Free
                // mates in Loiter/Reform join it (see JoinMateElementTactic).
                var mate = HasLiveMate();
                StartManeuver(wvr ? ManeuverKind.CombatSpread
                                  : (mate ? ManeuverKind.OffensiveSplit : ManeuverKind.Break),
                    contact.EstimatedPosition, mate ? RoleSide() : 0);
            }
        }

        // Guns at close range (visual lock). FireGuns reports whether rounds actually went
        // out; RadioCall turns the *start* of a gun attack into a "Guns guns guns" call.
        _firingGuns = sim.Weapons.FireGuns(a, contact, dt);

        // Disengage when it no longer makes sense.
        var noWeapons = !a.Loadout.HasAirToAirWeapons;
        var outOfEnvelope = !InWeaponEnvelope(contact);
        if ((noWeapons && dist < 2_500) || (outOfEnvelope && dist < 1_500) || StateTime > 45)
        {
            State = PilotState.Reform;
            StateTime = 0;
            TargetId = null;
            ClearManeuver();
            return;
        }

        // Offensive maneuver: at guns range, run a guns attack (sandwich, high-side
        // guns pass, or barrel roll) instead of plain pursuit.
        if (_maneuver == ManeuverKind.None && dist < 1_500)
            SelectAttackManeuver(sim, contact);

        // Track the WVR edge here too (the merge can happen while in Attack, e.g. a
        // BVR shot that missed and the target closing into visual range), so the
        // pre-engagement combat spread in DoEngage fires once per WVR entry.
        _wasInVisualRange = wvr;
        if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, dt))
            return;

        NavigateTo(InterceptPoint(contact), dt);
    }

    /// <summary>
    /// Evade an inbound missile with a combat maneuver. <paramref name="threatPos"/> is the
    /// MAW's *estimated* missile position (X10) — a bearing + rough range, not the missile's
    /// true position — so the evasion is honest and carries the MAW's error. The pilot picks
    /// a defensive maneuver for the situation (see <see cref="SelectEvadeManeuver"/>) and
    /// runs it; if none is active it falls back to the classic hard break.
    /// </summary>
    private void DoEvade(BattleSimulation sim, Vec3 threatPos, double dt)
    {
        var a = Aircraft;
        if (_maneuver == ManeuverKind.None)
        {
            // If a live mate is also evading, the element splits in opposite directions
            // (coordinated defensive split) so the missile cannot cover both; otherwise
            // pick the usual solo defensive maneuver for the situation.
            var mateEvading = Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
                sim.GetPilot(m.Id) is { State: PilotState.Evade });
            if (mateEvading)
                StartManeuver(ManeuverKind.DefensiveSplit, threatPos, RoleSide());
            else
                SelectEvadeManeuver(threatPos);
        }
        if (_maneuver != ManeuverKind.None && StepManeuver(threatPos, dt))
            return;
        // Fallback: the classic hard break away from the threat.
        var away = Vec3.HeadingOf(a.Pos - threatPos);
        var err = MathUtil.WrapAngle(away - a.Heading);
        TurnCommand = MathUtil.Clamp(err * 3.0, -MaxTurn, MaxTurn);
        ClimbCommand = (a.Altitude > threatPos.Z ? -80 : 80) * (0.5 + a.Skill * 0.5);
        a.Throttle = 1.0;
        a.Afterburner = true;
    }

    /// <summary>
    /// The first enemy contact on a head-on collision course that is a *genuine* threat, or
    /// null. A contact qualifies if it is not our current target, is inside our guns
    /// envelope (&lt; 1500 m — close enough to actually guns-attack us, matching
    /// <see cref="InWeaponEnvelope"/>), is ahead of us (aspect &lt; 0.35 rad), and is closing
    /// fast (&gt; 200 m/s). Honest: uses the sensor contact (estimated position/velocity),
    /// not truth.
    ///
    /// <para>The guns-envelope range is deliberate: a Thach weave is a defense against a
    /// head-on *attack*, so it must only fire when the aircraft is an *imminent* guns threat,
    /// not one merely approaching at long range. (Firing at 2500 m made it trigger on every
    /// converging aircraft in a dense battle — 55% of all maneuvers — crowding out the
    /// offensive maneuvers and stalling the battle.)</para>
    /// </summary>
    private Contact? HeadOnAircraft(BattleSimulation sim)
    {
        var a = Aircraft;
        foreach (var c in a.Contacts)
        {
            if (c.TargetId == TargetId) continue; // not our current target
            var e = sim.GetAircraft(c.TargetId);
            if (e is not { Alive: true } || e.Faction == a.Faction) continue;
            var toContact = c.EstimatedPosition - a.Pos;
            var dist = toContact.Length;
            if (dist >= 1_500) continue; // not in the guns envelope — not an imminent threat
            var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(toContact) - a.Heading));
            if (aspect >= 0.35) continue; // not head-on
            var closing = -Vec3.Dot(toContact.Normalized, c.EstimatedVelocity - a.Velocity);
            if (closing <= 200) continue; // not closing fast
            return c;
        }
        return null;
    }

    /// <summary>
    /// Run a Thach weave against a head-on aircraft: the leader (side +1) breaks hard away
    /// and climbs while the wingman (side -1) flies on to draw the attacker, then the
    /// element attacks from behind. Started once; stepped for its duration.
    /// </summary>
    private void DoThachWeave(BattleSimulation sim, Contact contact, double dt)
    {
        var a = Aircraft;
        if (_maneuver == ManeuverKind.None)
        {
            StartManeuver(ManeuverKind.ThachWeave, contact.EstimatedPosition,
                Squadron.RoleOf(a) == 0 ? 1 : -1);
            sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} runs a Thach weave");
        }
        if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, dt))
            return;
        // The weave just completed; the caller returns, so no further action this tick.
    }

    // --- Combat-maneuver execution ------------------------------------------------

    /// <summary>Begin running <paramref name="kind"/> (resetting its phase timer).</summary>
    private void StartManeuver(ManeuverKind kind, Vec3? reference, int side = 0)
    {
        var wasNone = _maneuver == ManeuverKind.None;
        _maneuver = kind;
        _maneuverRef = reference;
        _maneuverSide = side;
        _maneuverTime = 0;
        // Rising edge: a maneuver that was not running now is. Record it so Update logs a
        // single Maneuver event for the start (not one per tick while it runs). Re-starting
        // an already-active maneuver (e.g. a launch superseding a guns attack) is not a new
        // start, so it is not re-logged.
        if (wasNone && kind != ManeuverKind.None)
            _maneuverStartedThisTick = kind;
    }

    /// <summary>Clear any active maneuver and right the aircraft.</summary>
    private void ClearManeuver()
    {
        _maneuver = ManeuverKind.None;
        _maneuverTime = 0;
        _maneuverRef = null;
        _maneuverSide = 0;
        RollCommand = 0;
    }

    /// <summary>
    /// Advance the active maneuver by one tick, writing its commands to the control outputs.
    /// Returns true if the maneuver is still active after this tick, false if it just
    /// completed (and was cleared).
    /// </summary>
    private bool StepManeuver(Vec3? reference, double dt)
    {
        if (_maneuver == ManeuverKind.None) return false;
        _maneuverTime += dt;
        var duration = Maneuvers.Duration(_maneuver);
        var phase = MathUtil.Clamp(_maneuverTime / Math.Max(0.1, duration), 0, 1);
        var cmds = Maneuvers.Commands(_maneuver, Aircraft, phase, reference, _maneuverSide);
        TurnCommand = cmds.Turn;
        ClimbCommand = cmds.Climb;
        RollCommand = cmds.Roll;
        Aircraft.Throttle = cmds.Throttle;
        Aircraft.Afterburner = cmds.Afterburner;
        if (_maneuverTime >= duration)
        {
            ClearManeuver();
            return false;
        }
        return true;
    }

    /// <summary>
    /// This aircraft's side in a coordinated (element) maneuver: +1 for even roles (the
    /// leader, and the 3rd of a 4-ship), -1 for odd roles (the wingman, and the 4th). A
    /// pair thus splits 1+1 and a 4-ship fans out 2+2, so the element breaks in opposite
    /// directions and acts as one.
    /// </summary>
    private int RoleSide() => Squadron.RoleOf(Aircraft) % 2 == 0 ? 1 : -1;

    /// <summary>Whether any other aircraft in the squadron is alive (a mate to coordinate with).</summary>
    private bool HasLiveMate() => Squadron.Members.Any(m => m.Alive && m.Id != Aircraft.Id);

    /// <summary>
    /// If a live mate is running an element attack tactic (a combat spread after its launch,
    /// or an offensive split), join it: run the same tactic on the mate's reference with our
    /// own side, so the element acts as one. Returns true if we joined and the maneuver is
    /// still active (the caller should skip its normal navigation), false otherwise.
    /// </summary>
    private bool JoinMateElementTactic(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        foreach (var m in Squadron.Members)
        {
            if (!m.Alive || m.Id == a.Id) continue;
            var matePilot = sim.GetPilot(m.Id);
            if (matePilot is null || matePilot.ManeuverReference is null) continue;
            if (matePilot.ActiveManeuver != ManeuverKind.CombatSpread &&
                matePilot.ActiveManeuver != ManeuverKind.OffensiveSplit) continue;
            StartManeuver(matePilot.ActiveManeuver, matePilot.ManeuverReference, RoleSide());
            return StepManeuver(matePilot.ManeuverReference, dt);
        }
        return false;
    }

    /// <summary>
    /// Pick a defensive maneuver for the current evasion. The choice depends on the
    /// missile's aspect (behind / side / ahead), its range, and our speed and altitude:
    /// a lag-displacement roll if it is behind, a hard break if it is very close (a
    /// guns defense — break away and climb out — when we are low), a speed-bleed (high
    /// yo-yo, pitchback, or scissors) if we are fast, a speed-gain (low yo-yo or
    /// unloaded extension) if we are slow (a wings-level turn when too low to dive),
    /// a split or scissors at mid range, else a defensive spiral to bleed energy.
    /// </summary>
    private void SelectEvadeManeuver(Vec3 threatPos)
    {
        var a = Aircraft;
        var dist = (a.Pos - threatPos).Length;
        var toThreat = Vec3.HeadingOf(threatPos - a.Pos);
        var aspect = Math.Abs(MathUtil.WrapAngle(toThreat - a.Heading));
        var onSide = aspect > Math.PI * 0.3; // the missile is on our side, not ahead

        var fast = a.Airspeed > a.Model.MaxSpeed * 0.7;
        var slow = a.Airspeed < a.Model.StallSpeed * 1.5;

        var maneuver =
            aspect > Math.PI * 0.6 ? ManeuverKind.LagDisplacementRoll :  // behind: roll to make it overshoot
            dist < 2_000 ? (a.Altitude < 3_000 ? ManeuverKind.GunsDefense : // very close + low: break away and climb out
                             ManeuverKind.Break) :                          // very close + high: hard break
            fast ? (a.Altitude > 8_000 ? ManeuverKind.HighYoYoDefense :   // fast + high: climb to shed speed
                    a.Altitude < 3_000 ? ManeuverKind.FlatScissors :      // fast + low: wings-level turns
                    (onSide ? ManeuverKind.RollingScissors : ManeuverKind.Pitchback)) :
            slow ? (a.Altitude < 3_000 ? ManeuverKind.FlatScissors :      // slow + low: turn, don't dive into the ground
                    (dist < 5_000 ? ManeuverKind.LowYoYo :                // slow + close: dive, then pull up
                    ManeuverKind.UnloadedExtension)) :                     // slow + far: pure dive to gain speed
            dist < 5_000 ? (onSide ? ManeuverKind.Scissors : ManeuverKind.DefensiveSplit) :
            ManeuverKind.DefensiveSpiral;                                 // far: bleed energy
        StartManeuver(maneuver, threatPos);
    }

    /// <summary>
    /// Pick an offensive maneuver for a guns-range attack. If a live wingman is attacking
    /// the same target, the two converge on it: a sandwich (one high, one low) when the
    /// target is above or below, a pincer (converging from opposite flanks) when it is
    /// level — either way the defender cannot cover both. Otherwise, if a free wingman is
    /// nearby, the element runs an offensive split (each attacks from a different
    /// direction). Otherwise a solo attack: a high-side guns pass if the target is above,
    /// else a rolling attack (a high-G barrel roll when we have the energy, a plain barrel
    /// roll when we don't).
    /// </summary>
    private void SelectAttackManeuver(BattleSimulation sim, Contact contact)
    {
        var a = Aircraft;
        var targetAlt = contact.EstimatedPosition.Z;
        var targetAbove = targetAlt > a.Altitude;
        var targetLevel = Math.Abs(targetAlt - a.Altitude) < 500;

        // A live wingman attacking the same target converges with us on it.
        var mateAttacking = Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
            sim.GetPilot(m.Id) is { TargetId: { } tid } && tid == TargetId);
        if (mateAttacking)
        {
            // Above/below: a sandwich (leader high, wingman low). Level: a pincer
            // (converging from opposite flanks) — the defender cannot cover both.
            var kind = targetLevel ? ManeuverKind.Pincer : ManeuverKind.Sandwich;
            StartManeuver(kind, contact.EstimatedPosition,
                Squadron.RoleOf(a) == 0 ? 1 : -1);
            return;
        }

        // A free wingman nearby (holding station, not attacking): the element splits and
        // each attacks from a different direction (offensive split).
        var mateFree = Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
            sim.GetPilot(m.Id) is { State: PilotState.Loiter or PilotState.Reform } &&
            (m.Pos - a.Pos).Length < 3_000);
        if (mateFree)
        {
            StartManeuver(ManeuverKind.OffensiveSplit, contact.EstimatedPosition, RoleSide());
            return;
        }

        var maneuver = targetAbove
            ? ManeuverKind.HighSideGunsPass
            : (a.Airspeed > a.Model.MaxSpeed * 0.7 ? ManeuverKind.HighGBarrelRoll
                                                   : ManeuverKind.BarrelRollAttack);
        StartManeuver(maneuver, contact.EstimatedPosition);
    }

    /// <summary>
    /// Pick a repositioning maneuver for reforming when the formation slot is behind us:
    /// a 180° turn is needed, so run a split S from high (dive back), an immelmann from
    /// low (climb back), or a wingover at mid altitude (hold altitude). If the slot is not
    /// behind, no maneuver — plain navigation is the shorter way.
    /// </summary>
    private void SelectReformManeuver(Vec3 slot)
    {
        var a = Aircraft;
        var toSlot = Vec3.HeadingOf(slot - a.Pos);
        var aspect = Math.Abs(MathUtil.WrapAngle(toSlot - a.Heading));
        if (aspect < Math.PI * 0.6) return; // the slot is not behind; just fly to it

        var maneuver =
            a.Altitude > 8_000 ? ManeuverKind.SplitS :      // high: dive back (180° + dive)
            a.Altitude < 3_000 ? ManeuverKind.Immelmann :   // low: climb back (180° + climb)
            ManeuverKind.Wingover;                          // mid: hold altitude (180°)
        StartManeuver(maneuver, slot);
    }

    /// <summary>The current sensor contact for a target id, or null if not detected.</summary>
    private Contact? ContactFor(int targetId) =>
        Aircraft.Contacts.FirstOrDefault(c => c.TargetId == targetId);

    /// <summary>
    /// Whether a contact is inside the envelope of a specific missile (using the sensor
    /// estimate): the pilot must carry it, the contact must be within its launch range and
    /// aspect, and — for a missile that must close on a moving target — within its
    /// <b>no-escape zone</b>. Data-driven via the missile's own <see cref="MissileType"/>.
    /// </summary>
    private bool InEnvelope(MissileType type, Contact c, double dist, double aspect)
    {
        if (Aircraft.Loadout.Count(type) <= 0) return false;
        if (aspect > type.MaxAspect) return false;
        // Sensor-range gate for radar-guided missiles: a contact at the edge of the
        // sensor picture is easy to lose (a maneuvering target can leave the whole
        // faction's sensor coverage, and the coast window is short), so a conservative
        // pilot (SensorRangePct < 1) waits until the contact is within that fraction of
        // the pilot's own (weather-adjusted) radar range before firing a radar-guided
        // missile. Honest sensing: the pilot knows its own radar range, not the target's
        // RCS or jamming state. At the default 1.0 the gate is a no-op.
        if (type.IsRadarGuided && SensorRangePct < 1.0)
        {
            var sensorRange = Aircraft.Model.RadarRange * _sensorFactor * SensorRangePct;
            if (dist >= sensorRange) return false;
        }
        // Data-link fire-control coordination: a long-range (radar-guided) shot is held
        // while the target already has a live long-range missile on it, so the squadron
        // doesn't pile redundant missiles onto a plane that is already engaged (the
        // "networked fire control" effect). The picture is the faction-wide
        // AlliedEngagedTargets: with a data link that is every ally's live long-range
        // shots (so a mate's engagement blocks us), and without one it is our own shots
        // (so we still don't double-tap a target we already have a missile on). Short-range
        // IR is unaffected (a different weapon, close in). The engagement clears the moment
        // the missile resolves (hit, miss, or expired), so a failed shot frees the target
        // for re-engagement.
        if (type.IsRadarGuided && Aircraft.AlliedEngagedTargets.Contains(c.TargetId))
            return false;
        // The no-escape zone: the range within which the missile can close on a fleeing
        // target before it runs out of energy. Beyond it the missile expires short of the
        // target (it can't catch one that is moving away), so the launch is a waste of a
        // missile. The pilot only launches inside it, using the target's estimated radial
        // velocity (honest sensing). A target that is not fleeing (radial ≤ 0) imposes no
        // extra constraint — the full launch range applies.
        var toTarget = c.EstimatedPosition - Aircraft.Pos;
        var fleeing = Math.Max(0.0, Vec3.Dot(c.EstimatedVelocity, toTarget.Normalized));
        var noEscape = type.MaxRange * (1.0 - fleeing / Math.Max(1.0, type.Speed));
        // The pilot's launch aggressiveness scales the launch range: a conservative pilot
        // (LaunchRangePct < 1) waits until the target is closer than the full envelope
        // before firing, trading reach for a better shot. The no-escape zone still applies
        // on top (a fleeing target shrinks the usable range regardless of aggressiveness).
        var maxLaunch = Math.Min(type.LaunchRange * LaunchRangePct, Math.Max(0.0, noEscape));
        return dist < maxLaunch;
    }

    /// <summary>
    /// Pick the best available missile for a contact, or null. Prefers the longest-range
    /// weapon in envelope (beyond-visual-range ARH first), then medium (SARH), then short (IR)
    /// — the loadout's carried missiles sorted by launch range, first one in envelope.
    /// </summary>
    private MissileType? ChooseWeapon(Contact c, double dist)
    {
        var aspect = AspectToContact(c);
        return Aircraft.Loadout.Missiles
            .Where(ml => InEnvelope(ml.Type, c, dist, aspect))
            .OrderByDescending(ml => ml.Type.LaunchRange)
            .Select(ml => ml.Type)
            .FirstOrDefault();
    }

    /// <summary>Whether a contact is inside any weapon envelope (using the sensor estimate).</summary>
    private bool InWeaponEnvelope(Contact c)
    {
        var a = Aircraft;
        var dist = (c.EstimatedPosition - a.Pos).Length;
        var aspect = AspectToContact(c);
        return a.Loadout.Missiles.Any(ml => InEnvelope(ml.Type, c, dist, aspect))
            || (a.Loadout.GunAmmo > 0 && dist < 1_500 && aspect < 0.55);
    }

    private double AspectToContact(Contact c)
    {
        var a = Aircraft;
        var toContact = Vec3.HeadingOf(c.EstimatedPosition - a.Pos);
        return Math.Abs(MathUtil.WrapAngle(toContact - a.Heading));
    }

    /// <summary>
    /// Acquire a target from the sensor picture: prefer the squadron leader's current
    /// target if it is detected, otherwise the best (highest-quality) detected enemy.
    /// Only enemies actually seen by the sensors are eligible — no god view.
    /// </summary>
    private Aircraft? AcquireTarget(BattleSimulation sim)
    {
        var a = Aircraft;

        var leader = Squadron.Leader;
        if (leader != null && leader.Id != a.Id)
        {
            var lp = sim.GetPilot(leader.Id);
            if (lp != null && lp.TargetId.HasValue)
            {
                var lt = sim.GetAircraft(lp.TargetId.Value);
                if (lt is { Alive: true } && lt.Faction != a.Faction && ContactFor(lt.Id) != null)
                    return lt;
            }
        }

        Contact? best = null;
        foreach (var c in a.Contacts)
        {
            var e = sim.GetAircraft(c.TargetId);
            if (e is not { Alive: true } || e.Faction == a.Faction) continue;
            if (best == null || c.Quality > best.Quality ||
                (Math.Abs(c.Quality - best.Quality) < 0.05 && c.Range < best.Range))
            {
                best = c;
            }
        }

        return best != null ? sim.GetAircraft(best.TargetId) : null;
    }

    /// <summary>Pure-pursuit navigation with a lead, writing the control commands.</summary>
    private void NavigateTo(Vec3 dest, double dt)
    {
        var a = Aircraft;
        var dx = dest.X - a.Pos.X;
        var dy = dest.Y - a.Pos.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);

        // On top of the destination there is no bearing to steer to; hold heading
        // (Atan2(0,0) would otherwise snap the nose to north).
        var desired = dist > 1 ? Math.Atan2(dx, dy) : a.Heading;
        var err = MathUtil.WrapAngle(desired - a.Heading);
        TurnCommand = MathUtil.Clamp(err * 1.6, -MaxTurn, MaxTurn);
        ClimbCommand = MathUtil.Clamp((dest.Z - a.Altitude) * 0.08, -120, 120);
        a.Throttle = dist > 2_000 ? 1.0 : 0.6;
        a.Afterburner = dist > 10_000 && a.Fuel > a.Model.FuelReserve * 3;
    }

    /// <summary>
    /// The final approach: a controlled flare-down onto the base. Steer to align with the
    /// base, descend at a slow, steady rate, and slow the airframe (low throttle, no
    /// afterburner, wings level). The descent is gentle enough that the touchdown is a
    /// safe landing (the flight model retires the jet as <see cref="Aircraft.Landed"/>)
    /// rather than a crash. The terrain-avoidance pull-up is suppressed while
    /// <see cref="Aircraft.Landing"/> is set, so the jet is allowed to reach the ground.
    /// </summary>
    private void FlareDown(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        // Steer gently toward the base (the jet is already close, so a light correction
        // keeps it on the touchdown point without burning all the excess power in a turn).
        var dx = TaskPoint.X - a.Pos.X;
        var dy = TaskPoint.Y - a.Pos.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > 1)
        {
            var desired = Math.Atan2(dx, dy);
            var err = MathUtil.WrapAngle(desired - a.Heading);
            TurnCommand = MathUtil.Clamp(err * 0.8, -MaxTurn * 0.5, MaxTurn * 0.5);
        }
        else
        {
            TurnCommand = 0;
        }
        ClimbCommand = -50;  // a steady, controlled descent (m/s)
        a.Throttle = 0.6;    // military power: enough excess power for a stable descent
        a.Afterburner = false;
        RollCommand = 0;     // wings level
    }

    /// <summary>
    /// Hold station by flying a circle around <paramref name="center"/>. A jet cannot
    /// hover, so "loiter" / "search" means a steady turn, not sitting still. The turn
    /// rate is derived from the desired circle radius so the bank (and G-load) stays
    /// moderate. If the circle would carry us near the map edge, break out and head back
    /// into the area instead.
    /// </summary>
    private void LoiterCircle(BattleSimulation sim, Vec3 center, double dt)
    {
        var a = Aircraft;

        // Near/over the edge: abandon the circle and fly back into the map.
        var margin = 2_000;
        var nearEdge = a.Pos.X < margin || a.Pos.X > sim.Area.Width - margin ||
                       a.Pos.Y < margin || a.Pos.Y > sim.Area.Depth - margin;
        if (nearEdge)
        {
            NavigateTo(sim.Area.Center, dt);
            return;
        }

        // Steady turn for a circle of the desired radius: ω = v / r.
        const double circleRadius = 2_500; // m
        var v = Math.Max(1.0, a.Airspeed);
        TurnCommand = MathUtil.Clamp(v / circleRadius, -MaxTurn, MaxTurn);
        ClimbCommand = MathUtil.Clamp((center.Z - a.Altitude) * 0.05, -60, 60);
        a.Throttle = 0.6;
        a.Afterburner = false;
    }

    /// <summary>
    /// Lead the (estimated) target to an intercept point. Uses only the sensor contact
    /// (estimated position + velocity) — no god view of the target's true state.
    /// </summary>
    private Vec3 InterceptPoint(Contact c)
    {
        var a = Aircraft;
        var dist = (c.EstimatedPosition - a.Pos).Length;
        var closing = Math.Max(100, a.Speed + c.EstimatedVelocity.Length * 0.5);
        var tGo = dist / closing;
        return c.EstimatedPosition + c.EstimatedVelocity * tGo;
    }

    private bool CloseEnough(Vec3 p, double r)
    {
        var a = Aircraft;
        var dx = p.X - a.Pos.X;
        var dy = p.Y - a.Pos.Y;
        var dh = p.Z - a.Altitude;
        return Math.Sqrt(dx * dx + dy * dy + dh * dh) < r;
    }
}
