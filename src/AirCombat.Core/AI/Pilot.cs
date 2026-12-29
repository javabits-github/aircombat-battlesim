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
    /// <summary>Diverting to a friendly tanker for aerial refueling (K1).</summary>
    Refuel,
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
    /// <summary>
    /// Divert to a friendly tanker for aerial refueling (K1) - the fuel emergency's
    /// alternative to RTB when a tanker is within the diversion range. The decision
    /// carries the tanker's id; it is re-validated as "still fuel-critical and the
    /// tanker still alive".
    /// </summary>
    Refuel,
    /// <summary>Enter <see cref="PilotState.Attack"/> (a target entered the weapon envelope).</summary>
    EnterAttack,
    /// <summary>Disengage to <see cref="PilotState.Reform"/> (the attack no longer makes sense).</summary>
    Disengage,
    /// <summary>
    /// A generic resume transition (Loiter->Engage leader resume, Reform->Engage/Loiter,
    /// Escort->Loiter): re-validated as "we have not already moved on".
    /// </summary>
    StateChange,
    /// <summary>Start a combat maneuver (combat spread, break, scissors, Thach weave, ...).</summary>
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
/// (the sensor picture) - it has no god view. Skill (0..1) shapes reaction time, aim,
/// evasion and countermeasure timing.
///
/// <para>The pilot is the tactics <b>orchestrator</b>: the state machine, the per-tick
/// order handling, the maneuver execution, the navigation, and the altitude/RTB safety
/// live here. The layers it delegates to are collaborators in the <see cref="PilotRadio"/>
/// pattern (internal sealed classes holding a back-reference, created in the constructor,
/// reading the pilot's live state at call time): <see cref="PilotPhysiology"/> (G-LOC,
/// situational awareness, the reaction gate), <see cref="PilotWeaponEmployment"/> (the
/// launch envelope, the missile choice, the cooldowns, SEAD), <see cref="PilotEvasion"/>
/// (the missile evade, the head-on defense), <see cref="PilotControlShaper"/> (the
/// steering laws - deadband, P+D, slew - and the throttle/AB latch bands), and
/// <see cref="PilotRadio"/> (the radio calls). The public surface is unchanged by the split.</para>
/// </summary>
public sealed class Pilot
{
    /// <summary>The aircraft this pilot flies.</summary>
    public required Aircraft Aircraft { get; init; }
    /// <summary>The squadron this pilot belongs to.</summary>
    public required Squadron Squadron { get; init; }

    /// <summary>
    /// Create the pilot and its collaborators (Q5: the radio step; B2: the physiology,
    /// weapon-employment, and evasion layers; P2: the control shaper). Each collaborator
    /// is created here (not in a field initializer, where <c>this</c> is unavailable) and
    /// holds a reference back to this pilot to read its live <see cref="State"/> /
    /// <see cref="Aircraft"/> / <see cref="Squadron"/>. The init properties are set after
    /// the constructor body runs, but the collaborators only store the reference here -
    /// they read them at call time, once the pilot is fully constructed.
    /// </summary>
    public Pilot()
    {
        _radio = new(this);
        _physiology = new(this);
        _weapons = new(this);
        _evasion = new(this);
        _shaper = new(this);
    }

    /// <summary>
    /// The fraction of a missile's launch range at which this pilot will fire (0..1).
    /// 1.0 = fire as soon as the target is in envelope (the full launch range); a lower
    /// value (e.g. 0.9) makes the pilot wait until the target is closer (90% of the launch
    /// range) before firing, trading reach for a better shot. Per-pilot so different pilots
    /// can be more or less aggressive - a leader may fire at the edge of the envelope while
    /// a wingman waits for a closer, higher-probability shot.
    /// </summary>
    public double LaunchRangePct { get; init; } = 1.0;

    /// <summary>
    /// The fraction of the pilot's own radar range at which a long-range (radar-guided)
    /// missile may be launched (0..1). 1.0 = no extra gate (the missile's own launch
    /// range governs); a lower value (e.g. 0.9) makes the pilot wait until the contact is
    /// within 90% of the pilot's own (weather-adjusted) radar range before firing a
    /// radar-guided missile - a target at the edge of the sensor picture is easy to lose,
    /// so the pilot waits for it to be well inside the picture. IR missiles are
    /// unaffected. Per-pilot so different pilots can be more or less conservative.
    /// </summary>
    public double SensorRangePct { get; init; } = 1.0;

    /// <summary>
    /// The pilot's reaction time (seconds): the delay between *perceiving* a new tactical
    /// situation (a new inbound missile, a tracking SAM, a target entering the weapon
    /// envelope, a head-on aircraft, ...) and *acting* on it. Models human reaction/response
    /// time - a pilot does not snap to a new threat the same tick it appears.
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
    /// warning to break is a reflex (25% of this value -> 0.25-0.75 s for the 1-3 s range),
    /// a SAM break-away is 35%, and everything else (attack entry/disengage, RTB, a new
    /// maneuver) uses the full value. A 1-3 s "reaction" to an inbound missile would be
    /// physically absurd: at 250 m/s closure it is 250-750 m of fly-out, often inside the
    /// missile's lethal envelope.</para>
    ///
    /// <para>Defaults to <c>0</c> (no delay) so a directly-constructed pilot behaves exactly
    /// as before; <see cref="Scenario.Build"/> derives a skill-scaled 1-3 s value for real
    /// battles (a top-skill pilot reacts in ~1 s, a poor one in ~3 s). The base value is a
    /// pure function of skill; at arm time the gate stretches it by the workload factor
    /// (T3.1b) and the reaction-time variance (T3.1c) - both deterministic for a given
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
    /// Whether the pilot is unconscious (G-LOC, T3.1a) - blacked out under sustained high
    /// g and out of control. While unconscious the pilot flies level flight only: no
    /// tactics, no reaction gate, no safety overrides - until the load drops and the pilot
    /// regains consciousness.
    /// </summary>
    public bool IsUnconscious => _physiology.IsUnconscious;
    /// <summary>
    /// The pilot's situational awareness (0..1, 1 = full picture; T3.1b). Decays while an
    /// inbound missile is being evaded (high workload) and recovers when the threat is
    /// gone; a degraded SA slows the reaction gate (trained reflexes degrade less than
    /// deliberate decisions). Settable internally for tests.
    /// </summary>
    public double SituationalAwareness
    {
        get => _physiology.Sa;
        internal set => _physiology.Sa = MathUtil.Clamp(value, 0.0, 1.0);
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

    // Control commands consumed by the flight model. The setters are internal: the evasion
    // collaborator (B2) writes the hard-break commands directly.
    /// <summary>Desired yaw rate (rad/s, + = right) for this tick.</summary>
    public double TurnCommand { get; internal set; }
    /// <summary>Desired climb rate (m/s, + = up) for this tick.</summary>
    public double ClimbCommand { get; internal set; }
    /// <summary>
    /// Desired roll rate (rad/s, + = right wing down) for roll-based combat maneuvers
    /// (barrel rolls, splits, immelmanns, lag-displacement rolls). The flight model
    /// integrates this into the aircraft's roll attitude. Zero outside a roll maneuver.
    /// </summary>
    public double RollCommand { get; private set; }

    // --- M1: the manual-flight seam (frontend-shared-core section M1) ---------------------------------

    private ManualInput? _manual;
    // The player's weapon / countermeasure / selection commands queued between ticks; the
    // sim snapshots them into the input log at the tick start, and the manual pilot path
    // executes (and clears) them once per tick - a fixed execution point, so the input log
    // replays the session. No RNG.
    private readonly List<ManualCommandKind> _manualCommands = new();

    /// <summary>
    /// The player's manual flight override (M1). When set, the AI state machine and its
    /// collaborators are bypassed for this jet: the player's <see cref="ManualInput"/> feeds
    /// the flight model through the same channels the AI's commands do
    /// (<see cref="TurnCommand"/> / <see cref="ClimbCommand"/> / <see cref="RollCommand"/> /
    /// throttle / afterburner), and no AI decision touches the jet - no evasion stealing the
    /// stick mid-missile-break, no auto-launches, no SEAD / bomb / anti-ship side actions,
    /// no radio, no G-LOC / SA / reaction gating (the player is the pilot; the flight
    /// model's own rules - stall, terrain, fuel, weapons expiry - apply exactly as they do to
    /// an AI jet). Takeover supersedes the AI's in-flight work, exactly as a new order does:
    /// an in-flight maneuver ends and any pending reaction-gated decision is freed. Setting
    /// it back to null releases the jet to the AI (pending manual commands are dropped; the
    /// battle's input log records the release, so the session replays). Null = AI-driven -
    /// the default; every existing battle is unchanged.
    /// </summary>
    public ManualInput? Manual
    {
        get => _manual;
        set
        {
            _manual = value;
            if (value is null)
            {
                // Released: the jet is the AI's again; the player's pending commands with it.
                _manualCommands.Clear();
            }
            else
            {
                // Taken over: supersede the AI's in-flight work (the OnNewOrder discipline -
                // a maneuver in flight ends, a pending decision is freed; both are inert).
                ClearManeuver();
                _physiology.ClearGate();
            }
        }
    }

    /// <summary>
    /// The player's selected target (M1 - the weapon seam's aim point): the id of the
    /// contact the gun / Fox commands fire at, cycled with <see cref="ManualCommandKind.CycleTarget"/>.
    /// Null = nothing selected. The AI's own target (<see cref="TargetId"/>) is untouched -
    /// a manual jet has no AI target.
    /// </summary>
    public int? SelectedTargetId { get; private set; }

    /// <summary>
    /// Queue a player weapon / countermeasure / selection command for the next tick (M1 -
    /// the weapon/command seam). Commands execute at a fixed point of the tick (the manual
    /// pilot path), against the jet's honest contact picture, through the same weapon gates
    /// the AI's shots use - a command outside the envelope simply does not fire, and the
    /// AI's launch cooldowns do not apply (the gate is the limit, not the AI's discipline).
    /// Every queued command lands in the battle's input log, so the session replays. A
    /// no-op while the jet is AI-driven (the seam is for manual jets only).
    /// </summary>
    public void QueueCommand(ManualCommandKind kind)
    {
        if (_manual is null) return;
        _manualCommands.Add(kind);
    }

    /// <summary>
    /// The commands queued for this tick, in queue order - read by the battle's input-log
    /// snapshot at the tick start (before the pilots step executes them). Internal.
    /// </summary>
    internal IReadOnlyList<ManualCommandKind> PendingManualCommands => _manualCommands;

    // Whether the SAM break-away is currently engaged (armed or active). Used to detect the
    // rising edge into the break-away so the reaction gate is armed once, not every tick the
    // RWR stays alerting.
    private bool _samBreakEngaged;
    // Jammer scheduling (T3.2(b)): the quiet window. While a radar threat is present
    // (an RWR alert, a ground-RWR alert, or an inbound missile) the pilot keeps the
    // jammer on; after the last warning it stays on for <see cref="JammerHoldTime"/>,
    // then goes dark. The window bridges the 3 s coast gap of the RWR picture (a track
    // coasts for up to 3 s after its last fix): without it the jammer would blink off in
    // the coast gap and let the enemy radar re-acquire unjammed. A pure function of the
    // warning history and dt - no RNG, so the battle stays deterministic.
    private double _jammerHold;
    // How long (s) the pilot keeps the jammer on after the last radar warning.
    private const double JammerHoldTime = 5.0;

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
    // The BFM state at the maneuver's first tick - the geometry it was started against,
    // which the exit rules measure the change from (T2.5c).
    private BfmState _maneuverStart;
    // Whether this maneuver was started by the defensive trigger (T2.5d) - the reference
    // is an aircraft in our rear hemisphere, not an inbound missile. The scissors family's
    // exit rule uses this to apply the trigger-complement exit only in that context (a
    // missile on the side keeps the pure swing-around exit, so a just-behind-the-beam
    // missile cannot end the turn after the minimum duration and make it flap).
    private bool _maneuverIsDefense;

    // F2 flap guard: the kind of the last stub - a maneuver that ended before 1.5x its
    // minimum hold (its exit condition was already true at start; the 1.1 s flap cycle's
    // signature) - and the seconds left on the refuse-same-kind re-start window
    // (Tuning.Pilot.FlapCooldownSeconds). The guard gates the start decision only: a
    // maneuver already running finishes its committed window (the same principle as the
    // G-LOC gate), and a different kind is never refused (the pilot adapts).
    private ManeuverKind _flapKind = ManeuverKind.None;
    private double _flapCooldown;

    // U5 (2026-12-26): the off-solution accumulator - consecutive ticks the target has
    // been outside the forward attack cone at the attack-selection layer. The commit
    // hysteresis: a commit requires the geometry to have been off-solution for a minimum
    // window (the selection-layer mirror of the F2 flap guard - no flicker at the cone
    // edge). Reset to 0 whenever the target is on-solution (the hold branch).
    private int _offSolutionTicks;

    // Radio / communications state (Q5: split into <see cref="PilotRadio"/>). The pilot
    // reports only what its own sensors + data link show (honest sensing); the calls are a
    // pure function of the (deterministic) state (no RNG), so they never shift the sim's
    // RNG sequence (the battle dynamics are unchanged). The radio step runs after the state
    // settles (see Update); DoAttack reports its launch / gun-fire actions to it.
    private readonly PilotRadio _radio;
    // Physiology layer (B2: split into <see cref="PilotPhysiology"/>). The G-LOC clocks,
    // the situational-awareness level, and the reaction gate (the countdown + the pending
    // decision) live there; the pilot keeps the thin read-through surface
    // (IsUnconscious / SituationalAwareness / GLocThreshold / GLocRecoveryTime /
    // ReactionDelay / ReactionVariance) and the two tactics callbacks the gate calls on
    // expiry (Revalidate / Apply).
    private readonly PilotPhysiology _physiology;
    // Weapon-employment layer (B2: split into <see cref="PilotWeaponEmployment"/>). The
    // launch envelope (the no-escape zone + the aspect / track-quality / sensor-range /
    // data-link gates), the missile choice, the launch cooldown + the post-launch crank
    // (T2.1c), and the side actions - SEAD (T3.2(c)), the C5 bomb release, and the I2
    // anti-ship strike - live there; the pilot keeps the Attack
    // branch (DoAttack) that asks for the shot and flies the post-launch spread, and the
    // InWeaponEnvelope read-through the state machine uses to decide whether a target is
    // worth attacking.
    private readonly PilotWeaponEmployment _weapons;
    // Evasion layer (B2: split into <see cref="PilotEvasion"/>). The inbound-missile
    // evasion (DoEvade - the maneuver selection for the situation, the F-pole estimate from
    // the MAW's picture, and the hard-break fallback) and the head-on defense
    // (HeadOnAircraft / DoThachWeave) live there; the pilot keeps the tactics - the
    // missile-inbound branch, the gated SAM break-away, and the evade exit - and the
    // maneuver execution the layer drives.
    private readonly PilotEvasion _evasion;
    // N5 lever 2: the break scatter's per-engagement draw. The pilot owns the RNG side
    // (the evasion layer stays RNG-free): when a new inbound missile is detected, one
    // seeded draw (BreakScatter.Draw - skill-scaled, the T3.1c precedent) is latched for
    // that missile and handed to DoEvade every tick of the engagement. The missile id
    // latches it: the same missile re-cued keeps its scatter; a new one draws a new one.
    private int _breakScatterForId = int.MinValue;
    private BreakScatter _breakScatter = BreakScatter.Perfect;
    // Control-shaping layer (pilot smoothing P2: split into <see cref="PilotControlShaper"/>).
    // The steering laws (the heading-error deadband, the retuned proportional gain with
    // derivative damping, the command slew cap) and the throttle/afterburner latch bands
    // live there; the pilot keeps the thin delegates the navigation path and the evasion
    // layer call. No RNG, so it never shifts the sim's RNG sequence.
    private readonly PilotControlShaper _shaper;
    // Setpoint stabilization (pilot smoothing P3): the intercept solution's per-pilot
    // first-order low-pass (InterceptPoint). The track filter (P1) cleans the estimate;
    // this cleans the solution derived from it - the lead arithmetic amplifies the
    // residual noise at BVR ranges (the meter's lead jitter: 38 km/s RMS after P2), so
    // the intercept point and the closing speed each close dt/(tau+dt) of the innovation
    // per tick. The first call and every target switch reset to pure pursuit (target
    // velocity filter zeroed) - a target switch is a decision, not a twitch. No RNG.
    private Vec3 _interceptFiltered;
    private double _closingFiltered;
    private int? _interceptTargetId;
    // The intercept target-velocity low-pass (the L3 residual fix): the track filter's
    // velocity estimate is noise-dominated at BVR (the white sensor error divided by the
    // 0.1 s fix gap), and the lead term multiplies it by tGo. This second first-order
    // stage - seeded at zero on the first call / target switch, like the solution -
    // cuts the lead's velocity jitter before the lead arithmetic sees it. No RNG.
    private Vec3 _interceptTargetVelocity;
    // The battle tick of the last computed setpoint - the twitch meter samples the
    // filtered point only on the tick it was computed (a stale sample would measure
    // the pilot's memory, not its chase). Stamped from UpdateBody's sim.
    private int _battleTick;
    // The maneuver that began this tick (set in StartManeuver on the rising edge - the
    // maneuver was None before - and cleared each tick in Update). Drives the Maneuver
    // event so a maneuver is logged once when it starts, not every tick it runs. No RNG,
    // so it never shifts the sim's RNG sequence (the battle dynamics are unchanged).
    private ManeuverKind? _maneuverStartedThisTick;
    // Whether the current target was within visual range last tick. The pre-engagement
    // combat spread (the element getting into position for the close-in fight) fires on the
    // rising edge into WVR - a pilot spreads once when the merge begins, not every tick it
    // is inside visual range. No RNG.
    private bool _wasInVisualRange;
    // The tanker the pilot is diverting to (K1): latched when the Refuel decision applies
    // (the decision carries it), cleared when the diversion ends (top-off complete, tanker
    // gone, or the tanker has nothing left to give). The state machine tracks the tanker's
    // live position against it - the tanker is friendly, and its tasking position is
    // mission knowledge (the same principle as the RTB's base position). No RNG.
    private int? _refuelTankerId;
    // The tanker's racetrack progress (K1 - RefuelTrack): the odometer of the current
    // straight leg (m), and the turn state - the accumulated heading change (rad) since
    // the 180° track turn began, measured from the last heading (the physics eases the
    // bank and limits the turn, so the measurement is the honest one, not the command).
    // No anchor point: the track is wherever the tanker settles into Loiter, and stale
    // progress after an interruption (RTB, evade, the boundary override) self-corrects
    // within one leg or turn. No RNG.
    private double _trackLegFlown;
    private bool _trackTurning;
    private double _trackTurnTotal;
    private double _trackLastHeading;

    internal const double MaxTurn = 2.2; // rad/s of commanded yaw
    // Minimum safe altitude above the terrain (m AGL). Below this, a descending aircraft
    // pulls up hard (see the terrain-avoidance check in UpdateBody) so a pursuit dive, a
    // maneuver, or a navigation leg never carries it into the ground.
    private const double MinSafeAltitude = 500;
    // (The G-LOC / SA / reaction-variance constants live in <see cref="PilotPhysiology"/>.)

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
        _physiology.ClearGate();
    }

    private PilotState EnterEngage(BattleSimulation sim)
    {
        // K1: a support airframe's crew takes no targets - an Engage order does not
        // turn an AWACS or a tanker into a fighter. It holds its station (Loiter)
        // instead; the acquisition gate in AcquireTarget keeps the discipline for
        // every other path (the Loiter leader resume, DoEngage's re-acquisition).
        if (Aircraft.Model.Role != AirframeRole.Fighter)
            return PilotState.Loiter;

        // A player-issued "engage target X" names a specific target (L6): adopt it if we
        // can see it (and it's an enemy), otherwise fall back to the usual acquisition.
        if (Squadron.Order.TargetId is { } orderedId)
        {
            // Q4: adopt the ordered target only if we actually hold a contact on it. With the IFF
            // model off (the default) contacts are enemies-only and a dead target's track drops, so
            // a contact implies (alive, enemy) - no truth read needed. With it on a contact may be
            // friendly / unknown / civilian, so the squadron's ROE must also permit the target.
            var c = ContactFor(orderedId);
            if (c != null && (!sim.IffEnabled || RoeRules.Permits(Squadron.Roe, c.Identification)))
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
            _manualCommands.Clear(); // a retired jet fires nothing (the intent was logged)
            return;
        }

        // M1: a manual jet is the player's - the AI state machine and its collaborators
        // (evasion, weapon employment, physiology, radio) are bypassed; the player's
        // commands ride the same channels they do (see UpdateManual).
        if (_manual is { } manual)
        {
            UpdateManual(sim, manual, dt);
            return;
        }

        var prevState = State;
        _radio.BeginTick(); // reset the per-tick radio edges; DoAttack records this tick's actions
        _maneuverStartedThisTick = null; // reset; StartManeuver sets it if a maneuver begins
        UpdateBody(sim, dt);
        // The G-cap output chokepoint: re-assert the physiological limit on the turn command
        // after every writer has run, so a stale command left by a no-write state transition
        // decays with the tolerance instead of riding into a blackout (the residual FL400
        // G-LOC fix; see PilotControlShaper.CapOutputTurn). The manual seam returns above,
        // before this point, so the player's stick is untouched.
        _shaper.CapOutputTurn();
        // Emission control (T2.4b): a stealth airframe flies silent - radar off - except
        // while actually attacking, when the pilot turns it on to get a fire-control fix
        // and launch. Non-stealth airframes keep the radar on at all times (the
        // expression is a no-op for them). I1: a jet whose radar subsystem is lost stays
        // dark whatever the discipline says - the radar is gone, not off-duty (the SARH
        // illumination coupling reads this flag, so a radar-dead launcher also strands
        // its in-flight SARH missiles). The sensors, the RWR picture, and the jammer
        // gate read this with a one-tick lag (they run earlier in the tick), the same
        // deliberate-lag pattern as the jammer read.
        a.RadarOn = a.RadarServiceable && (!a.Model.Stealth || State == PilotState.Attack);
        // Jammer scheduling (T3.2(b)): the pilot drives the jammer - it transmits while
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
        // SEAD (T3.2(c)): a side action - if the RWR reports a ground emitter tracking us and
        // we carry an ARM, launch one at it (per-emitter cooldown). It does not change the
        // pilot's state or target; the air task continues. Runs even mid-engagement, like a
        // real SEAD aircraft that carries ARMs alongside its air-to-air load.
        _weapons.TrySead(sim);
        // C5 (DEAD): the bomb side action - if we carry bombs and the ballistic release
        // solution lands one on a radar-detected ground target, release it (per-target
        // cooldown). Like SEAD it does not change the pilot's state or target: a strike
        // package that happens to fly over its target releases; it does not break off the
        // mission to aim.
        _weapons.TryBomb(sim);
        // I2 (the naval strike): the anti-ship side action - if we carry an AShM and the
        // radar holds an enemy ship inside the launch envelope, fire one at it (per-ship
        // cooldown). Like the other side actions it does not change the pilot's state or
        // target: a strike package that detects its target shoots; the air task continues.
        _weapons.TryAntiShip(sim);
        // If the jet left the Rtb state mid-flare-down (e.g. an inbound missile triggered
        // an evade), cancel the landing so the terrain-avoidance pull-up is restored - a
        // jet that is not on a controlled approach must not be allowed to reach the ground.
        if (State != PilotState.Rtb)
            a.Landing = false;
        _radio.Call(sim, prevState);
        // Maneuver: a maneuver began this tick (rising edge) -> log it once.
        if (_maneuverStartedThisTick is { } m)
            sim.RaiseEvent(SimEventType.Maneuver, $"{a.Callsign} begins {m}");
        _radio.EndTick(a); // remember last tick's values for next tick's edge detection
    }

    // --- M1: the manual-flight path (frontend-shared-core section M1) ---------------------------------
    // The player's jet: the AI state machine and its collaborators are bypassed entirely -
    // the commands below ride the same channels the AI's decisions write, so the flight
    // model (tick step 7) flies the jet through the identical physics path (weather, terrain,
    // stall, fuel). What is deliberately NOT here: evasion (it must not steal the stick
    // mid-missile-break), weapon employment (no auto-launches, no SEAD / bomb / anti-ship
    // side actions - PilotWeaponEmployment stays silent on the player's jet), the reaction
    // gate and G-LOC / SA (the player is the pilot), and the radio (no AI-style calls).

    /// <summary>
    /// One tick of manual flight: apply the player's commands to the control channels, keep
    /// the emission discipline (the radar lives or dies with its subsystem; the jammer stays
    /// warning-driven - emission discipline, not stick control), and execute the tick's
    /// queued weapon / countermeasure / selection commands.
    /// </summary>
    private void UpdateManual(BattleSimulation sim, ManualInput input, double dt)
    {
        var a = Aircraft;
        // The player's flight commands - the same channels FlightModel.Step reads.
        TurnCommand = input.Turn;
        ClimbCommand = input.Climb;
        RollCommand = input.Roll;
        a.Throttle = MathUtil.Clamp(input.Throttle, 0.0, 1.0);
        a.Afterburner = input.Afterburner;
        // A controlled approach is the player's to abandon: a manual jet is not on a
        // flare-down (the AI's Rtb flow set that flag; the player has the stick now).
        a.Landing = false;
        // Emission: the player's jet transmits while its radar is serviceable (M1 carries
        // no emission-control command - the AI's stealth discipline is an AI decision; the
        // subsystem-damage rules (I1 / T4.3(c)) still apply: a lost radar stays dark).
        a.RadarOn = a.RadarServiceable;
        // Jammer scheduling stays warning-driven (the same semi-automatic defense the AI
        // path runs - a pure function of the warning history and dt, no RNG).
        var ew = sim.GetEwSuite(a.Id);
        var threat = (ew?.RwrAlert ?? false) || (ew?.GroundRwrAlert ?? false)
                     || (ew?.InboundMissile ?? null) != null;
        _jammerHold = threat ? JammerHoldTime : Math.Max(0.0, _jammerHold - dt);
        a.JammerOn = a.Model.JammerRange > 0 && _jammerHold > 0;
        // The player's commands for this tick (the input log already snapshotted them at
        // the tick start - the sim's SnapshotInputs).
        if (_manualCommands.Count > 0)
        {
            foreach (var kind in _manualCommands)
                ExecuteManualCommand(sim, kind, dt);
            _manualCommands.Clear();
        }
    }

    /// <summary>
    /// Execute one queued player command (M1 - the weapon/command seam). Every shot rides
    /// the same honest gates the AI's shots do - <see cref="WeaponsSystem.FireGuns"/> /
    /// <see cref="WeaponsSystem.TryLaunchMissile"/> take the sensor contact estimate, so a
    /// command outside the envelope simply does not fire.
    /// </summary>
    private void ExecuteManualCommand(BattleSimulation sim, ManualCommandKind kind, double dt)
    {
        var a = Aircraft;
        switch (kind)
        {
            case ManualCommandKind.FireGun:
                if (SelectedContact() is { } gunTarget)
                    sim.Weapons.FireGuns(a, gunTarget, dt);
                break;
            case ManualCommandKind.LaunchIr:
            case ManualCommandKind.LaunchSarh:
            case ManualCommandKind.LaunchArh:
                // The sim's Fox convention, declared per missile in its data file:
                // 1 = IR, 2 = SARH, 3 = ARH (MissileType.FoxNumber).
                var fox = kind switch
                {
                    ManualCommandKind.LaunchIr => 1,
                    ManualCommandKind.LaunchSarh => 2,
                    _ => 3,
                };
                if (SelectedContact() is { } launchTarget && PickFox(fox) is { } type)
                    sim.Weapons.TryLaunchMissile(a, launchTarget, type, LaunchRangePct);
                break;
            case ManualCommandKind.CycleTarget:
                CycleTarget();
                break;
            case ManualCommandKind.DeployCountermeasures:
                sim.GetEwSuite(a.Id)?.TryDeployCountermeasuresManual(sim);
                break;
        }
    }

    /// <summary>
    /// The contact the player's selection points at (M1) - from the jet's own picture
    /// (own sensors + data-link shares; honest sensing - the seam adds no vision), or null
    /// when nothing is selected or the selected track is gone.
    /// </summary>
    private Sensors.Contact? SelectedContact() => SelectedTargetId is { } id
        ? Aircraft.Contacts.FirstOrDefault(c => c.TargetId == id)
        : null;

    /// <summary>
    /// Advance the player's target selection through the contact picture (ascending target
    /// id - the deterministic order the input log replays). Nothing selected -> the first
    /// contact; a selection whose track left the picture restarts at the first.
    /// </summary>
    private void CycleTarget()
    {
        var ids = Aircraft.Contacts.Select(c => c.TargetId).Distinct().OrderBy(id => id).ToArray();
        if (ids.Length == 0)
        {
            SelectedTargetId = null;
            return;
        }
        SelectedTargetId = SelectedTargetId is { } current
            ? ids[(Array.IndexOf(ids, current) + 1) % ids.Length] // a gone track (-1) wraps to the first
            : ids[0];
    }

    /// <summary>
    /// The first air-to-air missile type of the given Fox number the loadout carries with
    /// rounds left (M1 - the Fox 1/2/3 selection). ARMs, bombs, and anti-ship missiles are
    /// excluded - they are ground / surface weapons, never an air-to-air shot (the same
    /// filter the AI's weapon choice carries). Ties break on launch range (longest first),
    /// then name - deterministic for the input-log replay.
    /// </summary>
    private Weapons.MissileType? PickFox(int fox) =>
        Aircraft.Loadout.Missiles
            .Where(ml => ml.Count > 0 && ml.Type.FoxNumber == fox
                      && !ml.Type.IsAntiRadiation && !ml.Type.IsBomb && !ml.Type.IsAntiShip)
            .OrderByDescending(ml => ml.Type.LaunchRange)
            .ThenBy(ml => ml.Type.Name, StringComparer.Ordinal)
            .Select(ml => ml.Type)
            .FirstOrDefault();

    // --- Reaction gate (see <see cref="ReactionTime"/>) - B2: the gate lives in
    // <see cref="PilotPhysiology"/> (the countdown, the pending decision, the per-kind
    // delay, the SA workload factor, and the reaction-time variance). The pilot keeps the
    // thin internal surface the tests read, plus the two tactics callbacks the gate calls
    // on expiry (<see cref="Revalidate"/> / <see cref="Apply"/> below).

    /// <summary>
    /// The delay the reaction gate applies to <paramref name="kind"/> - delegates to
    /// <see cref="PilotPhysiology.ReactionDelay"/>. Internal for tests.
    /// </summary>
    internal double ReactionDelay(PendingKind kind) => _physiology.ReactionDelay(kind);

    /// <summary>
    /// The reaction-time variance factor (T3.1c) - delegates to
    /// <see cref="PilotPhysiology.ReactionVariance"/>. Internal for tests.
    /// </summary>
    internal double ReactionVariance(BattleSimulation sim, PendingKind kind) =>
        _physiology.ReactionVariance(sim, kind);

    // (ArmGate / TickGate live in <see cref="PilotPhysiology"/>; the gate calls back into
    // the pilot's Revalidate / Apply on expiry.)

    // --- G-LOC (T3.1a): the pilot's physiological g-limit - B2: the model lives in
    // <see cref="PilotPhysiology"/> (UpdateGLoc is called from UpdateBody; the caller
    // issues level flight while <see cref="IsUnconscious"/>). The pilot keeps the
    // read-through surface.

    /// <summary>
    /// The sustained load factor (g) above which this pilot's G-LOC exposure accumulates:
    /// 9 g for a top-skill pilot down to 7 g for a poor one (the untrained G-LOC range).
    /// A pure function of skill, no RNG.
    /// </summary>
    public double GLocThreshold => _physiology.GLocThreshold;

    /// <summary>
    /// How long (s) an unconscious pilot stays out of control once the load drops to a
    /// comfortable level: 4 s for a poor pilot, 2 s for a top-skill one ("a few seconds").
    /// A pure function of skill, no RNG.
    /// </summary>
    public double GLocRecoveryTime => _physiology.GLocRecoveryTime;

    // --- G-aware flight (pilot smoothing P6): the behavior that uses the clocks above -
    // the model lives in <see cref="PilotPhysiology"/>; the pilot keeps the read-through
    // the control-shaping layer consumes (the shaper's G cap) and the maneuver gate reads.

    /// <summary>
    /// Whether the G cap binds the commanded turn this tick (pilot smoothing P6): the
    /// exposure clock is at or past the pilot's skill-scaled moderation onset, or the live
    /// load is within the headroom margin of the threshold, or the deliberate recovery /
    /// the post-blackout cautious window runs. Below the line the pilot pulls as it
    /// pleases (the T3.1a single-hard-maneuver model stays intact). A pure function of the
    /// state, no RNG.
    /// </summary>
    internal bool GLocModerationActive => _physiology.GLocModerationActive;

    /// <summary>
    /// The pilot's current G tolerance (g, pilot smoothing P6) - the load factor its
    /// commanded turn may resolve to while the cap binds: the moderation ramp (skill-scaled
    /// onset to the floor at full exposure), floored by the deliberate recovery and the
    /// headroom hold. Consumed by the control shaper's G cap (<see
    /// cref="PilotControlShaper"/>). A pure function of the state, no RNG.
    /// </summary>
    internal double GLocTolerance => _physiology.GLocTolerance;

    // --- SA (T3.1b): situational awareness under workload - B2: the model lives in
    // <see cref="PilotPhysiology"/> (UpdateSa is called from UpdateBody, after UpdateGLoc,
    // so an unconscious pilot counts as not working; the reaction gate reads the result
    // when it arms a decision). The pilot's SituationalAwareness property reads through.

    /// <summary>
    /// Re-validate a pending decision against the current sensor picture: the pilot applies
    /// it only if its trigger still holds (it will not evade a missile that was destroyed
    /// during the reaction window, nor break from a radar that stopped tracking, ...).
    /// Called by the reaction gate in <see cref="PilotPhysiology"/> on the gate's expiry.
    /// </summary>
    internal bool Revalidate(BattleSimulation sim, PendingDecision d)
    {
        var a = Aircraft;
        return d.Kind switch
        {
            PendingKind.Evade =>
                (sim.GetEwSuite(a.Id)?.InboundMissile ?? sim.IncomingMissileOn(a.Id)) != null,
            PendingKind.SamBreak => SamBreakWarranted(sim) != null,
            PendingKind.Rtb => a.Fuel < BingoFuel(sim) || a.Integrity < AbortIntegrity || a.Subsystems.Engine <= 0, // T4.3(c): a damage abort stays warranted (integrity only falls); I1: an engine loss stays warranted (the engine does not restart)
            // K1: the tanker diversion stays warranted while the jet is still fuel-critical
            // and the tanker is still alive to receive it. If the tanker is destroyed during
            // the reaction window the decision is dropped - the fuel trigger re-runs next
            // tick and routes the jet home (no tanker in range -> the plain RTB path).
            PendingKind.Refuel =>
                a.Fuel < BingoFuel(sim)
                && d.TargetId is { } tid
                && sim.GetAircraft(tid) is { Alive: true, Landed: false },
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

    /// <summary>Apply a (re-validated) pending decision - called by the reaction gate in
    /// <see cref="PilotPhysiology"/> (immediately when the delay is zero, or on expiry).</summary>
    internal void Apply(BattleSimulation sim, PendingDecision d)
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
                // T4.3(c): name the cause - the fuel call keeps its Fuel event, a damage
                // abort is general information, and I1's engine loss names the glide (a
                // dead engine burns no fuel, so the fuel call cannot be it).
                if (a.Fuel < BingoFuel(sim))
                    sim.RaiseEvent(SimEventType.Fuel, $"{a.Callsign} low fuel, returning to base");
                else if (a.Subsystems.Engine <= 0)
                    sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} engine failure — gliding for base");
                else
                    sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} badly damaged, returning to base");
                break;
            case PendingKind.Refuel:
                // K1: the fuel emergency's alternative - divert to the friendly tanker
                // (latched; the state machine tracks its live position). The transfer
                // itself is the refueling step; the pilot only flies the station-keeping.
                State = PilotState.Refuel;
                StateTime = 0;
                _refuelTankerId = d.TargetId;
                ClearManeuver(); // the diversion supersedes any attack maneuver
                sim.RaiseEvent(SimEventType.Fuel, $"{a.Callsign} low fuel, diverting to tanker");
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
    /// (TaskPoint, events, ...) applied on the way in.
    /// </summary>
    private void SetState(BattleSimulation sim, PilotState to, PendingKind kind, int? targetId = null)
    {
        if (State == to) return;
        _physiology.ArmGate(sim,
            new PendingDecision(kind, to, State, ManeuverKind.None, null, 0, targetId));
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

    // (TrySead - the SEAD side action (T3.2(c)) - and TryAntiShip - the I2 anti-ship
    // side action - live in <see cref="PilotWeaponEmployment"/>;
    // the pilot's Update calls them after the state settles, so they run even mid-engagement.)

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
        _battleTick = sim.TickCount; // P3: the tick the intercept low-pass stamps its setpoint with

        StateTime += dt;
        _weapons.TickCooldowns(dt); // launch + post-launch-crank windows (weapon employment, B2)
        if (_flapCooldown > 0) _flapCooldown = Math.Max(0.0, _flapCooldown - dt); // F2: the stub re-start refusal window
        // G-LOC (T3.1a): track the pilot's g-exposure before any decision this tick.
        // While unconscious the pilot is out of control: it flies level flight only - no
        // tactics, no reaction gate (a pending decision waits for the pilot to wake), no
        // safety overrides (an unconscious pilot does not pull up; the flight model's own
        // stall dive and terrain rules still apply).
        _physiology.UpdateGLoc(sim, dt);
        // SA (T3.1b): track the pilot's workload before any decision this tick. An
        // unconscious pilot is out of control (not working), so their SA recovers while
        // they are out; the reaction gate reads the updated SA when it arms a decision.
        _physiology.UpdateSa(sim, dt);
        if (IsUnconscious)
        {
            TurnCommand = 0;   // wings level
            ClimbCommand = 0;  // level flight
            RollCommand = 0;   // no roll
            return;
        }
        // An expired reaction decision applies before the branches run.
        _physiology.TickGate(sim, dt);
        // Reset the roll each tick; only an active roll-based maneuver re-sets it.
        RollCommand = 0;
        var w = sim.WeatherAt(a.Pos); // T3.3: the field at the jet's own position/altitude
        _weapons.SetWeather(w); // keep the sensor-range gate + the launch-envelope range estimate (T2.1b) current

        var ew = sim.GetEwSuite(a.Id);

        // 1. Missile inbound (missile-approach warning from the EW suite) overrides everything.
        var threat = ew?.InboundMissile ?? sim.IncomingMissileOn(a.Id);
        // G-aware flight (P6): the deliberate-recovery flag advances on the pilot's own
        // threat read - exposure elevated + the threat picture allowing (no inbound missile)
        // eases the tolerance to the floor and lets the exposure decay instead of riding the
        // turn to blackout; a threat ends the recovery (the pilot keeps pulling what it must).
        _physiology.UpdateGRecovering(threat is not null);
        if (threat != null)
        {
            // N5 lever 2: draw this missile's break scatter once per engagement (the
            // evasion layer stays RNG-free - the pilot owns the draw side). A top-skill
            // pilot draws nothing (BreakScatter.Draw's skill rule).
            if (_breakScatterForId != threat.Id)
            {
                _breakScatterForId = threat.Id;
                _breakScatter = BreakScatter.Draw(sim, a.Skill);
            }
            if (State != PilotState.Evade)
            {
                // A new inbound missile is a discrete decision: hold it for the reaction
                // time (the pilot keeps its current plan meanwhile). With ReactionTime == 0
                // it applies immediately - the pre-delay behaviour.
                _physiology.ArmGate(sim,
                    new PendingDecision(PendingKind.Evade, PilotState.Evade, State,
                        ManeuverKind.None, null, 0));
            }
            if (State == PilotState.Evade)
            {
                // X10: evade on the MAW's *estimated* position (bearing + rough range), not
                // the missile's true position - a passive MAW cannot know the missile exactly.
                // (The fallback to the true position only applies to a pilot-less-of-EW-suite
                // aircraft, which the built-in scenarios never create.) N5: the break scatter
                // rides on top - the commit latency and the rotated aim.
                var estimate = ew?.InboundMissileEstimate ?? threat.Pos;
                _evasion.DoEvade(sim, estimate, threat, _breakScatter, dt);
                ApplyAltitudeSafety(sim); // a low evasion must not dive into the ground
                return;
            }
            // Gated: the pilot has not reacted yet - keep flying the current plan (fall
            // through to the state machine below).
        }

        // Exiting evade once the threat is gone.
        if (State == PilotState.Evade)
        {
            a.Afterburner = false;
            // Q4: the threat persists only while we hold a contact on it - a dead or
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
        // flight model forces a dive (ClimbRate <= -20) until speed recovers. The pilot
        // can't cancel that dive directly - the pull-up command only takes effect through
        // the climb smoothing once the stall clears - so it sets up the recovery instead:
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
        //    weapon spec) - the position is the RWR's own coarse measurement.
        //    The break-away is a discrete decision: on its rising edge (RWR alerting +
        //    inside the envelope) it is held for the reaction time and the pilot keeps its
        //    current plan; once engaged it is a continuous command issued every tick while
        //    the RWR stays alerting inside the envelope.
        var samBreak = SamBreakWarranted(sim);
        if (samBreak is { } sb)
        {
            if (!_samBreakEngaged)
                _physiology.ArmGate(sim, new PendingDecision(PendingKind.SamBreak, State, State,
                    ManeuverKind.None, null, 0));
            if (_samBreakEngaged)
            {
                var away = Vec3.HeadingOf(a.Pos - sb.Estimate);
                var err = MathUtil.WrapAngle(away - a.Heading);
                TurnCommand = _shaper.CapOverrideTurn(MathUtil.Clamp(err * 2.5, -MaxTurn, MaxTurn));
                ClimbCommand = a.Altitude > 12_000 ? -100 : 100; // pop out of the envelope
                a.Throttle = 1.0;
                a.Afterburner = true;
                ApplyAltitudeSafety(sim); // a low break-away must not reach the ground
                return;
            }
            // Gated: the pilot has not reacted yet - keep flying the current plan (fall
            // through to the state machine below).
        }
        else
        {
            _samBreakEngaged = false; // the RWR is quiet, or we left the envelope
        }

        // 2. Return to base - fuel emergency, damage, or no weapons left (T4.3c, C1).
        // Fuel: the distance-aware bingo level (the fuel needed to reach base at the
        // current airspeed plus the reserve to hold on arrival; a jet far from base RTBs
        // earlier than one near it). Damage: a badly damaged airframe (Integrity below the
        // abort threshold) ends the sortie - the attrition feed (a wounded pilot flies home
        // and lands instead of keeping the fight, so a faction that bleeds damage runs out
        // of fighters; the battle-end check reads a landed jet as out of the fight).
        // Weapons (C1): a jet with no air-to-air weapons left (no missiles - anti-radiation
        // rounds are SEAD ground weapons - and no gun rounds) has no mission in the air
        // fight: it goes home instead of ghosting (the measured BVR residual - dry jets sat
        // in Engage/Loiter 200+ km from base for thousands of seconds while the battle timed
        // out around them). One deferral: a pilot whose *last* shot is still in the air
        // supports it to resolution first (the T2.1c post-launch crank - abandoning the crank
        // while the missile flies would strand the last shot), so the trigger waits for the
        // outgoing missile to resolve. RTB is a discrete decision: held for the reaction time
        // (the pilot keeps its current plan meanwhile); with ReactionTime == 0 it applies
        // immediately.
        //
        // K1: the fuel emergency's alternative - a jet below bingo diverts to a friendly
        // tanker within the diversion range instead of heading home (tanker tasking is
        // faction knowledge, the same principle as the shared ground picture), tops off,
        // and resumes its mission. Damage and weapons exhaustion keep the old path: a
        // wounded or unarmed jet goes home, not to a tanker - and the damage RTB preempts
        // a pending diversion (the gate's priority: Rtb 2 < Refuel 3).
        //
        // K1: the weapons trigger is fighter-only - a support airframe (AWACS, tanker)
        // carries no weapons by design, so "no weapons left" is not an emergency for it:
        // its mission is the picture / the track, and it keeps flying (the fuel and
        // damage triggers still apply). Without the role gate a support jet armed an
        // unwarranted Rtb decision every tick - rejected on expiry (its fuel and
        // integrity are fine) and re-armed forever, the same arm/reject/re-arm churn
        // that froze a receiver's state machine during K1's bring-up. Pre-K1 every
        // airframe is a Fighter, so the gate changes nothing for the existing roster.
        var weaponsExpended = a.Model.Role == AirframeRole.Fighter
            && !a.Loadout.HasAirToAirWeapons
            && !sim.Missiles.Any(m => m.Alive && m.LauncherId == a.Id);
        if (a.Fuel < BingoFuel(sim) && State is not (PilotState.Rtb or PilotState.Refuel))
        {
            var tanker = NearestFriendlyTanker(sim);
            if (tanker != null)
                SetState(sim, PilotState.Refuel, PendingKind.Refuel, tanker.Id);
            else
                SetState(sim, PilotState.Rtb, PendingKind.Rtb);
        }
        if ((a.Integrity < AbortIntegrity || weaponsExpended) && State != PilotState.Rtb)
            SetState(sim, PilotState.Rtb, PendingKind.Rtb);

        // 2b. Engine loss (I1 - subsystem damage): the mission effect of a dead engine.
        // The jet glides (thrust is zero - the flight model's engine factor carries it);
        // the pilot decides from the energy state: base inside the glide reach
        // (Tuning.Subsystems.GlideRatio x AGL) -> head home (the gated RTB decision - it
        // may still crash short, the honest outcome of a good decision on imperfect
        // physics); out of reach -> eject, now (an emergency is not held for the reaction
        // time - the jet is lost, the pilot bailed out: a mission kill, measurable in the
        // log). A jet already gliding (Rtb) keeps gliding; a pilot-less jet glides and
        // crashes - nobody is flying it.
        if (a.Subsystems.Engine <= 0 && State != PilotState.Rtb)
        {
            HandleEngineLoss(sim);
            if (!a.Alive) return; // ejected - the jet is gone; nothing left to fly this tick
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
                // K1: a tanker holds its racetrack track, not a loiter circle
                // (see RefuelTrack). Before the fighter resume logic: a tanker leader
                // never resumes the search - EnterEngage's role gate would bounce it
                // back here anyway, and re-arming that bounce every tick is churn.
                if (a.Model.Role == AirframeRole.Tanker)
                {
                    RefuelTrack(sim, dt);
                    break;
                }

                // The leader never loiters under an Engage order: it resumes the
                // search/intercept so the squadron keeps closing on the enemy. A resume
                // transition is a discrete decision (held for the reaction time); with
                // ReactionTime == 0 it applies immediately.
                //
                // K1: fighter-only - a support airframe holds its station (the
                // EnterEngage role gate's promise: an Engage order does not turn an
                // AWACS into a fighter). The tanker returns to its racetrack above;
                // the AWACS keeps the slot here. Pre-K1 every airframe is a Fighter,
                // so the gate changes nothing for the existing roster.
                if (Squadron.RoleOf(a) == 0 && Squadron.Order.Kind == OrderKind.Engage
                    && a.Model.Role == AirframeRole.Fighter)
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
                    // (held for the reaction time - the pilot keeps flying its last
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
                //     Alive - it made it home, not a loss).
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

            case PilotState.Refuel:
            {
                // K1: divert to the friendly tanker and hold station while it offloads
                // (the transfer itself is the refueling step - pure state, no pilot
                // involvement). The jet tracks the tanker's live position: the tanker is
                // friendly, and its tasking position is mission knowledge (the same
                // principle as the RTB's base position). Three exits, all decided here:
                //  - the tanker is gone -> head home (the fuel emergency stands);
                //  - the receiver is full -> resume the mission through the order machinery
                //    (the same resume the Reform uses: a leader under an Engage order
                //    resumes the search/intercept; wingmen hold station);
                //  - the tanker has nothing left to give (it is at its own reserve) and
                //    the jet is on top of it -> head home; holding station for fuel that
                //    will not come serves no one.
                // The exits are idempotent under the reaction gate: a decision is
                // armed and held for the reaction time, so this case re-runs every
                // tick until it applies - an exit must re-arm the *same* decision
                // (the gate ignores a re-trigger of what is already pending and does
                // not reset its timer) and must mutate nothing that would make the
                // *next* tick take a different exit. The tanker id is deliberately
                // *not* cleared here: an earlier version cleared it on the full-tank
                // exit, and the next tick's "tanker gone" exit read the null id as a
                // lost tanker and armed an RTB - which preempts the pending resume
                // (priority 2 vs 4) and, being itself unwarranted (the jet is full),
                // was rejected on expiry and re-armed forever: the jet held station
                // on a full tank indefinitely, commands frozen (measured). The id is
                // re-assigned by every new diversion (Apply), so a stale one is
                // never read.
                var tanker = _refuelTankerId is { } tid ? sim.GetAircraft(tid) : null;
                if (tanker is not { Alive: true, Landed: false })
                {
                    SetState(sim, PilotState.Rtb, PendingKind.Rtb);
                    break;
                }
                if (a.Model.FuelCapacity - a.Fuel <= 0)
                {
                    var to = (Squadron.RoleOf(a) == 0 && Squadron.Order.Kind == OrderKind.Engage)
                        ? PilotState.Engage
                        : PilotState.Loiter;
                    SetState(sim, to, PendingKind.StateChange);
                    break;
                }
                if (tanker.Fuel - tanker.Model.FuelReserve <= 0
                    && CloseEnough(tanker.Pos, Tuning.Refueling.Envelope * 2))
                {
                    SetState(sim, PilotState.Rtb, PendingKind.Rtb);
                    break;
                }
                // Station-keeping: the approach law (RefuelApproach) - braking-curve
                // dash, then terminal station-keep on the hold point astern. The tanker
                // flies a straight refueling track (RefuelTrack), so the rendezvous is a
                // lead-intercept the law closes and holds; the transfer itself is the
                // refueling step's, not the pilot's - the jet just has to hold the wake.
                RefuelApproach(sim, tanker, dt);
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
        // gate is armed the branch is skipped entirely - running it would clear the
        // current maneuver and leave the pilot coasting, so the pilot keeps its plan.
        if (HasLiveMate() && State != PilotState.Evade && _physiology.GateFree)
        {
            var headOn = _evasion.HeadOnAircraft(sim);
            if (headOn != null)
            {
                if (_maneuver != ManeuverKind.ThachWeave)
                    ClearManeuver(); // the head-on threat supersedes any other maneuver
                _evasion.DoThachWeave(sim, headOn, dt);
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
            TurnCommand = _shaper.CapOverrideTurn(MathUtil.Clamp(err * 2.5, -MaxTurn, MaxTurn));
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
    /// <see cref="ApplyAltitudeSafety"/> - the early-return safety states (missile inbound,
    /// stall recovery, SAM avoidance) and the final check - so no tactical state or maneuver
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
    /// altitude (from the energy bleed of combat turns - a hard turn's induced drag consumes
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
    /// airspeed plus the reserve to hold on arrival. Distance-aware - a jet far from base
    /// has a higher bingo than one near it, so it RTBs earlier. Honest: the jet's own
    /// position, airspeed, and burn model, plus the base (public map info). No RNG. Used by
    /// the RTB decision (above), the K1 tanker diversion (the fuel emergency's alternative),
    /// and the radio "Bingo fuel" call (<see cref="PilotRadio"/>).
    /// </summary>
    internal double BingoFuel(BattleSimulation sim)
    {
        var a = Aircraft;
        var basePos = sim.Area.BasePosition(Squadron.Faction);
        var dist = a.DistanceTo(basePos);
        var speed = Math.Max(a.Airspeed, a.Model.StallSpeed); // avoid a blowup when very slow
        return dist / speed * a.MilitaryFuelFlow + a.Model.FuelReserve;
    }

    /// <summary>
    /// The nearest friendly tanker within the diversion range (K1), or null. Tanker
    /// tasking is faction mission knowledge - the same principle as the RTB decision's
    /// base position (public map info): the tanker's station-keeping broadcast reaches
    /// the whole faction, so the diversion range is a doctrine choice
    /// (<see cref="Tuning.Refueling.DiversionRange"/>), not a sensor limit. Only fighters
    /// divert - support airframes (AWACS, tanker) keep the plain RTB path. Excludes self
    /// (a jet never diverts to itself) and dead/landed tankers. Iterates the battle's
    /// stable aircraft order with a strict distance improvement, so the choice is
    /// deterministic. No RNG.
    /// </summary>
    private Aircraft? NearestFriendlyTanker(BattleSimulation sim)
    {
        var a = Aircraft;
        if (a.Model.Role != AirframeRole.Fighter) return null;
        Aircraft? best = null;
        var bestDist = double.MaxValue;
        foreach (var t in sim.Aircraft)
        {
            if (t.Id == a.Id) continue;
            if (t.Model.Role != AirframeRole.Tanker) continue;
            if (t.Faction != a.Faction || !t.Alive || t.Landed) continue;
            var d = a.DistanceTo(t);
            if (d <= Tuning.Refueling.DiversionRange && d < bestDist)
            {
                best = t;
                bestDist = d;
            }
        }
        return best;
    }

    /// <summary>
    /// The mission effect of an engine loss (I1): glide home, or eject. The decision is
    /// the energy state's, deterministic (no RNG): base inside the glide reach
    /// (<see cref="Tuning.Subsystems.GlideRatio"/> x above-ground altitude) -> the gated
    /// RTB decision (the pilot heads home under gravity - the flight model's dead-engine
    /// descent is worse than the clean-glide figure, so it may still crash short, the
    /// honest outcome of a good decision on imperfect physics); out of reach -> eject,
    /// immediately (an emergency is not held for the reaction time): the jet is lost -
    /// <see cref="FlightModel.Destroy"/> retires it (not flying, not landed safely) and
    /// the <see cref="SimEventType.Ejected"/> event names the cause. A mission kill:
    /// measurable in the log, not a shoot-down (the weapon's Pk is not credited with it;
    /// the shot that caused the loss is recorded as the hit it was).
    /// </summary>
    private void HandleEngineLoss(BattleSimulation sim)
    {
        var a = Aircraft;
        var basePos = sim.Area.BasePosition(Squadron.Faction);
        var agl = a.Altitude - sim.Area.Terrain.HeightAt(a.Pos.X, a.Pos.Y);
        var glideReach = Tuning.Subsystems.GlideRatio * Math.Max(0.0, agl);
        if (a.DistanceTo(basePos) <= glideReach)
        {
            // Base is inside the glide reach: head home (the re-validation keeps the
            // decision warranted - the engine does not restart).
            SetState(sim, PilotState.Rtb, PendingKind.Rtb);
        }
        else
        {
            // Out of reach: eject - the jet is lost, the pilot bailed out.
            FlightModel.Destroy(a, "ejected");
            sim.RaiseEvent(SimEventType.Ejected, $"{a.Callsign} ejected — engine failure");
        }
    }

    /// <summary>
    /// The integrity level below which a pilot aborts the mission (T4.3c): a badly
    /// damaged airframe - a missile hit that did not destroy the jet (fuze damage
    /// 0.5-0.9) or sustained gun damage - ends the sortie. The pilot RTBs exactly like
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
    /// visual range (the same formula the sensor uses). Honest - the pilot knows its own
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
        // contact means re-acquire - the pilot cannot tell death from loss; it just sees the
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
            // Gated: the attack entry is held for the reaction time - keep closing on the
            // target (fall through to the closing logic below).
        }

        // Closing but not yet in envelope (or the attack entry is gated). BFM only starts
        // at WVR / after the merge: a pilot does not run close-in combat maneuvers beyond
        // visual range - at BVR it flies a plain intercept.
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
        // fires only when the merge is still a problem - fast, with the energy to shed
        // it, and closing hard or still far. A gentle close at guns range is not an
        // overshoot risk, so no yo-yo (and none re-starts after one exits).
        if (_maneuver == ManeuverKind.None && wvr)
        {
            var state = BfmState.Of(a, contact.EstimatedPosition, contact.EstimatedVelocity);
            // F3: the merge yo-yo is gated on climb authority at the up-leg power setting
            // (CanClimbShed): above the merge-speed band no airframe in the catalog can hold
            // a real climb there on half throttle (measured: the authority is negative for
            // every jet at 0.8+ MaxSpeed), so the gate binds exactly where the stub pathology
            // lives - a flat glide that bleeds the energy the yo-yo exists to shed. Below the
            // floor the pilot keeps converging (the plain intercept) instead.
            if (BfmController.HighYoYoTrigger(a, state) && CanClimbShed(sim))
                StartManeuver(ManeuverKind.HighYoYo, contact.EstimatedPosition, 0,
                    contact.EstimatedVelocity);
            // T2.5d: aspect-aware defense. If the reference is behind us (in our rear
            // hemisphere) and close, we are the defender - a plain pursuit of a reference
            // behind us orbits (both pilots chase each other and neither breaks the gun
            // solution). Run a defensive maneuver (break/scissors/extension by energy) to
            // break its solution instead. The closed loop ends it when the geometry
            // resolves - the reference swings out of the rear hemisphere or the range opens
            // (the trigger's complement, flagged so the exit rule knows this is an aircraft
            // threat, not an inbound missile) - and the pilot re-evaluates from there.
            else if (BfmController.DefenseTrigger(a, state))
                StartManeuver(BfmController.DefensiveManeuver(a, state),
                    contact.EstimatedPosition, 0, contact.EstimatedVelocity, defense: true);
        }

        _wasInVisualRange = wvr; // remember for next tick's pre-engagement spread edge
        if (_maneuver != ManeuverKind.None && StepManeuver(contact.EstimatedPosition, contact.EstimatedVelocity, dt))
            return;
        NavigateTo(InterceptPoint(contact, dt), dt);
    }

    private void DoAttack(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        var target = TargetId.HasValue ? sim.GetAircraft(TargetId.Value) : null;
        var contact = target != null ? ContactFor(target.Id) : null;
        // Q4: the pilot knows the target only through its contact; a dead or lost target has
        // no contact, so a lost contact ends the attack (the pilot cannot tell death from
        // loss - it just sees the track go and reforms).
        // A forced transition, not a decision: the pilot cannot "wait" to lose a target it can
        // no longer see - there is nothing left to attack. Applied immediately (not gated);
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
        // Whether the target is within visual range (WVR / after the merge). BFM - the
        // combat spread and the close-in energy work - only starts at WVR; at BVR the
        // element flies a plain intercept. Honest: the pilot's own weather-adjusted visual
        // range, never the target's.
        var wvr = InVisualRange(sim, contact);

        // Fire a missile if in envelope (with a skill-scaled reaction delay). The
        // weapons aim on the sensor contact (estimated position/velocity), not truth.
        // The selection + launch machinery (the envelope gates, the cooldown, the
        // post-launch crank) lives in <see cref="PilotWeaponEmployment"/> (B2); the
        // post-launch spread maneuver and the radio call - tactics / the pilot's edge -
        // stay here.
        var launched = _weapons.TryLaunchMissile(sim, contact, dist);
        if (launched != null)
        {
            _radio.SetLaunched(launched); // the radio step turns this into a "Fox N" call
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

        NavigateTo(InterceptPoint(contact, dt), dt);

        // Post-launch crank (T2.1c): after a launch the pilot cranks (afterburner) for a
        // short window to gain the speed/energy to out-run a counter-attack. NavigateTo
        // only cranks when the target is > 10 km away, so this closes that gap: a close-in
        // launch (the common case) still gets the afterburner. Gated on the same fuel
        // reserve the navigation uses, so a fuel-critical pilot does not burn its reserve.
        if (_weapons.PostLaunchCrankArmed && a.Fuel > a.Model.FuelReserve * 3)
            a.Afterburner = true;
    }

    // (The evasion layer - DoEvade (the maneuver selection for the situation, the F-pole
    // estimate from the MAW's picture, and the hard-break fallback) and the head-on defense
    // (HeadOnAircraft / DoThachWeave) - lives in <see cref="PilotEvasion"/> (B2); the
    // missile-inbound branch and the head-on branch above call into it. The SAM break-away
    // stays in the pilot: it is a gated EW side action wired to the reaction gate and the
    // re-validation, not a maneuver selection.)

    // --- Control shaping (pilot smoothing P2) -------------------------------------------

    /// <summary>
    /// Shapes a turn command for the evasion layer's hard-break fallback: the shaper's
    /// evade channel (the evade gain, deadband, derivative damping, slew cap - see
    /// <see cref="PilotControlShaper"/>). The layer reaches it through here (the same
    /// read-through surface the other collaborators use) rather than holding the
    /// collaborator itself; the navigation path calls the shaper directly.
    /// </summary>
    internal double ShapedEvadeTurn(double err, double dt) => _shaper.ShapeEvadeTurn(err, dt);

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
    internal void StartManeuver(ManeuverKind kind, Vec3? reference, int side = 0, Vec3? refVel = null,
        bool defense = false)
    {
        var wasNone = _maneuver == ManeuverKind.None;
        if (wasNone && kind != ManeuverKind.None && ReactionTime > 0 &&
            State is not (PilotState.Evade or PilotState.Attack))
        {
            // A new maneuver is a discrete decision: hold it for the reaction time (the
            // pilot keeps its current plan meanwhile). The gate logic - preemption only by
            // a strictly more urgent pending decision, and the same-priority rule that
            // the pilot does not re-think a maneuver it is already committed to - lives in
            // <see cref="PilotPhysiology.HoldManeuverDecision"/>; both of its paths hold,
            // so the immediate start is skipped either way.
            _physiology.HoldManeuverDecision(kind, reference, side, refVel, defense);
            return; // do not start yet
        }
        BeginManeuver(kind, reference, side, refVel, defense);
    }

    /// <summary>
    /// Begin running <paramref name="kind"/> without the reaction gate - for the immediate
    /// (Evade/Attack) response maneuvers and for applying a pending (gated) maneuver on the
    /// gate's expiry. <paramref name="defense"/> marks a maneuver started by the defensive
    /// trigger (T2.5d), which the scissors family's exit rule reads.
    /// </summary>
    private void BeginManeuver(ManeuverKind kind, Vec3? reference, int side, Vec3? refVel = null,
        bool defense = false)
    {
        // G-aware flight (pilot smoothing P6): a sustained-G turn commit that would black
        // the pilot out does not start while exposure is elevated (or while the post-blackout
        // cautious window runs) - the trigger check reads the exposure clock. The gate is on
        // the start decision only: the BFM layer's minimums and exit rules are untouched
        // (principle 4), a maneuver already running finishes its committed window, and the
        // pending application is covered too (a decision armed at low exposure does not
        // begin at high). The short hard pulls (the break, the pitchback - the missile/guns
        // defense reflexes) are not sustained commits and stay free.
        if (Maneuvers.SustainedTurn(kind) && _physiology.GlocBlocksSustainedCommit)
            return; // do not begin - the pilot keeps its current plan
        // F2 flap guard: a stub - a maneuver that ended before 1.5x its minimum hold - is
        // not re-started for the cooldown (the same kind, the same geometry, the same stub:
        // the 1.1 s flap cycle of a stub start, a tick of fallback, a re-start). On the
        // refused ticks the caller's fallback keeps the job alive (the evasion's hard break
        // is not a maneuver and is never gated); a different kind is never refused (the
        // pilot adapts to the situation), and a maneuver already running is untouched.
        if (kind != ManeuverKind.None && kind == _flapKind && _flapCooldown > 0)
            return; // do not begin - the pilot keeps its current plan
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
    /// F3: whether this jet can hold a real climb at the power the energy-climb family's
    /// up-leg flies - 0.5 military throttle, no afterburner (the <c>YoYo</c> law's setting):
    /// the climb-authority gate on the climb-shed selections (DoEngage's HighYoYo, the
    /// evasion fast-branch's HighYoYoDefense/Pitchback). Below <see
    /// cref="Tuning.Pilot.YoYoClimbAuthorityFloor"/> the jet flies a flat glide at that
    /// setting - it bleeds the speed the maneuver exists to manage without gaining any
    /// altitude - so the selection falls through instead. Measured over the whole 36-airframe
    /// catalog: no airframe reaches the floor in the merge-speed band at up-leg power (the
    /// authority is negative for every jet at 0.8+ MaxSpeed), so the gate binds exactly where
    /// the stub pathology lives. Honest sensing: the jet's own live state and its own weather.
    /// </summary>
    internal bool CanClimbShed(BattleSimulation sim) =>
        FlightModel.ClimbAuthority(Aircraft, 0.5, sim.WeatherAt(Aircraft.Pos))
            >= Tuning.Pilot.YoYoClimbAuthorityFloor;

    /// <summary>
    /// Advance the active maneuver by one tick, writing its commands to the control outputs.
    /// <paramref name="reference"/> is the reference position (target/threat estimate);
    /// <paramref name="refVel"/> its velocity estimate (zero for static references such as
    /// a formation slot). Returns true if the maneuver is still active after this tick,
    /// false if it just completed (and was cleared).
    ///
    /// <para>The closed loop (T2.5c): the commands come from the <see cref="BfmController"/>
    /// on the live <see cref="BfmState"/>, not from a fixed-duration profile - the turn and
    /// climb follow the geometry and energy each tick. The maneuver ends when its exit
    /// condition is met (the geometry/energy that triggered it no longer holds) or when the
    /// safety cap is reached; a minimum duration keeps a just-started maneuver committed so
    /// an already-true exit condition cannot make it flap.</para>
    /// </summary>
    internal bool StepManeuver(Vec3? reference, Vec3 refVel, double dt)
    {
        if (_maneuver == ManeuverKind.None) return false;
        var firstTick = _maneuverTime == 0;
        _maneuverTime += dt;
        var a = Aircraft;
        // A self-contained maneuver (null reference) gets a neutral reference a body-length
        // ahead of own: the laws that use it (none do - they are wings-level) see a level,
        // non-closing picture, and the state stays well-defined.
        var refPos = reference ?? a.Pos + a.Velocity;
        var state = BfmState.Of(a, refPos, refVel);
        if (firstTick)
            _maneuverStart = state; // the geometry the maneuver was started against
        var cmds = BfmController.Commands(a, state, _maneuver, _maneuverSide, _maneuverStart);
        // The G cap (the residual G-LOC fix, 2026-12-16): the maneuver's turn command is
        // bounded by the pilot's current G tolerance, so a maneuver eases off as the
        // exposure clock fills instead of riding the saturated turn (the 13 g instantaneous
        // ceiling at combat speed, ~2x the 7-9 g threshold) to a blackout. Below the
        // G-awareness line the cap lifts and the maneuver flies free; the BFM law itself is
        // untouched (principle 4 - only the Pilot's application of the command is bounded).
        TurnCommand = _shaper.CapManeuverTurn(cmds.Turn);
        ClimbCommand = cmds.Climb;
        RollCommand = cmds.Roll;
        a.Throttle = cmds.Throttle;
        a.Afterburner = cmds.Afterburner;
        var minDuration = BfmController.Durations(_maneuver).MinDuration;
        var maxDuration = BfmController.CommitBackstop(_maneuver);
        var exited = _maneuverTime >= maxDuration ||
            (_maneuverTime >= minDuration &&
             BfmController.ShouldExit(a, state, _maneuver, _maneuverSide, _maneuverStart,
                 _maneuverIsDefense));
        if (exited)
        {
            // F2: record a stub - the maneuver ended before 1.5x its minimum hold, so it
            // never got past the stub phase (its exit condition was already true at start).
            // The re-start refusal (BeginManeuver) breaks the flap cycle; a maneuver that
            // flew its minimum and beyond is not a stub and is never recorded.
            if (_maneuverTime < 1.5 * minDuration)
            {
                _flapKind = _maneuver;
                _flapCooldown = Tuning.Pilot.FlapCooldownSeconds;
            }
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
    internal int RoleSide() => Squadron.RoleOf(Aircraft) % 2 == 0 ? 1 : -1;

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
            // Join on the mate's (estimated) reference - position *and* velocity - so the
            // element flies the same closed-loop picture.
            StartManeuver(matePilot.ActiveManeuver, matePilot.ManeuverReference, RoleSide(),
                matePilot.ManeuverReferenceVelocity);
            return StepManeuver(matePilot.ManeuverReference, matePilot.ManeuverReferenceVelocity, dt);
        }
        return false;
    }

    // U5 (2026-12-26): the forward guns cone (rad) - the target inside this cone (small
    // |Aspect|, roughly ahead of the nose) is a *live solution*: sustaining the pursuit
    // (NavigateTo(InterceptPoint) + guns) keeps it, and committing an attack maneuver
    // throws it away. The hold branch is chosen, not absent. π/3 (60°) is generous
    // enough to cover the pursuit arc without committing a repositioning maneuver.
    private const double AttackConeRad = Math.PI / 3;

    // U5: the commit hysteresis window (ticks) - the geometry must have been off the
    // solution cone for this many consecutive ticks (1.0 s at the 0.1 s cadence) before
    // the commit branch fires. The selection-layer mirror of the F2 flap guard: no
    // flicker between hold and commit when the target hovers at the cone edge.
    private const int OffSolutionWindowTicks = 10;

    /// <summary>
    /// Pick the maneuver for a guns-range attack. If a live wingman is attacking the same
    /// target, the two converge on it: a sandwich (one high, one low) when the target is
    /// above or below, a pincer (converging from opposite flanks) when it is level - either
    /// way the defender cannot cover both. Otherwise, if a free wingman is nearby, the
    /// element runs an offensive split (each attacks from a different direction). Otherwise
    /// a solo attack (U5): <b>position first</b> - the target inside the forward guns cone
    /// (<see cref="AttackConeRad"/>) is a live solution, so the pilot <b>holds</b> the
    /// pursuit (the chosen no-maneuver branch; <see cref="DoAttack"/> falls through to
    /// NavigateTo + guns) instead of committing a maneuver that throws it away. Off the
    /// cone - and past the <see cref="OffSolutionWindowTicks"/> hysteresis window - the
    /// commit is energy/aspect-aware (<see cref="SoloAttackCommit"/>): a rear-hemisphere
    /// threat routes to the defensive law, an energy-poor jet extends to regain its speed,
    /// and an energy-rich jet flies the existing family (high-side pass above, the
    /// high-G/regular barrel roll by energy).
    /// </summary>
    internal void SelectAttackManeuver(BattleSimulation sim, Contact contact)
    {
        var a = Aircraft;
        var targetAlt = contact.EstimatedPosition.Z;
        var targetLevel = Math.Abs(targetAlt - a.Altitude) < 500;

        // A live wingman attacking the same target converges with us on it.
        var mateAttacking = Squadron.Members.Any(m => m.Alive && m.Id != a.Id &&
            sim.GetPilot(m.Id) is { TargetId: { } tid } && tid == TargetId);
        if (mateAttacking)
        {
            // Above/below: a sandwich (leader high, wingman low). Level: a pincer
            // (converging from opposite flanks) - the defender cannot cover both.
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

        // Solo (U5): position first, then energy. Build the BFM state from the contact's
        // estimates (honest sensing - the pilot's own picture, never truth) and split on
        // geometry + energy instead of always committing.
        var state = BfmState.Of(a, contact.EstimatedPosition, contact.EstimatedVelocity);

        // Hold branch: the target is inside the forward guns cone - a live solution.
        // Sustaining the pursuit (DoAttack falls through to NavigateTo(InterceptPoint) +
        // guns) keeps it; committing an attack maneuver throws it away. Chosen, not absent.
        if (Math.Abs(state.Aspect) < AttackConeRad)
        {
            _offSolutionTicks = 0;
            return;
        }

        // Commit hysteresis: the geometry must have been off-solution for the minimum
        // window before committing (the flicker guard - a target hovering at the cone
        // edge does not make the pilot oscillate between flying the maneuver and holding).
        _offSolutionTicks++;
        if (_offSolutionTicks < OffSolutionWindowTicks)
            return;

        // Commit branch: the energy/aspect-aware selection.
        var maneuver = SoloAttackCommit(a, state);
        StartManeuver(maneuver, contact.EstimatedPosition, 0, contact.EstimatedVelocity,
            defense: BfmController.DefenseTrigger(a, state));
    }

    /// <summary>
    /// The solo attack commit selection (U5): what maneuver to fly when the target is
    /// <b>off</b> the forward guns cone (the caller has already established the hold
    /// branch does not apply and the hysteresis window has elapsed). Pure function of
    /// the <see cref="BfmState"/> (honest sensing, deterministic) - testable in isolation.
    ///
    /// <para>The selection reads the energy and the aspect, not just the altitude:
    /// <list type="bullet">
    /// <item>A <b>rear-hemisphere threat</b> (the <see cref="BfmController.DefenseTrigger"/>
    /// geometry - angle-off past ~100°, close enough to be a guns/missile threat) routes to
    /// the energy-aware <see cref="BfmController.DefensiveManeuver"/> (the T2.5d law): the
    /// pilot gains position <i>defensively</i> with speed and altitude, not offensively.</item>
    /// <item><b>Energy-poor</b> (at/below the corner, <see cref="BfmState.PsMargin"/> &lt; 0):
    /// the jet cannot buy position with a sustained turn - it trades altitude for speed
    /// (<see cref="ManeuverKind.UnloadedExtension"/>) and re-positions with the speed it gains.</item>
    /// <item><b>Energy-rich</b> (above the corner): the existing family - a high-side guns
    /// pass when the target is above, the high-G/regular barrel roll by energy.</item>
    /// </list>
    /// </para>
    /// </summary>
    internal static ManeuverKind SoloAttackCommit(Aircraft a, BfmState s)
    {
        // A rear-hemisphere threat at guns range: the defensive law, not an offensive pick.
        if (BfmController.DefenseTrigger(a, s))
            return BfmController.DefensiveManeuver(a, s);

        // Energy-poor: cannot sustain the turn - extend to gain the speed to re-position.
        if (s.PsMargin < 0)
            return ManeuverKind.UnloadedExtension;

        // Energy-rich: the existing family (the altitude band + the speed threshold).
        return s.Elevation > 0
            ? ManeuverKind.HighSideGunsPass
            : (a.Airspeed > a.Model.MaxSpeed * 0.7 ? ManeuverKind.HighGBarrelRoll
                                                   : ManeuverKind.BarrelRollAttack);
    }

    /// <summary>
    /// Pick a repositioning maneuver for reforming when the formation slot is behind us:
    /// a 180° turn is needed, so run a split S from high (dive back), an immelmann from
    /// low (climb back), or a wingover at mid altitude (hold altitude). If the slot is not
    /// behind, no maneuver - plain navigation is the shorter way.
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
    /// Whether a contact is inside any weapon envelope - delegates to
    /// <see cref="PilotWeaponEmployment.InWeaponEnvelope"/> (B2: the envelope machinery
    /// - the no-escape zone and the aspect / track-quality / sensor-range / data-link
    /// gates, and the missile choice - lives in the weapon-employment layer). The state
    /// machine reads this to decide whether a target is worth attacking.
    /// </summary>
    private bool InWeaponEnvelope(Contact c) => _weapons.InWeaponEnvelope(c);

    /// <summary>
    /// Acquire a target from the sensor picture: prefer the squadron leader's current
    /// target if it is detected, otherwise the best (highest-quality) detected target.
    /// Only contacts actually seen by the sensors are eligible - no god view; with the
    /// IFF model on, the squadron's ROE also gates which identifications are engaged.
    /// </summary>
    private Aircraft? AcquireTarget(BattleSimulation sim)
    {
        var a = Aircraft;

        // K1: the acquisition discipline gate - a support airframe (AWACS, tanker)
        // takes no targets. This is the single acquisition choke point (DoEngage's
        // re-acquisition, the Loiter/Escort attack checks, and EnterEngage's wingman
        // acquisition all come through here), so the discipline holds everywhere: a
        // support jet holds its station instead of charging into a fight it cannot -
        // or should not - fight. It still evades when shot at (the missile branch is
        // above the state machine) and is killable like any other airframe.
        if (a.Model.Role != AirframeRole.Fighter)
            return null;

        var leader = Squadron.Leader;
        if (leader != null && leader.Id != a.Id)
        {
            var lp = sim.GetPilot(leader.Id);
            if (lp != null && lp.TargetId.HasValue)
            {
                var lt = sim.GetAircraft(lp.TargetId.Value);
                if (lt is { Alive: true })
                {
                    var lc = ContactFor(lt.Id);
                    if (lc != null && MayEngage(lc, lt, sim))
                        return lt;
                }
            }
        }

        Contact? best = null;
        foreach (var c in a.Contacts)
        {
            var e = sim.GetAircraft(c.TargetId);
            if (e is not { Alive: true }) continue;
            if (!MayEngage(c, e, sim)) continue;
            if (best == null || c.Quality > best.Quality ||
                (Math.Abs(c.Quality - best.Quality) < 0.05 && c.Range < best.Range))
            {
                best = c;
            }
        }

        return best != null ? sim.GetAircraft(best.TargetId) : null;
    }

    /// <summary>
    /// I3: whether this pilot may take <paramref name="target"/> (as seen on
    /// <paramref name="c"/>) as an engagement target. With the IFF model off (the default -
    /// every existing battle) the enemies-only invariant holds, so the check is the bare
    /// "is it not one of us" faction gate. With it on, the squadron's ROE decides, on the
    /// identification the pilot's own picture carries (honest - no truth read).
    /// </summary>
    private bool MayEngage(Contact c, Aircraft target, BattleSimulation sim) =>
        sim.IffEnabled
            ? RoeRules.Permits(Squadron.Roe, c.Identification)
            : target.Faction != Aircraft.Faction;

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
        // P2: the steering and the power ride the shaper - the deadband + P/D + slew law
        // and the throttle/AB latch bands (the pre-P2 laws were a bare P loop at 1.6 and
        // per-tick range comparisons; see Tuning.Pilot).
        TurnCommand = _shaper.ShapeNavTurn(err, dt);
        ClimbCommand = MathUtil.Clamp((dest.Z - a.Altitude) * 0.08, -120, 120);
        _shaper.ShapePower(dist, a.Fuel > a.Model.FuelReserve * 3);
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
    /// K1: the tanker's racetrack track - the refueling-airway pattern real tankers fly:
    /// straight legs at cruise power joined by 180° standard-rate turns, the offset between
    /// the legs emerging from the turn itself. This is what makes the rendezvous tractable:
    /// a receiver station-keeping on a <i>circling</i> tanker (the loiter circle, 2.5 km
    /// radius) beats against it - at formation speed it cannot turn inside the circle, so
    /// pure pursuit diverges (measured: closest approach ~900 m, then loss). On the straight
    /// legs the geometry is a lead-intercept the approach law (<see cref="RefuelApproach"/>)
    /// closes; through the turns the receiver flies the same rate at its own speed
    /// (sustainable for a fighter) while the lead-aim tracks the swinging hold point.
    /// <para>The track needs no anchor: the legs shuttle around the entry point, the slow
    /// lateral drift of a right-turning racetrack is caught by the map-boundary override
    /// (step 3 of <see cref="Update"/>), and stale progress after an interruption (RTB,
    /// evade, the override) self-corrects within one leg or turn - a turn resumed with a
    /// stale reference either completes at once (the heading jump counts) or takes one more
    /// revolution, and a leg odometer simply re-runs. Turn completion is measured, not
    /// commanded: the accumulated <i>actual</i> heading change (the physics eases the bank
    /// and limits the turn, so the command is not the truth).</para>
    /// </summary>
    private void RefuelTrack(BattleSimulation sim, double dt)
    {
        var a = Aircraft;
        if (_trackTurning)
        {
            // The 180° turn at the leg end: a steady right turn at the computed
            // floor - the throttle that sustains the turn at the current speed. A flat
            // cruise figure bleeds the tanker through the turn (measured: 200->150 m/s
            // across the first 180° at 0.6, and the mush persisted for the rest of the
            // run - a receiver cannot hold station on a 150 m/s tanker); the floor is
            // the exact inverse of the sustained-load law, so the turn holds speed.
            TurnCommand = Tuning.Refueling.TrackTurnRate;
            ClimbCommand = 0;
            a.Throttle = FlightModel.ThrottleForSustainedTurn(a, Tuning.Refueling.TrackTurnRate, sim.WeatherAt(a.Pos));
            a.Afterburner = false;
            _trackTurnTotal += MathUtil.WrapAngle(a.Heading - _trackLastHeading);
            _trackLastHeading = a.Heading;
            if (_trackTurnTotal >= Math.PI)
            {
                _trackTurning = false;
                _trackLegFlown = 0; // the offset leg starts fresh
            }
            return;
        }

        // The straight leg: heading and altitude held, at the computed level-flight
        // floor - the throttle that balances drag at the current speed. A flat cruise
        // figure is an unstable crawl for this airframe (measured: on the scenario's
        // warm air the 0.6 equilibrium sits at ~202 m/s, so a 200 m/s start bleeds -
        // reversed command, the deficit grows as the speed drops, and the tanker mushes
        // to its stall floor over the run); the floor is the same law the turn flies, at
        // rate zero, on the scenario's live air density - it holds whatever speed the
        // track is flying, mass- and weather-adaptive. The leg is the stable track a
        // receiver rendezvous on, and the leg the transfer runs on (a full F-16 top-off
        // is ~100 s at the offload rate, ~31 km at cruise, inside one 40 km leg with
        // margin).
        TurnCommand = 0;
        ClimbCommand = 0;
        a.Throttle = FlightModel.ThrottleForSustainedTurn(a, 0.0, sim.WeatherAt(a.Pos));
        a.Afterburner = false;
        _trackLegFlown += a.Speed * dt;
        if (_trackLegFlown >= Tuning.Refueling.TrackLegLength)
        {
            _trackTurning = true;
            _trackTurnTotal = 0;
            _trackLastHeading = a.Heading;
        }
    }

    /// <summary>
    /// K1: station-keeping on the tanker for the refueling transfer - a two-phase
    /// approach law with one derived gate. Steering flies at the hold point
    /// <see cref="Tuning.Refueling.HoldDistance"/> astern of the tanker (the boom position
    /// in effect, at the tanker's altitude); speed flies a <b>braking-curve dash</b> out
    /// beyond the gate - the speed from which the receiver can bleed to the tanker's speed
    /// under a conservative deceleration (<see cref="Tuning.Refueling.BrakeDecel"/>) exactly
    /// at the hold point (v = √(v_t^2 + 2*a*runway), the approach-speed law's shape), capped
    /// at the tanker's speed + <see cref="Tuning.Refueling.StationKeepSpeed"/> so a long
    /// divert dashes in at a join-compatible margin - and a <b>terminal station-keep</b>
    /// P-loop inside it: close the range error at up to
    /// <see cref="Tuning.Refueling.StationKeepClosure"/>, easing proportionally to matched
    /// at the hold point. The gate is the runway at which the two plans meet (the curve's
    /// closure equals the terminal cap), so the hand-over is continuous in speed at any
    /// tanker speed. The curve is the dash's whole arrival plan: it puts the jet on a
    /// flyable deceleration from the first tick - idle when hot, which is the curve's
    /// authority, not a partial cutback - and arrives matched, with no overshoot to beat
    /// against the hold point.
    /// <para>Why the curve for the dash and not a flat speed-match or a range-proportional
    /// margin: measured, both earlier shapes failed. A flat combat-band cruise left the jet
    /// ~15 m/s hot across the band - it overshot the hold point and beat against it in a
    /// slow orbit. A proportional margin bled over a short runway demanded ~2.0 m/s^2 - above
    /// the airframe's whole idle authority (~1.0-1.3 m/s^2 in the refueling band) - and the
    /// jet arrived ~30 m/s hot and orbited; and flown at the dash speed itself (300 m/s,
    /// transonic for the fighter) thrust ~ drag through the wave drag, the sustained bank
    /// floored at 1g, and the jet could not turn with the tanker at all (the heading error
    /// ran away to ~90°). The curve is sized <i>conservative</i> against the measured idle
    /// bleed, so it is always trackable: a cold arrival trails the hold point benignly and
    /// stays in the envelope; a hot one overshoots - the asymmetry the sizing is built
    /// around. Why the terminal phase and not the curve alone: the curve's own closure is
    /// ~ a*runway/v_t - proportional to the range left - so the last miles decay
    /// exponentially and crawl (measured: τ = v_t/a ~ 220 s, 600 m -> 260 m in 300 s at
    /// 1-3 m/s, never decisively arriving); the P-loop closes the range error at a bounded
    /// rate instead, and its cap is sized so the worst-case residual closure stops inside
    /// the envelope's slack. The turn-energy term is what keeps the bank alive while the
    /// jet closes: following the tanker's leg-end turns takes sustained bank, and sustained
    /// bank is thrust-limited, so heading error adds throttle on top of the speed plan. The
    /// tanker's racetrack (<see cref="RefuelTrack"/>) is what makes the hold point a steady
    /// target on the legs; through its 180° turns the jet simply follows the track it can
    /// out-turn. The transfer itself is the refueling step's, not this law's.</para>
    /// </summary>
    private void RefuelApproach(BattleSimulation sim, Aircraft tanker, double dt)
    {
        var a = Aircraft;
        var dist = a.DistanceTo(tanker);

        // Steer at the hold point astern of the tanker (far out, that is effectively the
        // tanker itself; up close, the boom position). No lead: the receiver is faster than
        // the tanker, so direct pursuit of the (steadily moving) hold point converges - a
        // forward lead would put the aim point ahead of the tanker and orbit it instead.
        var fwd = Vec3.FromHeading(tanker.Heading);
        var hold = tanker.Pos - fwd * Tuning.Refueling.HoldDistance;
        var desired = Math.Atan2(hold.X - a.Pos.X, hold.Y - a.Pos.Y);
        var err = MathUtil.WrapAngle(desired - a.Heading);
        TurnCommand = MathUtil.Clamp(err * 1.5, -MaxTurn, MaxTurn);
        ClimbCommand = MathUtil.Clamp((hold.Z - a.Altitude) * 0.08, -60, 60);

        // The closing budget: two phases, one gate. Out beyond the gate the plan is
        // the braking curve - the speed from which the receiver can bleed to the
        // tanker's speed under a conservative deceleration (BrakeDecel) exactly at
        // the hold point (v = √(v_t^2 + 2*a*runway), the approach-speed law's shape),
        // capped at the tanker's speed + StationKeepSpeed so a long divert dashes in
        // at a join-compatible margin instead of arriving hot. The curve is the dash
        // phase's whole arrival plan: it puts the jet on a flyable deceleration from
        // the first tick (idle is the right response when hot - the curve is sized so
        // idle's bleed tracks it) and arrives matched, with no overshoot to beat
        // against the hold point. The earlier proportional-margin sizing failed both
        // ways, measured: bled over too short a runway it demanded ~2.0 m/s^2 - above
        // the airframe's whole authority - and the jet arrived ~30 m/s hot and
        // orbited; flown at the dash speed itself (300 m/s, transonic for the fighter)
        // thrust ~ drag through the wave drag, the sustained bank floored at 1g, and
        // the jet could not turn with the tanker at all.
        //
        // Inside the gate the curve's own shape turns against the last miles: its
        // closure is ~ a*runway/v_t - proportional to the range left - so the range
        // decays exponentially and the final approach crawls (measured: τ = v_t/a
        // ~ 220 s at the tanker's cruise, 600 m -> 260 m in 300 s at 1-3 m/s, never
        // decisively arriving). The terminal phase is a distance P-loop instead: close
        // the range error at up to StationKeepClosure, easing proportionally inside
        // the last band so the arrival eases to matched instead of stepping. The gate
        // is derived, not tuned: the runway at which the curve's closure equals the
        // terminal cap - the hand-over is continuous in speed at any tanker speed -
        // and the terminal cap is sized against the envelope's slack (8 m/s of
        // residual closure stops in ~32 m at the measured idle bleed, inside the 70 m
        // between hold point and envelope).
        var holdDist = Tuning.Refueling.HoldDistance;
        var runway = Math.Max(0.0, dist - holdDist);
        var vTanker = tanker.Airspeed;
        var brakeSpeed = Math.Sqrt(vTanker * vTanker
            + 2.0 * Tuning.Refueling.BrakeDecel * runway);
        var skc = Tuning.Refueling.StationKeepClosure;
        var gateRunway = (2.0 * vTanker * skc + skc * skc)
            / (2.0 * Tuning.Refueling.BrakeDecel);
        var targetSpeed = runway > gateRunway
            ? Math.Min(brakeSpeed, vTanker + Tuning.Refueling.StationKeepSpeed)
            : vTanker + Math.Clamp(runway * Tuning.Refueling.StationKeepGain, -skc, skc);

        // Turn energy: following the tanker's track - its 180° leg-end turn - takes
        // sustained bank, and sustained bank is thrust-limited (nSust). At dash speed
        // the fighter is transonic and wave drag lifts the parasitic drag ~40% above
        // its clean subsonic figure (measured: 17.5 kN at 300 m/s / mach 0.97 / 8 km,
        // vs 11.9 kN clean), so the throttle that speed-matches a clean subsonic
        // airframe (~0.18 -> 9.6 kN) leaves T - D0 <= 0 and the sustained bank floors
        // at 1g - the jet cannot turn with the tanker at all (measured: bank pinned
        // at ~8°, the heading error runs away to ~90°). The floor is therefore
        // *computed*, not guessed: the throttle
        // that sustains the tanker's track turn rate at the current speed
        // (FlightModel.ThrottleForSustainedTurn - the exact inverse of the sustained-
        // load law), weighted in by heading error: aligned, the speed plan rules (the
        // braking curve owns the arrival); misaligned or mid-turn, the floor rules (the
        // curve re-computes from the live range every tick - a temporary hot excursion
        // is cheap, a lost tanker is minutes).
        var turnFloor = FlightModel.ThrottleForSustainedTurn(a, Tuning.Refueling.TrackTurnRate, sim.WeatherAt(a.Pos));
        var errWeight = MathUtil.Clamp((Math.Abs(err) - 2.0 * Math.PI / 180.0) / (6.0 * Math.PI / 180.0), 0.0, 1.0);

        // The 0.18 baseline is the equilibrium throttle for a fighter receiver in the
        // refueling band (thrust = drag at ~236 m/s, 8 km - a fighter's military thrust
        // over its weight), not a combat-power cruise figure: centered here, the P loop
        // settles the jet on the target speed instead of riding ~15 m/s hot (the combat-band
        // baseline's offset - the jet arrived hot and beat against the hold point). Only
        // Fighter-role jets divert (the Refuel state is gated to them), so a fighter-tuned
        // baseline is right for every receiver. When the jet is hot the P term drives the
        // throttle to idle - that is the braking curve's deceleration authority, and the
        // curve is sized so idle is enough.
        var speedThrottle = 0.18 + (targetSpeed - a.Airspeed) * 0.02;
        a.Throttle = MathUtil.Clamp(Math.Max(speedThrottle, errWeight * turnFloor), 0.0, 1.0);
        a.Afterburner = false;
    }

    /// <summary>
    /// The last intercept setpoint the pilot actually chased (pilot smoothing P3): the
    /// low-passed solution, or null before the first computation. Stamped with the battle
    /// tick it was computed on (<see cref="LastInterceptTick"/>) - the twitch meter
    /// samples it to measure what the controller chases, and only on that tick (a stale
    /// sample would measure the pilot's memory, not its chase). Test-only read surface;
    /// no production code reads it.
    /// </summary>
    internal Vec3? LastInterceptPoint { get; private set; }

    /// <summary>The battle tick <see cref="LastInterceptPoint"/> was computed on - see above.</summary>
    internal int LastInterceptTick { get; private set; } = -1;

    /// <summary>
    /// Lead the (estimated) target to an intercept point. Uses only the sensor contact
    /// (estimated position + velocity) - no god view of the target's true state.
    /// <para>P3 (setpoint stabilization): the solution rides a per-pilot first-order
    /// low-pass (the P1 track-filter law, one layer up): the point and the closing speed
    /// each close <c>dt/(τ+dt)</c> of the innovation per tick (<see
    /// cref="Tuning.Pilot.InterceptTau"/>). The track filter cleans the estimate; this
    /// cleans the solution derived from it - the lead arithmetic amplifies the residual
    /// estimate noise at BVR ranges (the meter's lead jitter: 38 km/s RMS after P1+P2).
    /// The target velocity the lead reads has its own first-order low-pass (<see
    /// cref="Tuning.Pilot.InterceptVelocityTau"/>, the wag fix): the track's
    /// fresh-acquisition velocity is noise-dominated, and the lead term multiplies it by
    /// tGo. The first call and every target switch reset both filters to pure pursuit
    /// (zero target velocity, closing from own velocity): a target switch is a decision,
    /// not a twitch (the meter's own rule), and the pilot should not drag across a
    /// geometry change it chose. The closing speed is the geometric range rate -
    /// <c>dot(ownVel - targetVel, lineOfSight)</c>, floored at 100 m/s - so a target on
    /// a collision course produces a setpoint straight down the nose. Internal (not
    /// private) so the law's arithmetic is unit-testable in isolation; the two steering
    /// call sites are the production path.</para>
    /// </summary>
    internal Vec3 InterceptPoint(Contact c, double dt)
    {
        var a = Aircraft;
        var dist = (c.EstimatedPosition - a.Pos).Length;

        // The closing speed comes from the actual geometry: the rate the range
        // shrinks is the own-minus-target velocity projected on the line of sight.
        // The old proxy (own speed + half the target's) was a head-on guess; it put
        // the setpoint off the aircraft's own nose even when the two were exactly on
        // a collision course, so the aim point drifted with the geometry and the
        // pilot chased it. The geometric closing makes the solution self-consistent
        // (a collision-course target yields a setpoint straight down the nose).
        static double Closing(Aircraft a, Vec3 targetPos, Vec3 targetVel)
        {
            var line = targetPos - a.Pos;
            var len = line.Length;
            if (len < 1e-6) return 100.0;
            return Math.Max(100.0, Vec3.Dot(a.Velocity - targetVel, line) / len);
        }

        if (_interceptTargetId != c.TargetId)
        {
            // First call or target switch: start from pure pursuit (zero target
            // velocity) - the track's freshly-acquired velocity is noise-dominated
            // (the innovation over a single 0.1 s fix gap), and seeding the lead with
            // it throws the aim point tens of kilometres off the nose for the filter's
            // whole memory. The low-pass then builds the lead smoothly.
            _interceptTargetVelocity = Vec3.Zero;
            _closingFiltered = Closing(a, c.EstimatedPosition, _interceptTargetVelocity);
            _interceptFiltered = c.EstimatedPosition +
                _interceptTargetVelocity * (dist / _closingFiltered);
            _interceptTargetId = c.TargetId;
        }
        else
        {
            // The lead's velocity input rides its own low-pass (the L3 residual fix):
            // the track filter's velocity estimate still carries ~800 m/s RMS of
            // white-noise jitter at BVR (the 0.1 s measurement error divided by the fix
            // gap), and the lead term multiplies it by tGo. Filtering the velocity
            // before the arithmetic - rather than only the solution after it - cuts
            // the lead's jitter at its source (the solution low-pass below cannot
            // remove a slow drift the velocity noise induces).
            var velAlpha = dt / (Tuning.Pilot.InterceptVelocityTau + dt);
            _interceptTargetVelocity += velAlpha * (c.EstimatedVelocity - _interceptTargetVelocity);
            var closing = Closing(a, c.EstimatedPosition, _interceptTargetVelocity);

            // The first-order law (the P1 precedent): each step closes dt/(τ+dt) of the
            // innovation - the same convergence at any cadence. The closing speed is
            // filtered too (its noise rides tGo: the lead offset is velocity * tGo, and
            // at BVR tGo is tens of seconds, so a closing jitter of tens of m/s whips
            // the point by hundreds of meters); the 100 m/s floor is a hard constraint,
            // re-asserted on the filtered value (a low-pass of values >= 100 stays
            // >= 100 - the floor is belt-and-braces, as the fuel gate's is).
            var alpha = dt / (Tuning.Pilot.InterceptTau + dt);
            _closingFiltered += alpha * (closing - _closingFiltered);
            var tGo = dist / Math.Max(100, _closingFiltered);
            _interceptFiltered += alpha *
                ((c.EstimatedPosition + _interceptTargetVelocity * tGo) - _interceptFiltered);
        }

        LastInterceptPoint = _interceptFiltered;
        LastInterceptTick = _battleTick;
        return _interceptFiltered;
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
