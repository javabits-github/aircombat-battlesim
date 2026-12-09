using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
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
/// The kinds of discrete tactical decision the pilot can make. Each is edge-triggered (it
/// fires on a rising edge of its triggering condition) and, when <see cref="Pilot.ReactionTime"/>
/// is positive, is held by the reaction gate for the pilot's reaction time before it is
/// applied. Continuous safety responses and navigation are not decisions and are never gated.
/// </summary>
internal enum PendingKind
{
    /// <summary>No pending decision.</summary>
    None,
    /// <summary>Enter <see cref="PilotState.Evade"/> (a new inbound missile).</summary>
    Evade,
    /// <summary>Break away from a tracking SAM site (RWR alerting, inside its launch envelope).</summary>
    SamBreak,
    /// <summary>Return to base (fuel below the distance-aware bingo level).</summary>
    Rtb,
    /// <summary>Enter <see cref="PilotState.Attack"/> (a target entered the weapon envelope).</summary>
    EnterAttack,
    /// <summary>Disengage to <see cref="PilotState.Reform"/> (the attack no longer makes sense).</summary>
    Disengage,
    /// <summary>
    /// A generic resume transition (Loiter→Engage leader resume, Reform→Engage/Loiter,
    /// Escort→Loiter): re-validated as "we have not already moved on".
    /// </summary>
    StateChange,
    /// <summary>Start a combat maneuver (combat spread, break, scissors, Thach weave, …).</summary>
    Maneuver,
}

/// <summary>
/// A discrete decision held by the reaction gate: what the pilot wants to do, plus the
/// minimal data needed to re-validate it on the gate's expiry and to apply it. The
/// <see cref="ToState"/> / <see cref="Maneuver"/> fields are only meaningful for the
/// matching <see cref="Kind"/>.
/// </summary>
internal readonly struct PendingDecision
{
    /// <summary>What kind of decision this is.</summary>
    public readonly PendingKind Kind;
    /// <summary>The target state (for the state-change kinds: Evade, Rtb, EnterAttack, Disengage).</summary>
    public readonly PilotState ToState;
    /// <summary>The state the pilot was in when the decision was armed (for the Maneuver re-validation).</summary>
    public readonly PilotState FromState;
    /// <summary>The maneuver to start (for the Maneuver kind).</summary>
    public readonly ManeuverKind Maneuver;
    /// <summary>The maneuver's reference point (for the Maneuver kind).</summary>
    public readonly Vec3? ManeuverRef;
    /// <summary>The maneuver's reference velocity estimate (for the Maneuver kind).</summary>
    public readonly Vec3 ManeuverRefVel;
    /// <summary>The maneuver's side (for the Maneuver kind).</summary>
    public readonly int ManeuverSide;
    /// <summary>Whether the maneuver was started by the defensive trigger (for the Maneuver kind).</summary>
    public readonly bool ManeuverIsDefense;
    /// <summary>The target to adopt (for the EnterAttack kind; null = keep the current target).</summary>
    public readonly int? TargetId;

    public PendingDecision(PendingKind kind, PilotState toState, PilotState fromState,
        ManeuverKind maneuver, Vec3? maneuverRef, int maneuverSide, int? targetId = null,
        Vec3? maneuverRefVel = null, bool maneuverIsDefense = false)
    {
        Kind = kind;
        ToState = toState;
        FromState = fromState;
        Maneuver = maneuver;
        ManeuverRef = maneuverRef;
        ManeuverRefVel = maneuverRefVel ?? Vec3.Zero;
        ManeuverSide = maneuverSide;
        ManeuverIsDefense = maneuverIsDefense;
        TargetId = targetId;
    }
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
    /// Create the pilot and its radio step (Q5). The radio collaborator is created here (not
    /// in a field initializer, where <c>this</c> is unavailable) and holds a reference back to
    /// this pilot to read its live <see cref="State"/> / <see cref="Aircraft"/> /
    /// <see cref="Squadron"/>. The init properties are set after the constructor body runs,
    /// but <see cref="PilotRadio"/> only stores the reference here — it reads them at call
    /// time, once the pilot is fully constructed.
    /// </summary>
    public Pilot() => _radio = new(this);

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

    /// <summary>
    /// The pilot's reaction time (seconds): the delay between *perceiving* a new tactical
    /// situation (a new inbound missile, a tracking SAM, a target entering the weapon
    /// envelope, a head-on aircraft, …) and *acting* on it. Models human reaction/response
    /// time — a pilot does not snap to a new threat the same tick it appears.
    ///
    /// <para>Only <b>discrete</b> decisions are delayed (state transitions, maneuver starts,
    /// the SAM break-away). <b>Continuous</b> safety responses (terrain-avoidance pull-up,
    /// stall recovery, altitude hold, map-boundary) and navigation run every tick, so no new
    /// crash risk is introduced. While the reaction gate is armed the pilot keeps flying its
    /// current plan; on expiry the pending decision is re-validated and applied only if it is
    /// still warranted (e.g. it will not evade a missile that was already destroyed).</para>
    ///
    /// <para>The delay is <b>scaled per decision kind</b> (see <see cref="ReactionDelay"/>):
    /// trained reflexes are much faster than deliberate tactical decisions. A missile-approach
    /// warning to break is a reflex (25% of this value → 0.25–0.75 s for the 1–3 s range),
    /// a SAM break-away is 35%, and everything else (attack entry/disengage, RTB, a new
    /// maneuver) uses the full value. A 1–3 s "reaction" to an inbound missile would be
    /// physically absurd: at 250 m/s closure it is 250–750 m of fly-out, often inside the
    /// missile's lethal envelope.</para>
    ///
    /// <para>Defaults to <c>0</c> (no delay) so a directly-constructed pilot behaves exactly
    /// as before; <see cref="Scenario.Build"/> derives a skill-scaled 1–3 s value for real
    /// battles (a top-skill pilot reacts in ~1 s, a poor one in ~3 s). The base value is a
    /// pure function of skill; at arm time the gate stretches it by the workload factor
    /// (T3.1b) and the reaction-time variance (T3.1c) — both deterministic for a given
    /// seed, so the battle stays reproducible.</para>
    /// </summary>
    public double ReactionTime { get; init; } = 0.0;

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
    /// Whether the pilot is unconscious (G-LOC, T3.1a) — blacked out under sustained high
    /// g and out of control. While unconscious the pilot flies level flight only: no
    /// tactics, no reaction gate, no safety overrides — until the load drops and the pilot
    /// regains consciousness.
    /// </summary>
    public bool IsUnconscious => _gloc;
    /// <summary>
    /// The pilot's situational awareness (0..1, 1 = full picture; T3.1b). Decays while an
    /// inbound missile is being evaded (high workload) and recovers when the threat is
    /// gone; a degraded SA slows the reaction gate (trained reflexes degrade less than
    /// deliberate decisions). Settable internally for tests.
    /// </summary>
    public double SituationalAwareness
    {
        get => _sa;
        internal set => _sa = MathUtil.Clamp(value, 0.0, 1.0);
    }
    /// <summary>
    /// The reference point (target/threat position) of the active maneuver, or null. Exposed
    /// so a mate can join an element tactic on the same reference (e.g. a free wingman
    /// joining the leader's combat spread or offensive split).
    /// </summary>
    public Vec3? ManeuverReference => _maneuverRef;
    /// <summary>
    /// The reference's velocity estimate (the sensor/MAW picture) of the active maneuver.
    /// Exposed alongside <see cref="ManeuverReference"/> so a mate joining an element
    /// tactic builds its BFM state on the same (estimated) reference.
    /// </summary>
    public Vec3 ManeuverReferenceVelocity => _maneuverRefVel;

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
    // Launch cooldown (seconds): after firing a missile the pilot cannot fire again until it
    // expires (skill-scaled 0.5–2.0 s, set in DoAttack). This is a weapon-employment limit,
    // not the decision reaction gate below — the two are deliberately separate.
    private double _launchCooldown;
    // Post-launch afterburner (seconds): after firing, the pilot cranks (afterburner) for a
    // short window to gain the speed/energy to out-run a counter-attack (T2.1c). Set on a
    // successful launch in DoAttack; decremented each tick in UpdateBody so it expires
    // regardless of state. Applied in DoAttack (crank after the intercept navigation) while
    // the pilot still has the fuel for it.
    private double _postLaunchCrank;
    // How long the post-launch afterburner runs (seconds). A fighter cranks for a few
    // seconds after a launch to build the energy to escape a counter-attack; 15 s is a
    // generous window that covers the post-launch spread + the first counter-attack.
    private const double PostLaunchCrankDuration = 15.0;
    // The reaction gate (see <see cref="ReactionTime"/>): a countdown (seconds) plus the
    // discrete decision it is holding. While armed (> 0) the pilot keeps flying its current
    // plan and applies no new discrete decision; on expiry the pending decision is
    // re-validated and applied only if still warranted. No RNG, so it never shifts the sim's
    // RNG sequence (the battle dynamics stay deterministic).
    private double _reactionGate;
    private PendingDecision? _pending;
    // Whether the SAM break-away is currently engaged (armed or active). Used to detect the
    // rising edge into the break-away so the reaction gate is armed once, not every tick the
    // RWR stays alerting.
    private bool _samBreakEngaged;
    // G-LOC (T3.1a): the pilot's physiological g-limit. _gloc is true while the pilot is
    // unconscious (blacked out under sustained high g); _gExposure accumulates the seconds
    // the load has been above the pilot's (skill-scaled) G-LOC threshold; _glocRecovery
    // accumulates the seconds of comfortable (low) load while unconscious. All pure
    // functions of the load history and dt — no RNG, so the battle stays deterministic.
    private bool _gloc;
    private double _gExposure;
    private double _glocRecovery;
    // SA (T3.1b): the pilot's situational awareness (0..1, 1 = full picture). Under high
    // workload — an inbound missile (the pilot is evading) — it decays; when the threat is
    // gone it recovers. A degraded SA slows the pilot's reactions (the reaction gate,
    // T1.4, applies a per-kind workload factor). The sustained-G cost of hard turns is the
    // G-LOC model's (T3.1a); SA is the cognitive cost of threat overload. A pure function
    // of the workload history and dt — no RNG, so the battle stays deterministic.
    private double _sa = 1.0;
    // The current weather sensor factor (updated each tick from the sim's weather). The
    // pilot's own radar range is Model.RadarRange * this; it is the reference for the
    // sensor-range launch gate (honest sensing: the pilot knows its own radar, not the
    // target's RCS or jamming state). Defaults to 1.0 (clear) so a gate check that runs
    // before the first tick (e.g. during order processing in Build) is still sound.
    private double _sensorFactor = 1.0;
    // The current weather (updated each tick from the sim). The launch envelope (T2.1b)
    // needs the sea-level density (hence the drag, hence the energy-limited range), so the
    // pilot keeps a reference to the sim's weather for the range estimate. Defaults to
    // clear so a gate check that runs before the first tick (e.g. during order processing
    // in Build) is still sound.
    private Weather _weather = Weather.Clear();
    // Jammer scheduling (T3.2(b)): the quiet window. While a radar threat is present
    // (an RWR alert, a ground-RWR alert, or an inbound missile) the pilot keeps the
    // jammer on; after the last warning it stays on for <see cref="JammerHoldTime"/>,
    // then goes dark. The window bridges the 3 s coast gap of the RWR picture (a track
    // coasts for up to 3 s after its last fix): without it the jammer would blink off in
    // the coast gap and let the enemy radar re-acquire unjammed. A pure function of the
    // warning history and dt — no RNG, so the battle stays deterministic.
    private double _jammerHold;
    // How long (s) the pilot keeps the jammer on after the last radar warning.
    private const double JammerHoldTime = 5.0;
    // SEAD (T3.2(c)): per-emitter ARM launch cooldown. After the pilot launches an ARM at a
    // ground emitter, it does not re-launch at that same emitter until this expires (enough
    // time for the ARM to reach it and hit or miss). Keyed by emitter id; pure bookkeeping
    // (no RNG), so the battle stays deterministic.
    private readonly Dictionary<int, double> _seadCooldown = new();
    // How long (s) the pilot waits before re-launching an ARM at the same emitter.
    private const double SeadCooldown = 20.0;

    // Active combat-maneuver execution state (see <see cref="BfmController"/>). The pilot
    // selects a maneuver for the current tactical situation; the closed-loop controller
    // computes its commands from the live BFM state and ends it when the geometry/energy
    // condition that triggered it no longer holds (the old fixed duration is a safety cap),
    // then the pilot returns to the normal state logic.
    private ManeuverKind _maneuver = ManeuverKind.None;
    private Vec3? _maneuverRef;
    // The reference's velocity estimate (honest sensing: the sensor/MAW picture at start).
    private Vec3 _maneuverRefVel;
    private int _maneuverSide;
    private double _maneuverTime;
    // The BFM state at the maneuver's first tick — the geometry it was started against,
    // which the exit rules measure the change from (T2.5c).
    private BfmState _maneuverStart;
    // Whether this maneuver was started by the defensive trigger (T2.5d) — the reference
    // is an aircraft in our rear hemisphere, not an inbound missile. The scissors family's
    // exit rule uses this to apply the trigger-complement exit only in that context (a
    // missile on the side keeps the pure swing-around exit, so a just-behind-the-beam
    // missile cannot end the turn after the minimum duration and make it flap).
    private bool _maneuverIsDefense;

    // Radio / communications state (Q5: split into <see cref="PilotRadio"/>). The pilot
    // reports only what its own sensors + data link show (honest sensing); the calls are a
    // pure function of the (deterministic) state (no RNG), so they never shift the sim's
    // RNG sequence (the battle dynamics are unchanged). The radio step runs after the state
    // settles (see Update); DoAttack reports its launch / gun-fire actions to it.
    private readonly PilotRadio _radio;
    // The maneuver that began this tick (set in StartManeuver on the rising edge — the
    // maneuver was None before — and cleared each tick in Update). Drives the Maneuver
    // event so a maneuver is logged once when it starts, not every tick it runs. No RNG,
    // so it never shifts the sim's RNG sequence (the battle dynamics are unchanged).
    private ManeuverKind? _maneuverStartedThisTick;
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
    // The minimum (MAW-estimated) missile speed (m/s) at which the F-pole is reliable (T2.1c).
    // The MAW's velocity estimate converges to the true speed over a few ticks; a fresh fix
    // reads ~0, so below this threshold the MAW has not converged and the pilot falls back
    // to the usual (aspect/range/speed/altitude) evasion selection.
    private const double MinReliableMissileSpeed = 100.0;
    // G-LOC (T3.1a): sustained load above the pilot's threshold for this long (s) blacks
    // the pilot out. A trained pilot can ride out a single hard maneuver (a 3 s break is
    // ~3 s of over-threshold load) without blacking out; this is the exposure that finally
    // takes them — a sustained 8 s scissors, or a few hard turns in a row with little
    // recovery between. (Real G-LOC at 9 g takes ~5–10 s for an untrained pilot.)
    private const double GLocBlackoutTime = 5.0;
    // The load (g) below which an unconscious pilot recovers consciousness. Comfortable
    // flight — while the load is above this the pilot is still pulling and stays out.
    private const double GLocRecoveryG = 4.0;
    // The time constant (s) of the exposure decay when the load is below the threshold:
    // a pilot who stops pulling regains their tolerance over a couple of seconds (the
    // exposure decays rather than resetting, so a pilot who has been pulling hard is
    // closer to the edge when the next turn comes).
    private const double GLocExposureDecayTau = 2.0;
    // SA (T3.1b): the time (s) for situational awareness to fully degrade under continuous
    // high workload (an inbound missile being evaded), and to fully recover once the threat
    // is gone. Recovery is faster than decay: a pilot whose missile dies re-looks around
    // and regains the picture quicker than it took to lose it — a 45 s evade degrades SA
    // fully, and a 15 s lull restores it. (Tuned so a fatigued pilot is noticeably slower
    // at tactics without stalling the battle: the gate re-validates pending decisions on
    // expiry, so an over-strong factor makes every attack entry expire stale and kills
    // lethality.)
    private const double SaDecayTime = 45.0;
    private const double SaRecoveryTime = 15.0;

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
        // A new order supersedes any pending (delayed) decision too: the pilot complies
        // with the order immediately, and a stale decision must not re-apply on the gate's
        // expiry and override the order. Freeing the gate lets the pilot react to new
        // threats right away.
        _reactionGate = 0;
        _pending = null;
    }

    private PilotState EnterEngage(BattleSimulation sim)
    {
        // A player-issued "engage target X" names a specific target (L6): adopt it if we
        // can see it (and it's an enemy), otherwise fall back to the usual acquisition.
        if (Squadron.Order.TargetId is { } orderedId)
        {
            // Q4: adopt the ordered target only if we actually hold a contact on it. Contacts
            // are enemies-only and a dead target's track drops, so a contact implies (alive,
            // enemy) — no truth read needed.
            var c = ContactFor(orderedId);
            if (c != null)
            {
                TargetId = orderedId;
                return InWeaponEnvelope(c) ? PilotState.Attack : PilotState.Engage;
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
            a.RadarOn = false; // a grounded or destroyed jet does not transmit
            a.JammerOn = false; // ... and it stops jamming
            return;
        }

        var prevState = State;
        _radio.BeginTick(); // reset the per-tick radio edges; DoAttack records this tick's actions
        _maneuverStartedThisTick = null; // reset; StartManeuver sets it if a maneuver begins
        UpdateBody(sim, dt);
        // Emission control (T2.4b): a stealth airframe flies silent — radar off — except
        // while actually attacking, when the pilot turns it on to get a fire-control fix
        // and launch. Non-stealth airframes keep the radar on at all times (the
        // expression is a no-op for them). The sensors, the RWR picture, and the jammer
        // gate read this with a one-tick lag (they run earlier in the tick), the same
        // deliberate-lag pattern as the jammer read.
        a.RadarOn = !a.Model.Stealth || State == PilotState.Attack;
        // Jammer scheduling (T3.2(b)): the pilot drives the jammer — it transmits while
        // a radar threat is present (an RWR alert, a ground-RWR alert, or an inbound
        // missile) and keeps transmitting for a quiet window after the last warning,
        // then goes dark. The EW suite applies the emission discipline on top (a silent
        // stealth jet keeps its jammer dark; an inbound missile overrides it) and reads
        // this decision with a one-tick lag (the suites run earlier in the tick), the
        // same deliberate-lag pattern as RadarOn. Like the countermeasures, the
        // scheduling runs even while the pilot is unconscious: the jammer is a
        // semi-automatic defense, and an unconscious pilot's last intent decays via the
        // quiet window rather than latching on forever.
        var ew = sim.GetEwSuite(a.Id);
        var threat = (ew?.RwrAlert ?? false) || (ew?.GroundRwrAlert ?? false)
                     || (ew?.InboundMissile ?? null) != null;
        _jammerHold = threat ? JammerHoldTime : Math.Max(0.0, _jammerHold - dt);
        a.JammerOn = a.Model.JammerRange > 0 && _jammerHold > 0;
        // SEAD (T3.2(c)): a side action — if the RWR reports a ground emitter tracking us and
        // we carry an ARM, launch one at it (per-emitter cooldown). It does not change the
        // pilot's state or target; the air task continues. Runs even mid-engagement, like a
        // real SEAD aircraft that carries ARMs alongside its air-to-air load.
        TrySead(sim);
        // If the jet left the Rtb state mid-flare-down (e.g. an inbound missile triggered
        // an evade), cancel the landing so the terrain-avoidance pull-up is restored — a
        // jet that is not on a controlled approach must not be allowed to reach the ground.
        if (State != PilotState.Rtb)
            a.Landing = false;
        _radio.Call(sim, prevState);
        // Maneuver: a maneuver began this tick (rising edge) → log it once.
        if (_maneuverStartedThisTick is { } m)
            sim.RaiseEvent(SimEventType.Maneuver, $"{a.Callsign} begins {m}");
        _radio.EndTick(a); // remember last tick's values for next tick's edge detection
    }

    // --- Reaction gate (see <see cref="ReactionTime"/>) ---------------------------------
    // Discrete, edge-triggered decisions are held here for the pilot's reaction time before
    // they apply; on expiry they are re-validated and applied only if still warranted.
    // Continuous safety (terrain/stall/altitude) and navigation are never gated.

    /// <summary>Whether the reaction gate is free (no pending decision being held).</summary>
    private bool GateFree => _reactionGate <= 0;

    /// <summary>
    /// The urgency of a pending decision (lower = more urgent). A new decision preempts a
    /// pending one only if it is more urgent: a low-priority pending decision (e.g. a
    /// combat spread) must not block a new inbound missile (an evade).
    /// </summary>
    private static int Priority(PendingKind kind) => kind switch
    {
        PendingKind.Evade => 0,
        PendingKind.SamBreak => 1,
        PendingKind.Rtb => 2,
        PendingKind.EnterAttack => 3,
        PendingKind.Disengage => 3,
        PendingKind.StateChange => 4,
        _ => 5, // Maneuver
    };

    /// <summary>
    /// The delay the reaction gate applies to <paramref name="kind"/>: the per-kind reflex
    /// fraction (see <see cref="KindFraction"/>) times the pilot's workload factor (see
    /// <see cref="SaFactor"/>). A missile-approach warning to break (25%) and a SAM
    /// break-away (35%) are trained reflexes — a pilot who took 1–3 s to react to an inbound
    /// missile would fly into it; attack entry/disengage, RTB, and maneuver starts are
    /// deliberate decisions and use the full value. A degraded SA (T3.1b) stretches the
    /// delay — reflexes only mildly, deliberate decisions more. A pure function of the
    /// pilot's <see cref="ReactionTime"/>, the decision kind, and the current SA (no RNG),
    /// so the battle stays deterministic. <see cref="ArmGate"/> then stretches the delay
    /// by the pilot's reaction-time variance (T3.1c, <see cref="ReactionVariance"/>) at
    /// arm time. Internal for tests.
    /// </summary>
    internal double ReactionDelay(PendingKind kind) =>
        ReactionTime * KindFraction(kind) * SaFactor(kind);

    /// <summary>
    /// The per-kind reflex fraction of <see cref="ReactionTime"/> (T1.4): a missile-approach
    /// warning to break is a trained reflex (25%) and a SAM break-away is 35%; deliberate
    /// tactical decisions (attack entry, disengage, RTB, a state change, a new maneuver)
    /// use the full value.
    /// </summary>
    private static double KindFraction(PendingKind kind) => kind switch
    {
        PendingKind.Evade => 0.25,
        PendingKind.SamBreak => 0.35,
        _ => 1.0,
    };

    /// <summary>
    /// The workload factor (T3.1b): how much the pilot's degraded situational awareness
    /// (<see cref="SituationalAwareness"/>) slows this kind of decision. Trained reflexes
    /// (evade, SAM break) degrade only mildly — ×1.5 at fully degraded SA; deliberate
    /// decisions degrade more strongly — ×2. A fatigued pilot who has been evading inbound
    /// missiles for a minute or so thinks slowly about tactics, but the trained
    /// missile-break reflex stays mostly sharp. At full SA the factor is 1 for every kind
    /// (the T1.4 behaviour, unchanged). A pure function of the SA and the decision kind
    /// (no RNG).
    /// </summary>
    private double SaFactor(PendingKind kind)
    {
        var saLoss = 1.0 - _sa;
        return 1.0 + saLoss * (kind is PendingKind.Evade or PendingKind.SamBreak ? 0.5 : 1.0);
    }

    // Reaction variance (T3.1c): a poor pilot is not only slow but inconsistent — their
    // reaction time varies from decision to decision. The max spread at skill 0; the
    // spread shrinks linearly to zero at skill 1 (a top-skill pilot is exactly on time).
    // Trained reflexes vary half as much as deliberate decisions.
    private const double ReactionVarianceDeliberate = 0.30;
    private const double ReactionVarianceReflex = 0.15;

    /// <summary>
    /// The reaction-time variance factor (T3.1c): a uniform draw from the battle RNG
    /// (<see cref="BattleSimulation.Rng"/>) in [1 − spread, 1 + spread], where the spread
    /// is (1 − skill) times the kind's max variance — a skill-0 pilot varies by up to
    /// ±30% on a deliberate decision (±15% on a trained reflex); a top-skill pilot is
    /// exactly on time (no variance, and no RNG draw). <see cref="ArmGate"/> multiplies
    /// the delay by this once per armed decision, so the battle stays deterministic
    /// (same seed ⇒ same draws ⇒ same battle). Internal for tests.
    /// </summary>
    internal double ReactionVariance(BattleSimulation sim, PendingKind kind)
    {
        var spread = (1.0 - Aircraft.Skill) * (kind is PendingKind.Evade or PendingKind.SamBreak
            ? ReactionVarianceReflex
            : ReactionVarianceDeliberate);
        if (spread <= 0) return 1.0; // a top-skill pilot is exactly on time
        return 1.0 + (sim.Rng.NextDouble() * 2 - 1) * spread;
    }

    /// <summary>
    /// Arm the reaction gate with <paramref name="d"/>. If the decision's delay (see
    /// <see cref="ReactionDelay"/>) is zero the decision applies immediately (the pre-delay
    /// behaviour); otherwise it is held for that delay, stretched by the pilot's
    /// reaction-time variance (see <see cref="ReactionVariance"/>). A pending decision is
    /// replaced only by a strictly more urgent one (see <see cref="Priority"/>); an
    /// equally- or less-urgent decision is ignored (the pilot is already "thinking" about
    /// something at least as important) — the check runs before the variance draw, so a
    /// re-trigger of what is already pending consumes no RNG. Re-triggering the same
    /// decision does not reset its timer.
    /// </summary>
    private void ArmGate(BattleSimulation sim, PendingDecision d)
    {
        if (_pending is { } p && Priority(d.Kind) >= Priority(p.Kind))
            return; // already holding something at least as urgent — no new decision, no draw
        var delay = ReactionDelay(d.Kind);
        if (delay <= 0)
        {
            Apply(sim, d);
            return;
        }
        _pending = d;
        _reactionGate = delay * ReactionVariance(sim, d.Kind);
    }

    /// <summary>
    /// Tick the reaction gate down; on expiry re-validate the pending decision and apply
    /// it only if it is still warranted. Called at the start of <see cref="UpdateBody"/>
    /// so an expired decision applies before the branches / state machine run.
    /// </summary>
    private void TickGate(BattleSimulation sim, double dt)
    {
        if (_reactionGate <= 0) return;
        _reactionGate -= dt;
        if (_reactionGate > 0) return;
        var d = _pending;
        _pending = null;
        _reactionGate = 0;
        if (d is { } decision && Revalidate(sim, decision))
            Apply(sim, decision);
    }

    // --- G-LOC (T3.1a): the pilot's physiological g-limit ----------------------------
    //
    // Sustained high load blacks the pilot out. Above the pilot's (skill-scaled) G-LOC
    // threshold an exposure clock accumulates; after <see cref="GLocBlackoutTime"/> of
    // sustained over-threshold load the pilot loses consciousness and is out of control
    // (level flight only) until the load has been comfortably low for the recovery time.
    // The whole model is a pure function of the load history and dt (no RNG), so the
    // battle stays deterministic. The threshold spans the untrained-pilot G-LOC range:
    // 9 g for a top-skill pilot, 7 g for a poor one.

    /// <summary>
    /// The sustained load factor (g) above which this pilot's G-LOC exposure accumulates:
    /// 9 g for a top-skill pilot down to 7 g for a poor one (the untrained G-LOC range).
    /// A pure function of skill, no RNG.
    /// </summary>
    public double GLocThreshold => 9.0 - 2.0 * (1.0 - Aircraft.Skill);

    /// <summary>
    /// How long (s) an unconscious pilot stays out of control once the load drops to a
    /// comfortable level: 4 s for a poor pilot, 2 s for a top-skill one ("a few seconds").
    /// A pure function of skill, no RNG.
    /// </summary>
    public double GLocRecoveryTime => 4.0 - 2.0 * Aircraft.Skill;

    /// <summary>
    /// Advance the G-LOC state by one tick: accumulate exposure while the load is above
    /// the threshold (blackout after <see cref="GLocBlackoutTime"/> of sustained load),
    /// or accumulate recovery while unconscious under a comfortable load (wake up after
    /// <see cref="GLocRecoveryTime"/>). Called at the top of <see cref="UpdateBody"/>; the
    /// caller issues level flight while <see cref="IsUnconscious"/>.
    /// </summary>
    private void UpdateGLoc(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        var g = a.LoadFactor;
        if (_gloc)
        {
            // Unconscious: consciousness returns only while the load is comfortably low.
            // Pulling up again before the recovery completes restarts the recovery (a
            // real G-LOC re-blacks-out on a second pull).
            if (g < GLocRecoveryG)
            {
                _glocRecovery += dt;
                if (_glocRecovery >= GLocRecoveryTime)
                {
                    _gloc = false;
                    _gExposure = 0;
                    _glocRecovery = 0;
                    sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} regains consciousness");
                }
            }
            else
            {
                _glocRecovery = 0;
            }
            return;
        }
        if (g > GLocThreshold)
        {
            _gExposure += dt;
            if (_gExposure >= GLocBlackoutTime)
            {
                _gloc = true;
                _glocRecovery = 0;
                sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} blacks out (G-LOC)");
            }
        }
        else
        {
            // The tolerance recovers when the load drops: the exposure decays (it does
            // not reset, so a pilot who has been pulling hard is closer to the edge when
            // the next turn comes).
            _gExposure *= Math.Exp(-dt / GLocExposureDecayTau);
        }
    }

    // --- SA (T3.1b): situational awareness under workload -----------------------------
    //
    // A pilot who has been evading inbound missiles for a while loses the picture: their
    // situational awareness degrades, and they react more slowly. High workload — an
    // inbound missile being evaded — decays SA; when the threat is gone (inbound, reform,
    // loiter, escort) it recovers. The sustained-G cost of hard turns is the G-LOC model's
    // (T3.1a); SA is the cognitive cost of threat overload. An unconscious (G-LOC) pilot
    // is out of control and not working, so their SA recovers while they are out. The
    // effect on the reaction gate is per-kind (T1.4's model, extended): trained reflexes
    // degrade only mildly (×1.5 at zero SA), deliberate tactical decisions more (×2). The
    // whole model is a pure function of the workload history and dt (no RNG), so the
    // battle stays deterministic.

    /// <summary>
    /// Advance the situational-awareness state by one tick: decay while an inbound missile
    /// is being evaded (high workload) or recover when the threat is gone. Called at the
    /// top of <see cref="UpdateBody"/> (after <see cref="UpdateGLoc"/>, so an unconscious
    /// pilot counts as not working); the reaction gate reads the result when it arms a
    /// decision.
    /// </summary>
    private void UpdateSa(BattleSimulation sim, double dt)
    {
        var working = !_gloc && State == PilotState.Evade;
        _sa = working
            ? Math.Max(0.0, _sa - dt / SaDecayTime)
            : Math.Min(1.0, _sa + dt / SaRecoveryTime);
    }

    /// <summary>
    /// Re-validate a pending decision against the current sensor picture: the pilot applies
    /// it only if its trigger still holds (it will not evade a missile that was destroyed
    /// during the reaction window, nor break from a radar that stopped tracking, …).
    /// </summary>
    private bool Revalidate(BattleSimulation sim, PendingDecision d)
    {
        var a = Aircraft;
        return d.Kind switch
        {
            PendingKind.Evade =>
                (sim.GetEwSuite(a.Id)?.InboundMissile ?? sim.IncomingMissileOn(a.Id)) != null,
            PendingKind.SamBreak => SamBreakWarranted(sim) != null,
            PendingKind.Rtb => a.Fuel < BingoFuel(sim) || a.Integrity < AbortIntegrity, // T4.3(c): a damage abort stays warranted (integrity only falls)
            PendingKind.EnterAttack =>
                (d.TargetId ?? TargetId) is { } tid && ContactFor(tid) is { } c && InWeaponEnvelope(c),
            PendingKind.Disengage => DisengageWarranted(sim),
            // A resume transition is still warranted only if the pilot is still where the
            // decision was made (no direct state assignment moved it on meanwhile) and has
            // not already reached the destination.
            PendingKind.StateChange => State == d.FromState && State != d.ToState,
            // A maneuver is re-validated against the state it was decided in: if the
            // pilot's state changed in the meantime (an order, a preempting decision) the
            // maneuver is stale and is dropped.
            _ => State == d.FromState,
        };
    }

    /// <summary>Apply a (re-validated) pending decision.</summary>
    private void Apply(BattleSimulation sim, PendingDecision d)
    {
        var a = Aircraft;
        switch (d.Kind)
        {
            case PendingKind.Evade:
                State = PilotState.Evade;
                StateTime = 0;
                ClearManeuver(); // an inbound missile supersedes any attack maneuver
                var threat = sim.GetEwSuite(a.Id)?.InboundMissile ?? sim.IncomingMissileOn(a.Id);
                sim.RaiseEvent(SimEventType.Info,
                    $"{a.Callsign} evades {(threat != null ? threat.Type.Name : "a missile")}");
                break;
            case PendingKind.SamBreak:
                _samBreakEngaged = true; // the branch issues the break-away this tick
                break;
            case PendingKind.Rtb:
                State = PilotState.Rtb;
                StateTime = 0;
                TaskPoint = sim.Area.BasePosition(Squadron.Faction);
                // T4.3(c): name the cause — the fuel call keeps its Fuel event, a damage
                // abort is general information (there is no "damaged" event kind).
                if (a.Fuel < BingoFuel(sim))
                    sim.RaiseEvent(SimEventType.Fuel, $"{a.Callsign} low fuel, returning to base");
                else
                    sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} badly damaged, returning to base");
                break;
            case PendingKind.EnterAttack:
                if (d.TargetId.HasValue) TargetId = d.TargetId;
                State = PilotState.Attack;
                StateTime = 0;
                break;
            case PendingKind.Disengage:
                State = PilotState.Reform;
                StateTime = 0;
                TargetId = null;
                ClearManeuver();
                break;
            case PendingKind.StateChange:
                State = d.ToState;
                StateTime = 0;
                ClearManeuver();
                break;
            case PendingKind.Maneuver:
                BeginManeuver(d.Maneuver, d.ManeuverRef, d.ManeuverSide, d.ManeuverRefVel,
                    d.ManeuverIsDefense);
                break;
        }
    }

    /// <summary>
    /// Transition to <paramref name="to"/> (a discrete decision): a no-op if we are already
    /// there; held for the reaction time if the gate is busy; applied immediately if the
    /// gate is free. <paramref name="kind"/> selects the re-validation and the side effects
    /// (TaskPoint, events, …) applied on the way in.
    /// </summary>
    private void SetState(BattleSimulation sim, PilotState to, PendingKind kind, int? targetId = null)
    {
        if (State == to) return;
        ArmGate(sim, new PendingDecision(kind, to, State, ManeuverKind.None, null, 0, targetId));
    }

    /// <summary>
    /// Whether the SAM break-away is warranted right now: the RWR says an enemy ground radar
    /// is tracking us and we are inside that site's launch envelope. Returns the site and
    /// the RWR's estimated emitter position, or null.
    /// </summary>
    private (SamSite Site, Vec3 Estimate)? SamBreakWarranted(BattleSimulation sim)
    {
        var a = Aircraft;
        var ew = sim.GetEwSuite(a.Id);
        if (ew is not { GroundRwrAlert: true, GroundRwrTrackerId: not null, GroundRwrEstimate: not null })
            return null;
        var site = sim.GetGroundUnit(ew.GroundRwrTrackerId.Value) as SamSite;
        if (site is not { Alive: true } || site.Faction == a.Faction)
            return null;
        var est = ew.GroundRwrEstimate.Value;
        if ((a.Pos - est).Length >= site.Missile.LaunchRange)
            return null;
        return (site, est);
    }

    /// <summary>
    /// SEAD (T3.2(c)): if the aircraft's own radar detects an enemy ground emitter (a radiating
    /// SAM site or radar) inside the ARM's launch envelope and we carry an ARM, launch one at
    /// it — subject to a per-emitter cooldown so we do not spam. The ARM is fire-and-forget:
    /// its seeker homes on the emitter's own radiation (and re-selects the best emitter each
    /// tick), so this is a <i>side action</i> that does not interrupt the pilot's air task (it
    /// keeps its current state and target). The fire gate uses the <i>detected</i> emitter
    /// position (honest sensing: the pilot acts on its radar picture, never on truth).
    ///
    /// The picture is <see cref="Aircraft.GroundContacts"/> — ground emitters the radar
    /// detects — rather than the RWR: this works even while the aircraft is jamming (its
    /// jamming blinds the GROUND radar to it, not the other way round), so a SEAD platform
    /// finds the threat it is there to suppress. Among in-envelope emitters it prefers a SAM
    /// site (the high-value target) over a radar, then the nearest. An unconscious pilot
    /// (G-LOC) does not launch offensive weapons.
    /// </summary>
    private void TrySead(BattleSimulation sim)
    {
        if (IsUnconscious) return;
        var a = Aircraft;
        var type = a.Loadout.GetAntiRadiation();
        if (type is null) return; // no ARM carried — not a SEAD platform

        Contact? best = null;
        var bestScore = double.MaxValue;
        foreach (var c in a.GroundContacts)
        {
            var g = sim.GetGroundUnit(c.TargetId);
            if (g is not { Alive: true } || g.Faction == a.Faction) continue;
            var dist = (c.EstimatedPosition - a.Pos).Length;
            if (dist < 100 || dist > type.LaunchRange) continue; // outside the launch envelope
            var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(c.EstimatedPosition - a.Pos) - a.Heading));
            if (aspect > type.MaxAspect) continue;
            var score = (g is SamSite ? 0.0 : 1e6) + dist; // SAM priority, then nearest
            if (score < bestScore) { best = c; bestScore = score; }
        }
        if (best is null) return;

        var emitterId = best.TargetId;
        if (_seadCooldown.TryGetValue(emitterId, out var until) && sim.Time < until)
            return; // still cooling down on this emitter
        if (sim.Weapons.TryLaunchArm(a, emitterId, best.EstimatedPosition, type))
            _seadCooldown[emitterId] = sim.Time + SeadCooldown;
    }

    /// <summary>
    /// Whether the attack no longer makes sense (the trigger for disengaging to
    /// <see cref="PilotState.Reform"/>): no air-to-air weapons left and close, out of the
    /// weapon envelope and close, or the attack has run long.
    /// </summary>
    private bool DisengageWarranted(BattleSimulation sim)
    {
        var a = Aircraft;
        if (TargetId is not { } tid) return false;
        var contact = ContactFor(tid);
        if (contact == null) return false; // a lost contact ends the attack (see DoAttack)
        var dist = (contact.EstimatedPosition - a.Pos).Length;
        var noWeapons = !a.Loadout.HasAirToAirWeapons;
        var outOfEnvelope = !InWeaponEnvelope(contact);
        return (noWeapons && dist < 2_500) || (outOfEnvelope && dist < 1_500) || StateTime > 45;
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
        if (_launchCooldown > 0) _launchCooldown -= dt;
        if (_postLaunchCrank > 0) _postLaunchCrank -= dt; // expires regardless of state
        // G-LOC (T3.1a): track the pilot's g-exposure before any decision this tick.
        // While unconscious the pilot is out of control: it flies level flight only — no
        // tactics, no reaction gate (a pending decision waits for the pilot to wake), no
        // safety overrides (an unconscious pilot does not pull up; the flight model's own
        // stall dive and terrain rules still apply).
        UpdateGLoc(sim, dt);
        // SA (T3.1b): track the pilot's workload before any decision this tick. An
        // unconscious pilot is out of control (not working), so their SA recovers while
        // they are out; the reaction gate reads the updated SA when it arms a decision.
        UpdateSa(sim, dt);
        if (_gloc)
        {
            TurnCommand = 0;   // wings level
            ClimbCommand = 0;  // level flight
            RollCommand = 0;   // no roll
            return;
        }
        TickGate(sim, dt); // an expired reaction decision applies before the branches run
        // Reset the roll each tick; only an active roll-based maneuver re-sets it.
        RollCommand = 0;
        var w = sim.WeatherAt(a.Pos); // T3.3: the field at the jet's own position/altitude
        _sensorFactor = w.SensorFactor; // keep the sensor-range gate current
        _weather = w; // keep the launch-envelope range estimate current (T2.1b)

        var ew = sim.GetEwSuite(a.Id);

        // 1. Missile inbound (missile-approach warning from the EW suite) overrides everything.
        var threat = ew?.InboundMissile ?? sim.IncomingMissileOn(a.Id);
        if (threat != null)
        {
            if (State != PilotState.Evade)
            {
                // A new inbound missile is a discrete decision: hold it for the reaction
                // time (the pilot keeps its current plan meanwhile). With ReactionTime == 0
                // it applies immediately — the pre-delay behaviour.
                ArmGate(sim, new PendingDecision(PendingKind.Evade, PilotState.Evade, State,
                    ManeuverKind.None, null, 0));
            }
            if (State == PilotState.Evade)
            {
                // X10: evade on the MAW's *estimated* position (bearing + rough range), not
                // the missile's true position — a passive MAW cannot know the missile exactly.
                // (The fallback to the true position only applies to a pilot-less-of-EW-suite
                // aircraft, which the built-in scenarios never create.)
                var estimate = ew?.InboundMissileEstimate ?? threat.Pos;
                DoEvade(sim, estimate, threat, dt);
                ApplyAltitudeSafety(sim); // a low evasion must not dive into the ground
                return;
            }
            // Gated: the pilot has not reacted yet — keep flying the current plan (fall
            // through to the state machine below).
        }

        // Exiting evade once the threat is gone.
        if (State == PilotState.Evade)
        {
            a.Afterburner = false;
            // Q4: the threat persists only while we hold a contact on it — a dead or
            // out-of-range target's contact disappears, so the pilot cannot (and need not)
            // read the target's true Alive state to know the threat is gone.
            var stillThreat = TargetId is { } tid && ContactFor(tid) != null;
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
        //    The break-away is a discrete decision: on its rising edge (RWR alerting +
        //    inside the envelope) it is held for the reaction time and the pilot keeps its
        //    current plan; once engaged it is a continuous command issued every tick while
        //    the RWR stays alerting inside the envelope.
        var samBreak = SamBreakWarranted(sim);
        if (samBreak is { } sb)
        {
            if (!_samBreakEngaged)
                ArmGate(sim, new PendingDecision(PendingKind.SamBreak, State, State,
                    ManeuverKind.None, null, 0));
            if (_samBreakEngaged)
            {
                var away = Vec3.HeadingOf(a.Pos - sb.Estimate);
                var err = MathUtil.WrapAngle(away - a.Heading);
                TurnCommand = MathUtil.Clamp(err * 2.5, -MaxTurn, MaxTurn);
                ClimbCommand = a.Altitude > 12_000 ? -100 : 100; // pop out of the envelope
                a.Throttle = 1.0;
                a.Afterburner = true;
                ApplyAltitudeSafety(sim); // a low break-away must not reach the ground
                return;
            }
            // Gated: the pilot has not reacted yet — keep flying the current plan (fall
            // through to the state machine below).
        }
        else
        {
            _samBreakEngaged = false; // the RWR is quiet, or we left the envelope
        }

        // 2. Return to base — fuel emergency or damage (T4.3c). Fuel: the distance-aware
        // bingo level (the fuel needed to reach base at the current airspeed plus the
        // reserve to hold on arrival; a jet far from base RTBs earlier than one near it).
        // Damage: a badly damaged airframe (Integrity below the abort threshold) ends the
        // sortie — the attrition feed (a wounded pilot flies home and lands instead of
        // keeping the fight, so a faction that bleeds damage runs out of fighters; the
        // battle-end check reads a landed jet as out of the fight). RTB is a discrete decision: held
        // for the reaction time (the pilot keeps its current plan meanwhile); with
        // ReactionTime == 0 it applies immediately.
        if ((a.Fuel < BingoFuel(sim) || a.Integrity < AbortIntegrity) && State != PilotState.Rtb)
            SetState(sim, PilotState.Rtb, PendingKind.Rtb);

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
                    // The leader resumes the squadron's task; wingmen hold station. A resume
                    // transition is a discrete decision (held for the reaction time); with
                    // ReactionTime == 0 it applies immediately.
                    var to = (Squadron.RoleOf(a) == 0 && Squadron.Order.Kind == OrderKind.Engage)
                        ? PilotState.Engage
                        : PilotState.Loiter;
                    SetState(sim, to, PendingKind.StateChange);
                    break;
                }
                // If the slot is behind us, run a 180° repositioning maneuver (a split S
                // from high, an immelmann from low, a wingover at mid altitude) instead
                // of a plain turn; otherwise fly straight to the slot.
                if (_maneuver == ManeuverKind.None)
                    SelectReformManeuver(slot);
                // The slot is a static point (no velocity): the BFM state sees a
                // non-moving reference, so the lead angle is zero (pure pursuit).
                if (_maneuver != ManeuverKind.None && StepManeuver(slot, Vec3.Zero, dt))
                    return;
                NavigateTo(slot, dt);
                break;
            }

            case PilotState.Loiter:
            {
                // The leader never loiters under an Engage order: it resumes the
                // search/intercept so the squadron keeps closing on the enemy. A resume
                // transition is a discrete decision (held for the reaction time); with
                // ReactionTime == 0 it applies immediately.
                if (Squadron.RoleOf(a) == 0 && Squadron.Order.Kind == OrderKind.Engage)
                {
                    SetState(sim, PilotState.Engage, PendingKind.StateChange);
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
                            // A target in the weapon envelope: a discrete decision to attack
                            // (held for the reaction time); with ReactionTime == 0 it applies
                            // immediately.
                            SetState(sim, PilotState.Attack, PendingKind.EnterAttack, t.Id);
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
                            // A target in the weapon envelope: a discrete decision to attack
                            // (held for the reaction time); with ReactionTime == 0 it applies
                            // immediately.
                            SetState(sim, PilotState.Attack, PendingKind.EnterAttack, t.Id);
                        }
                    }
                }
                else
                {
                    // The escorted unit is gone: a resume transition to holding station
                    // (held for the reaction time — the pilot keeps flying its last
                    // trajectory meanwhile); with ReactionTime == 0 it applies immediately.
                    SetState(sim, PilotState.Loiter, PendingKind.StateChange);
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
        // The weave is a discrete decision: it only starts while the reaction gate is free
        // (so it is delayed by the reaction time behind any pending decision). While the
        // gate is armed the branch is skipped entirely — running it would clear the
        // current maneuver and leave the pilot coasting, so the pilot keeps its plan.
        if (HasLiveMate() && State != PilotState.Evade && GateFree)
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

    /// <summary>
    /// The "bingo" fuel level (kg): the fuel needed to reach the base at the current
    /// airspeed plus the reserve to hold on arrival. Distance-aware — a jet far from base
    /// has a higher bingo than one near it, so it RTBs earlier. Honest: the jet's own
    /// position, airspeed, and burn model, plus the base (public map info). No RNG. Used by
    /// both the RTB decision (above) and the radio "Bingo fuel" call (<see cref="PilotRadio"/>).
    /// </summary>
    internal double BingoFuel(BattleSimulation sim)
    {
        var a = Aircraft;
        var basePos = sim.Area.BasePosition(Squadron.Faction);
        var dist = a.DistanceTo(basePos);
        var speed = Math.Max(a.Airspeed, a.Model.StallSpeed); // avoid a blowup when very slow
        return dist / speed * a.Model.FuelBurn + a.Model.FuelReserve;
    }

    /// <summary>
    /// The integrity level below which a pilot aborts the mission (T4.3c): a badly
    /// damaged airframe — a missile hit that did not destroy the jet (fuze damage
    /// 0.5–0.9) or sustained gun damage — ends the sortie. The pilot RTBs exactly like
    /// a fuel emergency (the same discrete decision through the reaction gate) and
    /// lands at base; a landed jet is safe but no longer flying, so the battle-end
    /// check reads it as out of the fight and attrition can decide a battle without a
    /// total wipeout. It sits below
    /// <see cref="Aircraft.MissilesServiceable"/>'s 0.5 line, so the two agree: a
    /// glancing missile hit strips the missiles but leaves the jet fighting with its
    /// gun; a heavier hit ends the sortie. Representative doctrine value, no published
    /// anchor (the representative-data convention). Internal for tests.
    /// </summary>
    internal const double AbortIntegrity = 0.35;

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
        var w = sim.WeatherAt(a.Pos); // T3.3: visual range at the jet's own location (the front)
        var visualRange = a.Model.VisualRange * w.Visibility * (1.0 - 0.5 * w.Precipitation);
        return (c.EstimatedPosition - a.Pos).Length < visualRange;
    }

    private void DoEngage(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        var contact = target != null ? ContactFor(target.Id) : null;
        // Q4: the pilot knows the target only through its contact. A dead or out-of-range
        // target has no contact (a dead target's coast track drops immediately), so a lost
        // contact means re-acquire — the pilot cannot tell death from loss; it just sees the
        // track go and looks for the next target.
        if (contact == null)
        {
            TargetId = null;
            target = AcquireTarget(sim);
            contact = target != null ? ContactFor(target.Id) : null;
        }

        if (target == null || contact == null)
        {
            // On the task point with nothing to shoot: fly a search circle. A jet cannot
            // hover, so "search the area" means turning, not sitting still.
            if (CloseEnough(TaskPoint, 1_500)) LoiterCircle(sim, TaskPoint, dt);
            else NavigateTo(TaskPoint, dt);
            return;
        }

        var inEnvelope = InWeaponEnvelope(contact);
        if (inEnvelope)
        {
            // Keep TargetId in sync with the (possibly just-acquired) target so DoAttack
            // reads a live target instead of reverting to Reform. Matches Loiter/Escort.
            TargetId = target.Id;
            if (State != PilotState.Attack)
                SetState(sim, PilotState.Attack, PendingKind.EnterAttack);
            if (State == PilotState.Attack)
            {
                DoAttack(sim, dt);
                return;
            }
            // Gated: the attack entry is held for the reaction time — keep closing on the
            // target (fall through to the closing logic below).
        }

        // Closing but not yet in envelope (or the attack entry is gated). BFM only starts
        // at WVR / after the merge: a pilot does not run close-in combat maneuvers beyond
        // visual range — at BVR it flies a plain intercept.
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
            StartManeuver(ManeuverKind.CombatSpread, contact.EstimatedPosition, RoleSide(),
                contact.EstimatedVelocity);

        // Once inside visual range, shed excess speed with a high yo-yo (climb to
        // convert speed into altitude) so we don't overshoot the merge into the guns
        // envelope. The trigger (T2.5c) is the complement of the closed-loop exit: it
        // fires only when the merge is still a problem — fast, with the energy to shed
        // it, and closing hard or still far. A gentle close at guns range is not an
        // overshoot risk, so no yo-yo (and none re-starts after one exits).
        if (_maneuver == ManeuverKind.None && wvr)
        {
            var state = BfmState.Of(a, contact.EstimatedPosition, contact.EstimatedVelocity);
            if (BfmController.HighYoYoTrigger(a, state))
                StartManeuver(ManeuverKind.HighYoYo, contact.EstimatedPosition, 0,
                    contact.EstimatedVelocity);
            // T2.5d: aspect-aware defense. If the reference is behind us (in our rear
            // hemisphere) and close, we are the defender — a plain pursuit of a reference
            // behind us orbits (both pilots chase each other and neither breaks the gun
            // solution). Run a defensive maneuver (break/scissors/extension by energy) to
            // break its solution instead. The closed loop ends it when the geometry
            // resolves — the reference swings out of the rear hemisphere or the range opens
            // (the trigger's complement, flagged so the exit rule knows this is an aircraft
            // threat, not an inbound missile) — and the pilot re-evaluates from there.
            else if (BfmController.DefenseTrigger(a, state))
                StartManeuver(BfmController.DefensiveManeuver(a, state),
                    contact.EstimatedPosition, 0, contact.EstimatedVelocity, defense: true);
        }

        _wasInVisualRange = wvr; // remember for next tick's pre-engagement spread edge
        if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, contact.EstimatedVelocity, dt))
            return;
        NavigateTo(InterceptPoint(contact), dt);
    }

    private void DoAttack(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        var contact = target != null ? ContactFor(target.Id) : null;
        // Q4: the pilot knows the target only through its contact; a dead or lost target has
        // no contact, so a lost contact ends the attack (the pilot cannot tell death from
        // loss — it just sees the track go and reforms).
        // A forced transition, not a decision: the pilot cannot "wait" to lose a target it can
        // no longer see — there is nothing left to attack. Applied immediately (not gated);
        // the pilot re-acquires through the normal (gated) logic from Reform.
        if (contact == null)
        {
            TargetId = null;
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
        if (type != null && _launchCooldown <= 0)
        {
            if (sim.Weapons.TryLaunchMissile(a, contact, type, LaunchRangePct))
            {
                _launchCooldown = Math.Max(0.5, 2.0 - a.Skill * 1.5);
                _postLaunchCrank = PostLaunchCrankDuration; // crank to out-run the counter-attack
                _radio.SetLaunched(type); // the radio step turns this into a "Fox N" call
                // After a launch, spread away to dodge the counter-attack. BFM (the combat
                // spread) only starts at WVR / after the merge: at WVR the element runs a
                // combat spread; at BVR (before the merge) it breaks / splits instead. With
                // a live mate the break is role-based (leader one way, wingman the other) so
                // the element separates; a lone aircraft breaks away from the contact. Free
                // mates in Loiter/Reform join it (see JoinMateElementTactic).
                var mate = HasLiveMate();
                StartManeuver(wvr ? ManeuverKind.CombatSpread
                                  : (mate ? ManeuverKind.OffensiveSplit : ManeuverKind.Break),
                    contact.EstimatedPosition, mate ? RoleSide() : 0, contact.EstimatedVelocity);
            }
        }

        // Guns at close range (visual lock). FireGuns reports whether rounds actually went
        // out; the radio step turns the *start* of a gun attack into a "Guns guns guns" call.
        _radio.SetFiringGuns(sim.Weapons.FireGuns(a, contact, dt));

        // Disengage when it no longer makes sense (a discrete decision, held for the
        // reaction time; with ReactionTime == 0 it applies immediately).
        if (DisengageWarranted(sim))
        {
            SetState(sim, PilotState.Reform, PendingKind.Disengage);
            if (State == PilotState.Reform)
                return; // applied: stop attacking
            // Gated: keep attacking for now (fall through to the attack logic below).
        }

        // Offensive maneuver: at guns range, run a guns attack (sandwich, high-side
        // guns pass, or barrel roll) instead of plain pursuit. The closed-loop exit
        // (T2.5c) ends the attack when the pass is flown through or the target leaves the
        // solution, so the maneuver runs exactly while the attack is developing.
        if (_maneuver == ManeuverKind.None && dist < 1_500)
            SelectAttackManeuver(sim, contact);

        // Track the WVR edge here too (the merge can happen while in Attack, e.g. a
        // BVR shot that missed and the target closing into visual range), so the
        // pre-engagement combat spread in DoEngage fires once per WVR entry.
        _wasInVisualRange = wvr;
        if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, contact.EstimatedVelocity, dt))
            return;

        NavigateTo(InterceptPoint(contact), dt);

        // Post-launch crank (T2.1c): after a launch the pilot cranks (afterburner) for a
        // short window to gain the speed/energy to out-run a counter-attack. NavigateTo
        // only cranks when the target is > 10 km away, so this closes that gap: a close-in
        // launch (the common case) still gets the afterburner. Gated on the same fuel
        // reserve the navigation uses, so a fuel-critical pilot does not burn its reserve.
        if (_postLaunchCrank > 0 && a.Fuel > a.Model.FuelReserve * 3)
            a.Afterburner = true;
    }

    /// <summary>
    /// Evade an inbound missile with a combat maneuver. <paramref name="threatPos"/> is the
    /// MAW's *estimated* missile position (X10) — a bearing + rough range, not the missile's
    /// true position — so the evasion is honest and carries the MAW's error. <paramref
    /// name="threat"/> is the true missile (read for its pitbull state, consistent with
    /// reading its seeker type for the radio call). The pilot picks a defensive maneuver for
    /// the situation (see <see cref="SelectEvadeManeuver"/>) and runs it; if none is active
    /// it falls back to the classic hard break.
    /// </summary>
    private void DoEvade(BattleSimulation sim, Vec3 threatPos, Missile? threat, double dt)
    {
        var a = Aircraft;
        // The MAW's estimated missile velocity (honest sensing) feeds the BFM state's
        // lead angle and exit rules; zero when the MAW has not converged.
        var threatVel = sim.GetEwSuite(a.Id)?.InboundMissileVelocity ?? Vec3.Zero;
        if (_maneuver == ManeuverKind.None)
        {
            // A missile in pitbull mode (datalink lost) is committed to a fixed intercept
            // point — it cannot re-aim. The best defense is to turn away from that point:
            // a hard break the missile cannot follow (T2.1c).
            if (threat is { PitbullActive: true })
            {
                StartManeuver(ManeuverKind.Break, threatPos, 0, threatVel);
            }
            else
            {
                // If a live mate is also evading, the element splits in opposite directions
                // (coordinated defensive split) so the missile cannot cover both; otherwise
                // pick the usual solo defensive maneuver for the situation.
                var mateEvading = Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
                    sim.GetPilot(m.Id) is { State: PilotState.Evade });
                if (mateEvading)
                    StartManeuver(ManeuverKind.DefensiveSplit, threatPos, RoleSide(), threatVel);
                else
                {
                    // The F-pole (T2.1c): the MAW's estimated missile speed, and (if the MAW
                    // has converged) the missile's turn capability. The pilot uses this to
                    // decide whether a turning maneuver is effective (see SelectEvadeManeuver).
                    var mawSpeed = sim.GetEwSuite(a.Id)?.InboundMissileVelocity?.Length ?? 0.0;
                    double? missileTurnRate = null;
                    if (mawSpeed > MinReliableMissileSpeed && threat is { } t)
                    {
                        // T3.3: the field at the MAW's *estimated* threat position (honest:
                        // the pilot infers the weather where it thinks the missile is).
                        var aeroG = MissileKinematics.AeroG(t.Type, mawSpeed, t.Pos.Z, t.Age, sim.WeatherAt(threatPos));
                        missileTurnRate = Math.Min(t.Type.MaxTurnG, aeroG) * FlightModel.G / mawSpeed;
                    }
                    // T4.3(d): the threat's seeker type — the RWR threat library names the
                    // inbound missile (the same honest read the pitbull state and the radio
                    // call use), and it decides whether the notch is on the menu: a
                    // radar-guided seeker is defeated by flying its line of sight; an IR
                    // one is not (the notch is a radar-seeker countermeasure).
                    SelectEvadeManeuver(threatPos, missileTurnRate, threatVel,
                        threat?.Type.IsRadarGuided == true);
                }
            }
        }
        if (_maneuver != ManeuverKind.None && StepManeuver(threatPos, threatVel, dt))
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
                Squadron.RoleOf(a) == 0 ? 1 : -1, contact.EstimatedVelocity);
            sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} runs a Thach weave");
        }
        if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, contact.EstimatedVelocity, dt))
            return;
        // The weave just completed; the caller returns, so no further action this tick.
    }

    // --- Combat-maneuver execution ------------------------------------------------

    /// <summary>
    /// Begin running <paramref name="kind"/> (resetting its phase timer). A *new* maneuver
    /// (one that was not running) is a discrete decision: when <see cref="ReactionTime"/>
    /// is positive and the pilot is not already in a gated response state (Evade/Attack),
    /// it is held for the reaction time instead of starting immediately (the pilot keeps
    /// its current plan meanwhile). Response maneuvers of an already-gated state change
    /// (Evade/Attack) start immediately to avoid a double delay. Re-starting an
    /// already-active maneuver is not a new start, so it is never gated.
    /// </summary>
    private void StartManeuver(ManeuverKind kind, Vec3? reference, int side = 0, Vec3? refVel = null,
        bool defense = false)
    {
        var wasNone = _maneuver == ManeuverKind.None;
        if (wasNone && kind != ManeuverKind.None && ReactionTime > 0 &&
            State is not (PilotState.Evade or PilotState.Attack))
        {
            // A new maneuver is a discrete decision: hold it for the reaction time (the
            // pilot keeps its current plan meanwhile). A pending decision is replaced only
            // by a strictly more urgent one (see <see cref="ArmGate"/>). A same-priority
            // pending maneuver is deliberately kept: the pilot does not re-think a maneuver
            // it is already committed to — the pending one starts on expiry if still valid.
            if (_pending is { } p && Priority(PendingKind.Maneuver) >= Priority(p.Kind))
                return; // already holding something at least as urgent
            _pending = new PendingDecision(PendingKind.Maneuver, State, State, kind, reference, side,
                maneuverRefVel: refVel, maneuverIsDefense: defense);
            _reactionGate = ReactionDelay(PendingKind.Maneuver);
            return; // do not start yet
        }
        BeginManeuver(kind, reference, side, refVel, defense);
    }

    /// <summary>
    /// Begin running <paramref name="kind"/> without the reaction gate — for the immediate
    /// (Evade/Attack) response maneuvers and for applying a pending (gated) maneuver on the
    /// gate's expiry. <paramref name="defense"/> marks a maneuver started by the defensive
    /// trigger (T2.5d), which the scissors family's exit rule reads.
    /// </summary>
    private void BeginManeuver(ManeuverKind kind, Vec3? reference, int side, Vec3? refVel = null,
        bool defense = false)
    {
        var wasNone = _maneuver == ManeuverKind.None;
        _maneuver = kind;
        _maneuverRef = reference;
        _maneuverRefVel = refVel ?? Vec3.Zero;
        _maneuverSide = side;
        _maneuverTime = 0;
        _maneuverIsDefense = defense;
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
        _maneuverRefVel = Vec3.Zero;
        _maneuverSide = 0;
        _maneuverIsDefense = false;
        RollCommand = 0;
    }

    /// <summary>
    /// Advance the active maneuver by one tick, writing its commands to the control outputs.
    /// <paramref name="reference"/> is the reference position (target/threat estimate);
    /// <paramref name="refVel"/> its velocity estimate (zero for static references such as
    /// a formation slot). Returns true if the maneuver is still active after this tick,
    /// false if it just completed (and was cleared).
    ///
    /// <para>The closed loop (T2.5c): the commands come from the <see cref="BfmController"/>
    /// on the live <see cref="BfmState"/>, not from a fixed-duration profile — the turn and
    /// climb follow the geometry and energy each tick. The maneuver ends when its exit
    /// condition is met (the geometry/energy that triggered it no longer holds) or when the
    /// safety cap is reached; a minimum duration keeps a just-started maneuver committed so
    /// an already-true exit condition cannot make it flap.</para>
    /// </summary>
    private bool StepManeuver(Vec3? reference, Vec3 refVel, double dt)
    {
        if (_maneuver == ManeuverKind.None) return false;
        var firstTick = _maneuverTime == 0;
        _maneuverTime += dt;
        var a = Aircraft;
        // A self-contained maneuver (null reference) gets a neutral reference a body-length
        // ahead of own: the laws that use it (none do — they are wings-level) see a level,
        // non-closing picture, and the state stays well-defined.
        var refPos = reference ?? a.Pos + a.Velocity;
        var state = BfmState.Of(a, refPos, refVel);
        if (firstTick)
            _maneuverStart = state; // the geometry the maneuver was started against
        var cmds = BfmController.Commands(a, state, _maneuver, _maneuverSide);
        TurnCommand = cmds.Turn;
        ClimbCommand = cmds.Climb;
        RollCommand = cmds.Roll;
        a.Throttle = cmds.Throttle;
        a.Afterburner = cmds.Afterburner;
        var (minDuration, maxDuration) = BfmController.Durations(_maneuver);
        var exited = _maneuverTime >= maxDuration ||
            (_maneuverTime >= minDuration &&
             BfmController.ShouldExit(a, state, _maneuver, _maneuverSide, _maneuverStart,
                 _maneuverIsDefense));
        if (exited)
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
            // Join on the mate's (estimated) reference — position *and* velocity — so the
            // element flies the same closed-loop picture.
            StartManeuver(matePilot.ActiveManeuver, matePilot.ManeuverReference, RoleSide(),
                matePilot.ManeuverReferenceVelocity);
            return StepManeuver(matePilot.ManeuverReference, matePilot.ManeuverReferenceVelocity, dt);
        }
        return false;
    }

    /// <summary>
    /// Pick a defensive maneuver for the current evasion. The choice depends on the
    /// missile's aspect (behind / side / ahead), its range, and our speed and altitude:
    /// a lag-displacement roll if it is behind, a hard break if it is very close (a
    /// guns defense — break away and climb out — when we are low), a <b>notch</b> if it
    /// is radar-guided (T4.3(d): fly its line of sight perpendicular — the radar seeker's
    /// PN command dies with the closing speed), a speed-bleed (high yo-yo, pitchback, or
    /// scissors) if we are fast, a speed-gain (low yo-yo or unloaded extension) if we are
    /// slow (a wings-level turn when too low to dive), a split or scissors at mid range,
    /// else a defensive spiral to bleed energy. The F-pole override below still wins
    /// over the notch: a jet that cannot out-turn the missile escapes with energy instead.
    /// </summary>
    private void SelectEvadeManeuver(Vec3 threatPos, double? missileTurnRate, Vec3? threatVel = null,
        bool radarGuided = false)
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
            // T4.3(d): the notch — a radar-guided missile is defeated by flying its line
            // of sight perpendicular: the radial velocity its seeker sees collapses toward
            // zero, and the PN command (proportional to the closing speed, clamped at
            // zero — T4.3(a)) dies with it. The MAW only warns inside ~7 km, so every
            // evasion is already in the missile's terminal band; below 2 km the missile
            // is committed (the break above), and one behind has already been notched or
            // passed (the roll above). An IR missile gets no notch: a heat seeker is not
            // a Doppler seeker — the beam break and the energy maneuvers remain its counters.
            radarGuided ? ManeuverKind.Notch :
            fast ? (a.Altitude > 8_000 ? ManeuverKind.HighYoYoDefense :   // fast + high: climb to shed speed
                    a.Altitude < 3_000 ? ManeuverKind.FlatScissors :      // fast + low: wings-level turns
                    (onSide ? ManeuverKind.RollingScissors : ManeuverKind.Pitchback)) :
            slow ? (a.Altitude < 3_000 ? ManeuverKind.FlatScissors :      // slow + low: turn, don't dive into the ground
                    (dist < 5_000 ? ManeuverKind.LowYoYo :                // slow + close: dive, then pull up
                    ManeuverKind.UnloadedExtension)) :                     // slow + far: pure dive to gain speed
            dist < 5_000 ? (onSide ? ManeuverKind.Scissors : ManeuverKind.DefensiveSplit) :
            ManeuverKind.DefensiveSpiral;                                 // far: bleed energy

        // F-pole (T2.1c): the missile's turn capability (the F-pole) is the boundary of how
        // hard it can turn. If the MAW has converged (a non-null turn rate) and the pilot
        // cannot out-turn the missile (its own turn authority is below the missile's), a
        // turning maneuver is futile — the missile will follow the pilot's turn. In that
        // case the pilot uses energy to escape instead: a dive to gain the speed to out-run
        // the missile (an unloaded extension if it is too low to yo-yo, a low yo-yo if not).
        // The turn rates share the same aero-g model (MissileKinematics.AeroG, in g), so
        // the comparison is honest: it fires for genuinely agile missiles (high ClMax·S/m
        // in dense air) and not for fast ones in thin air, whose turn is aero-limited.
        if (missileTurnRate is { } mtr && a.InstantaneousTurnRate <= mtr)
            maneuver = a.Altitude < 3_000 ? ManeuverKind.UnloadedExtension : ManeuverKind.LowYoYo;

        StartManeuver(maneuver, threatPos, 0, threatVel);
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
                Squadron.RoleOf(a) == 0 ? 1 : -1, contact.EstimatedVelocity);
            return;
        }

        // A free wingman nearby (holding station, not attacking): the element splits and
        // each attacks from a different direction (offensive split).
        var mateFree = Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
            sim.GetPilot(m.Id) is { State: PilotState.Loiter or PilotState.Reform } &&
            (m.Pos - a.Pos).Length < 3_000);
        if (mateFree)
        {
            StartManeuver(ManeuverKind.OffensiveSplit, contact.EstimatedPosition, RoleSide(),
                contact.EstimatedVelocity);
            return;
        }

        var maneuver = targetAbove
            ? ManeuverKind.HighSideGunsPass
            : (a.Airspeed > a.Model.MaxSpeed * 0.7 ? ManeuverKind.HighGBarrelRoll
                                                   : ManeuverKind.BarrelRollAttack);
        StartManeuver(maneuver, contact.EstimatedPosition, 0, contact.EstimatedVelocity);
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
        // T4.3(c): a wounded jet's launch systems are dead — the gate (TryLaunchMissile)
        // refuses the shot, so the pilot does not plan it either (decision/gate agreement).
        if (!Aircraft.MissilesServiceable) return false;
        if (aspect > type.MaxAspect) return false;
        // T4.3(b): IR launch doctrine — keep the pilot's envelope decision in step with the
        // fire gate. An IR shot beyond the aspect-scaled seeker lock range is not planned
        // (the gate would refuse it anyway): the seeker could not acquire a target whose hot
        // side is turned away at that range. Same geometry as the gate — the signature aspect
        // from the contact's estimated position/velocity, the lock range scaled by the IR
        // signature factor and the weather.
        if (!type.IsRadarGuided)
        {
            var tv = c.EstimatedVelocity;
            var sigAspect = tv.Length < 1.0 ? Math.PI / 2
                : IrPhysics.SignatureAspect(Aircraft.Pos, c.EstimatedPosition, Vec3.HeadingOf(tv));
            if (dist > IrPhysics.SeekerLockRange(type.LockRange, sigAspect, _weather.MissileFactor))
                return false;
        }
        // Track-quality gate: a coasted (predicted) or low-quality track is not
        // launch-worthy — firing on a stale or jammed track wastes the missile. Shot
        // discipline scales with skill (T3.1c): a poor pilot fires on a marginal track,
        // a top-skill pilot holds fire until it is good. W2.1b: the fire-and-forget
        // exemption — an ARH homes on its own seeker after launch, so a fresh
        // (non-coasted) radar fix cues it even when jamming has degraded the track's
        // quality below the bar; a SARH keeps the full bar. The gate
        // (WeaponsSystem.TryLaunchMissile) mirrors the same predicate and flag.
        if (!c.IsLaunchWorthy(Contact.MinQualityForSkill(Aircraft.Skill), type.IsFireAndForget))
        {
            // Emission-control relaxation (T2.4b): a stealth airframe flying silent
            // (radar off) may hold only a passive (IRST) picture of its target, and a
            // passive picture is never launch-worthy — so without this the pilot could
            // never enter Attack on a BVR target at all (a deadlock: silent ⇒ no radar
            // fix ⇒ never launch-worthy ⇒ never Attack ⇒ never turns the radar on). A
            // *fresh* (non-coasted) contact that is geometrically in envelope therefore
            // counts for the Attack *decision* on a stealth airframe. The actual launch
            // stays strict: <c>WeaponsSystem.TryLaunchMissile</c> re-applies the full
            // quality gate, so the pilot enters Attack, turns the radar on, and fires on
            // the live fix that appears the next tick — silent until launch. Coasted
            // contacts never qualify (a pure prediction is not even a passive fix), and
            // non-stealth airframes are unchanged.
            if (!(Aircraft.Model.Stealth && !c.IsCoasted))
                return false;
        }
        // Sensor-range gate for radar-guided missiles: a contact at the edge of the
        // sensor picture is easy to lose (a maneuvering target can leave the whole
        // faction's sensor coverage, and the coast window is short), so a conservative
        // pilot (SensorRangePct < 1) waits until the contact is within that fraction of
        // the pilot's own (weather-adjusted) radar range before firing a radar-guided
        // missile. Honest sensing: the pilot knows its own radar range, not the target's
        // RCS or jamming state. At the default 1.0 the gate is a no-op.
        if (type.IsRadarGuided && SensorRangePct < 1.0)
        {
            // T4.3(c): the pilot's own sensor-range model carries the damage factor too —
            // a wounded jet's radar sees less, so it holds fire until the contact is
            // inside the *degraded* picture (the same factor the sensors use).
            var sensorRange = Aircraft.Model.RadarRange * _sensorFactor * Aircraft.EffectiveSensorFactor * SensorRangePct;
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
        // Cheap hard-cap pre-check: the usable range is ≤ LaunchRange, so a contact beyond
        // it is out of envelope regardless of the no-escape range — skip the (expensive)
        // energy integration for it (the gate runs for every missile × contact every tick).
        if (dist >= type.LaunchRange) return false;
        // The no-escape zone: the range within which the missile can intercept a
        // maneuvering target before it runs out of energy. Beyond it the missile expires
        // short, so the launch is a waste of a missile. The pilot only launches inside it,
        // using the target's estimated position/velocity (honest sensing).
        var targetVel = c.EstimatedVelocity;
        // T2.1(b): the no-escape range from the energy model, not the scalar MaxRange.
        // T2.1(c): the target's escape is delayed by its evade reflex (T1.4).
        // T4.1b: a full two-body model — the target flies straight during the reflex, then
        // breaks to the beam and descends (or dives if it cannot out-turn the missile), and
        // the missile flies the same Steer + energy model it will fly live, so the gate and
        // the fly-out agree. T4.1a: the launch velocity is the live missile's initial state
        // (BuildAndLaunch): an energy-model missile inherits the launcher's airspeed along
        // its nose plus the climb rate — a faster launch has more energy and a longer
        // no-escape range; a higher target (the missile must climb) shortens it.
        var inheritedSpeed = MissileKinematics.HasEnergyModel(type) ? Aircraft.Speed : type.Speed;
        var launchVel = Vec3.FromHeading(Aircraft.Heading) * inheritedSpeed + new Vec3(0, 0, Aircraft.ClimbRate);
        var noEscape = MissileKinematics.NoEscapeRange(type, Aircraft.Pos, launchVel, c.EstimatedPosition, targetVel, MissileKinematics.EvadeReactionTime, _weather);
        // The pilot's launch aggressiveness scales the usable range: a conservative pilot
        // (LaunchRangePct < 1) waits until the target is closer than the full envelope
        // before firing, trading reach for a better shot. The usable range is the lesser of
        // the design launch range and the physical no-escape range (a fleeing target
        // shrinks it regardless of aggressiveness).
        var maxLaunch = Math.Min(type.LaunchRange, Math.Max(0.0, noEscape)) * LaunchRangePct;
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
        // Anti-radiation missiles (ARMs) are SEAD weapons: they home on a ground emitter's
        // own radiation, not an aircraft's RCS, so they are never a candidate for the
        // air-to-air shot. The pilot fires them at ground emitters via TrySead (T3.2(c)),
        // not here — an ARM aimed at a manoeuvring aircraft would have no radiation to home
        // on (a non-jamming bandit is silent) and would coast uselessly.
        return Aircraft.Loadout.Missiles
            .Where(ml => !ml.Type.IsAntiRadiation && InEnvelope(ml.Type, c, dist, aspect))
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
        // Anti-radiation missiles are SEAD (ground) weapons, not air-to-air: they do not
        // put an aircraft target "in weapon envelope" for the air fight (see ChooseWeapon).
        return a.Loadout.Missiles.Any(ml => !ml.Type.IsAntiRadiation && InEnvelope(ml.Type, c, dist, aspect))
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
