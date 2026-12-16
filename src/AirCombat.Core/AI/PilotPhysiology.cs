using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The pilot's physiological layer (B2: split out of <see cref="Pilot"/>, the
/// <see cref="PilotRadio"/> pattern). The three human-limit models that shape <i>how
/// fast and how reliably</i> the pilot can act: G-LOC (T3.1a - sustained load blacks the
/// pilot out), situational awareness (T3.1b - threat overload degrades the picture), and
/// the reaction gate (T1.4, extended by T3.1b/T3.1c - every discrete, edge-triggered
/// decision is held for the pilot's reaction time before it applies).
///
/// <para>The pilot owns one of these. It reads the pilot's live <see cref="Pilot.Aircraft"/>,
/// <see cref="Pilot.State"/>, and <see cref="Pilot.ReactionTime"/>, and owns the
/// physiological state: the G-LOC clocks, the SA level, the gate countdown and the pending
/// decision it is holding. The <i>tactics</i> stay in the pilot - on the gate's expiry the
/// pending decision is re-validated and applied there (<see cref="Pilot.Revalidate"/> /
/// <see cref="Pilot.Apply"/>); this layer only decides <i>when</i> the pilot is allowed to
/// act, never <i>what</i> it does. The whole layer is a pure function of the load/workload
/// history, dt, and the battle RNG (the reaction-variance draw, T3.1c - one draw per armed
/// decision, in arm order), so the battle stays deterministic.</para>
/// </summary>
internal sealed class PilotPhysiology
{
    private readonly Pilot _pilot;

    public PilotPhysiology(Pilot pilot) => _pilot = pilot;

    // G-LOC (T3.1a): the pilot's physiological g-limit. _gloc is true while the pilot is
    // unconscious (blacked out under sustained high g); _gExposure accumulates the seconds
    // the load has been above the pilot's (skill-scaled) G-LOC threshold; _glocRecovery
    // accumulates the seconds of comfortable (low) load while unconscious. All pure
    // functions of the load history and dt - no RNG, so the battle stays deterministic.
    private bool _gloc;
    private double _gExposure;
    private double _glocRecovery;
    // G-aware flight (pilot smoothing P6): the behavior state that uses the clocks above.
    // _gCautious counts down the post-blackout cautious window (no instant re-entry into
    // the commit that caused the blackout); _gRecovering is the deliberate-recovery flag
    // (exposure elevated + the threat picture allowing -> the tolerance floors and the
    // exposure decays, instead of riding the turn to blackout). Both are pure functions of
    // the load/workload/threat history and dt - no RNG.
    private double _gCautious;
    private bool _gRecovering;
    // SA (T3.1b): the pilot's situational awareness (0..1, 1 = full picture). Under high
    // workload - an inbound missile (the pilot is evading) - it decays; when the threat is
    // gone it recovers. A degraded SA slows the pilot's reactions (the reaction gate,
    // T1.4, applies a per-kind workload factor). The sustained-G cost of hard turns is the
    // G-LOC model's (T3.1a); SA is the cognitive cost of threat overload. A pure function
    // of the workload history and dt - no RNG, so the battle stays deterministic.
    private double _sa = 1.0;
    // The reaction gate (see <see cref="Pilot.ReactionTime"/>): a countdown (seconds) plus
    // the discrete decision it is holding. While armed (> 0) the pilot keeps flying its
    // current plan and applies no new discrete decision; on expiry the pending decision is
    // re-validated and applied only if still warranted. No RNG, so it never shifts the
    // sim's RNG sequence (the battle dynamics stay deterministic).
    private double _reactionGate;
    private PendingDecision? _pending;

    // Reaction variance (T3.1c): a poor pilot is not only slow but inconsistent - their
    // reaction time varies from decision to decision. The max spread at skill 0; the
    // spread shrinks linearly to zero at skill 1 (a top-skill pilot is exactly on time).
    // Trained reflexes vary half as much as deliberate decisions.
    private const double ReactionVarianceDeliberate = 0.30;
    private const double ReactionVarianceReflex = 0.15;
    // G-LOC (T3.1a): sustained load above the pilot's threshold for this long (s) blacks
    // the pilot out. A trained pilot can ride out a single hard maneuver (a 3 s break is
    // ~3 s of over-threshold load) without blacking out; this is the exposure that finally
    // takes them - a sustained 8 s scissors, or a few hard turns in a row with little
    // recovery between. (Real G-LOC at 9 g takes ~5-10 s for an untrained pilot.)
    private const double GLocBlackoutTime = 5.0;
    // The load (g) below which an unconscious pilot recovers consciousness. Comfortable
    // flight - while the load is above this the pilot is still pulling and stays out.
    private const double GLocRecoveryG = 4.0;
    // The time constant (s) of the exposure decay when the load is below the threshold:
    // a pilot who stops pulling regains their tolerance over a couple of seconds (the
    // exposure decays rather than resetting, so a pilot who has been pulling hard is
    // closer to the edge when the next turn comes).
    private const double GLocExposureDecayTau = 2.0;
    // SA (T3.1b): the time (s) for situational awareness to fully degrade under continuous
    // high workload (an inbound missile being evaded), and to fully recover once the threat
    // is gone. Recovery is faster than decay: a pilot whose missile dies re-looks around
    // and regains the picture quicker than it took to lose it - a 45 s evade degrades SA
    // fully, and a 15 s lull restores it. (Tuned so a fatigued pilot is noticeably slower
    // at tactics without stalling the battle: the gate re-validates pending decisions on
    // expiry, so an over-strong factor makes every attack entry expire stale and kills
    // lethality.)
    private const double SaDecayTime = 45.0;
    private const double SaRecoveryTime = 15.0;

    // --- the pilot's read-through surface (the public properties delegate here) ---------

    /// <summary>Whether the pilot is unconscious (G-LOC, T3.1a).</summary>
    internal bool IsUnconscious => _gloc;

    /// <summary>The situational-awareness level (0..1, T3.1b); the pilot's property clamps.</summary>
    internal double Sa
    {
        get => _sa;
        set => _sa = value;
    }

    /// <summary>
    /// The sustained load factor (g) above which this pilot's G-LOC exposure accumulates:
    /// 9 g for a top-skill pilot down to 7 g for a poor one (the untrained G-LOC range),
    /// further scaled down by a wounded pilot subsystem (I1): an injured pilot's G
    /// tolerance degrades on the <c>0.7 + 0.3 x health</c> ramp - a 50%-injured top-skill
    /// pilot blacks out at 7.65 g instead of 9 g (the injury penalty the spec names: G and
    /// SA). At full health the factor is 1.0 - the T3.1a behaviour, unchanged. A pure
    /// function of skill and the subsystem's health, no RNG.
    /// </summary>
    internal double GLocThreshold =>
        (9.0 - 2.0 * (1.0 - _pilot.Aircraft.Skill)) * (0.7 + 0.3 * _pilot.Aircraft.Subsystems.Pilot);

    /// <summary>
    /// How long (s) an unconscious pilot stays out of control once the load drops to a
    /// comfortable level: 4 s for a poor pilot, 2 s for a top-skill one ("a few seconds").
    /// A pure function of skill, no RNG.
    /// </summary>
    internal double GLocRecoveryTime => 4.0 - 2.0 * _pilot.Aircraft.Skill;

    // --- G-LOC (T3.1a): the pilot's physiological g-limit ----------------------------
    //
    // Sustained high load blacks the pilot out. Above the pilot's (skill-scaled) G-LOC
    // threshold an exposure clock accumulates; after GLocBlackoutTime of sustained
    // over-threshold load the pilot loses consciousness and is out of control (level
    // flight only) until the load has been comfortably low for the recovery time. The
    // whole model is a pure function of the load history and dt (no RNG), so the battle
    // stays deterministic. The threshold spans the untrained-pilot G-LOC range: 9 g for a
    // top-skill pilot, 7 g for a poor one.

    /// <summary>
    /// Advance the G-LOC state by one tick: accumulate exposure while the load is above
    /// the threshold (blackout after <see cref="GLocBlackoutTime"/> of sustained load),
    /// or accumulate recovery while unconscious under a comfortable load (wake up after
    /// <see cref="GLocRecoveryTime"/>). Called at the top of the pilot's state body; the
    /// caller issues level flight while <see cref="IsUnconscious"/>.
    /// </summary>
    internal void UpdateGLoc(BattleSimulation sim, double dt)
    {
        var a = _pilot.Aircraft;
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
                    // G-aware flight (P6): the post-blackout cautious window starts - a
                    // brief reduced tolerance and no sustained-G commits, so the pilot does
                    // not instantly re-enter the commit that caused the blackout (the
                    // probe's loop: blackout, level flight, recovery, the same saturation,
                    // blackout again).
                    _gCautious = Tuning.Pilot.GlocCautiousWindow;
                    sim.RaiseEvent(SimEventType.Info, $"{a.Callsign} regains consciousness");
                }
            }
            else
            {
                _glocRecovery = 0;
            }
            return;
        }
        // G-aware flight (P6): the cautious window counts down while the pilot is
        // conscious (it is stamped at the wake-up above).
        if (_gCautious > 0) _gCautious = Math.Max(0.0, _gCautious - dt);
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

    // --- G-aware flight (pilot smoothing P6): the behavior that uses the clocks ---------
    //
    // The models above tally the exposure; these are the behaviors that act on it - the
    // plan's "the pilot manages G the way a real pilot does". The tolerance law (what the
    // pilot lets itself pull), the activation gate (when the law binds the command), the
    // sustained-commit gate (which maneuver starts the exposure refuses), the deliberate
    // recovery (the ease-off when the threat picture allows), and the post-blackout
    // cautious window. All pure functions of the load/threat history and dt - no RNG, so
    // the battle stays deterministic.

    /// <summary>
    /// The exposure clock as a fraction of the blackout time (0..1; 1 = the pilot blacks
    /// out): the plan's "exposure clock crosses a fraction of the blackout time" is this
    /// fraction against the constants below.
    /// </summary>
    internal double GLocExposureFraction => Math.Min(1.0, _gExposure / GLocBlackoutTime);

    /// <summary>
    /// The moderation onset for a pilot of the given skill: the plan's anticipation,
    /// skill-scaled - the threshold is already skill-scaled (9 g top, 7 g poor), and the
    /// behavior scales the same way: <c>onset - shift x skill</c>, so a top-skill pilot
    /// starts moderating at 0.40 of the exposure clock and a poor one at 0.70. A pure
    /// function of skill, no RNG.
    /// </summary>
    private double ModerationOnset(double skill) =>
        Tuning.Pilot.GlocModerateOnset - Tuning.Pilot.GlocModerateOnsetShift * skill;

    /// <summary>
    /// Whether the G cap binds the commanded turn this tick: the exposure clock is at or
    /// past the pilot's (skill-scaled) moderation onset, or the live load is within the
    /// headroom margin of the threshold (the jet already riding near its limit), or the
    /// deliberate recovery / the cautious window runs (both imply elevated exposure by
    /// construction). Below the line the pilot pulls as it pleases - the T3.1a model's
    /// "a trained pilot can ride out a single hard maneuver" stays intact, and the rails
    /// (not the cap) bind.
    /// </summary>
    internal bool GLocModerationActive =>
        _gCautious > 0 || _gRecovering
        || GLocExposureFraction >= ModerationOnset(_pilot.Aircraft.Skill)
        || _pilot.Aircraft.LoadFactor
            > GLocThreshold - Tuning.Pilot.GlocHeadroomMarginG;

    /// <summary>
    /// The pilot's current G tolerance (g) - the load factor its commanded turn may resolve
    /// to while the cap binds. The law, in order: the cautious window holds threshold minus
    /// its margin; otherwise the moderation ramp runs linearly from the (skill-scaled)
    /// onset (threshold) to full exposure (the floor); the deliberate recovery floors it;
    /// and the headroom hold caps it at the load already being carried (the command cannot
    /// deepen a pull that is already within the margin of the threshold). Floored at 1.01 g
    /// so the bank resolution (acos(1/tolerance)) stays defined - every branch above is
    /// >= 3.5 g by construction, so the floor is belt-and-braces.
    /// </summary>
    internal double GLocTolerance
    {
        get
        {
            var a = _pilot.Aircraft;
            var threshold = GLocThreshold;
            double g;
            if (_gCautious > 0)
                g = threshold - Tuning.Pilot.GlocCautiousMarginG;
            else
            {
                var onset = ModerationOnset(a.Skill);
                var mod = MathUtil.Clamp((GLocExposureFraction - onset) / (1.0 - onset),
                    0.0, 1.0);
                g = threshold - (threshold - Tuning.Pilot.GlocToleranceFloorG) * mod;
            }
            if (_gRecovering)
                g = Math.Min(g, Tuning.Pilot.GlocToleranceFloorG);
            if (a.LoadFactor > threshold - Tuning.Pilot.GlocHeadroomMarginG)
                g = Math.Min(g, a.LoadFactor);
            return Math.Max(1.01, g);
        }
    }

    /// <summary>
    /// Whether the sustained-G turn commits are gated this tick: the post-blackout
    /// cautious window runs, or the exposure clock is at or past the maneuver gate. The
    /// caller (the pilot's <c>BeginManeuver</c>) pairs it with <see
    /// cref="Maneuvers.SustainedTurn"/> - the gate is on the start decision only; the BFM
    /// layer's minimums and exit rules are untouched (principle 4), and a maneuver already
    /// running finishes its committed window.
    /// </summary>
    internal bool GlocBlocksSustainedCommit =>
        _gCautious > 0 || GLocExposureFraction >= Tuning.Pilot.GlocManeuverGate;

    /// <summary>
    /// Advance the deliberate-recovery flag (pilot smoothing P6): the recovery engages when
    /// the exposure is at or past its onset and the threat picture allows (no inbound
    /// missile) - the tolerance floors and the exposure decays (the tau = 2 s law) instead
    /// of the pilot riding the turn to blackout. It holds until the exposure decays to the
    /// resume fraction (hysteresis - the trigger and the resume bound a band, so the pilot
    /// does not chatter at the edge) or a threat appears (a pilot with a missile inbound
    /// keeps pulling what it must - the ramp and the cap still moderate). Called once per
    /// conscious tick with the pilot's own threat read (the same honest EW picture the
    /// evasion branch uses); no RNG.
    /// </summary>
    internal void UpdateGRecovering(bool threatened)
    {
        if (_gloc) return; // unconscious: the commands are level flight; the flag is moot
        var f = GLocExposureFraction;
        if (!_gRecovering)
        {
            if (!threatened && f >= Tuning.Pilot.GlocRecoveryOnset)
                _gRecovering = true;
        }
        else if (threatened || f <= Tuning.Pilot.GlocRecoveryResume)
        {
            _gRecovering = false;
        }
    }

    // --- SA (T3.1b): situational awareness under workload -----------------------------
    //
    // A pilot who has been evading inbound missiles for a while loses the picture: their
    // situational awareness degrades, and they react more slowly. High workload - an
    // inbound missile being evaded - decays SA; when the threat is gone (inbound, reform,
    // loiter, escort) it recovers. The sustained-G cost of hard turns is the G-LOC model's
    // (T3.1a); SA is the cognitive cost of threat overload. An unconscious (G-LOC) pilot
    // is out of control and not working, so their SA recovers while they are out. The
    // effect on the reaction gate is per-kind (T1.4's model, extended): trained reflexes
    // degrade only mildly (x1.5 at zero SA), deliberate tactical decisions more (x2). The
    // whole model is a pure function of the workload history and dt (no RNG), so the
    // battle stays deterministic.

    /// <summary>
    /// Advance the situational-awareness state by one tick: decay while an inbound missile
    /// is being evaded (high workload) or recover when the threat is gone. Called at the
    /// top of the pilot's state body (after <see cref="UpdateGLoc"/>, so an unconscious
    /// pilot counts as not working); the reaction gate reads the result when it arms a
    /// decision. I1: a wounded pilot subsystem stretches the timescales - the injury
    /// penalty's SA half: an injured pilot loses the picture faster (the decay time scales
    /// by <c>0.5 + 0.5 x health</c>) and regains it slower (the recovery time by
    /// <c>1.5 - 0.5 x health</c>); at full health both are x1.0 - the T3.1b behaviour,
    /// unchanged. A pure function of the workload history, dt, and the subsystem's health
    /// (no RNG), so the battle stays deterministic.
    /// </summary>
    internal void UpdateSa(BattleSimulation sim, double dt)
    {
        var health = _pilot.Aircraft.Subsystems.Pilot;
        var working = !_gloc && _pilot.State == PilotState.Evade;
        _sa = working
            ? Math.Max(0.0, _sa - dt / (SaDecayTime * (0.5 + 0.5 * health)))
            : Math.Min(1.0, _sa + dt / (SaRecoveryTime * (1.5 - 0.5 * health)));
    }

    // --- Reaction gate (see <see cref="Pilot.ReactionTime"/>) ---------------------------------
    // Discrete, edge-triggered decisions are held here for the pilot's reaction time before
    // they apply; on expiry they are re-validated and applied only if still warranted.
    // Continuous safety (terrain/stall/altitude) and navigation are never gated.

    /// <summary>Whether the reaction gate is free (no pending decision being held).</summary>
    internal bool GateFree => _reactionGate <= 0;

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
        // K1: the tanker diversion sits with the deliberate tactical decisions - a
        // damage RTB (2) preempts it (a wounded jet goes home, not to a tanker), and
        // it preempts a pending state change (4), but a pending attack (3) does not
        // (a jet committed to the tanker is not distracted by a target).
        PendingKind.Refuel => 3,
        PendingKind.EnterAttack => 3,
        PendingKind.Disengage => 3,
        PendingKind.StateChange => 4,
        _ => 5, // Maneuver
    };

    /// <summary>
    /// The delay the reaction gate applies to <paramref name="kind"/>: the per-kind reflex
    /// fraction (see <see cref="KindFraction"/>) times the pilot's workload factor (see
    /// <see cref="SaFactor"/>). A missile-approach warning to break (25%) and a SAM
    /// break-away (35%) are trained reflexes - a pilot who took 1-3 s to react to an inbound
    /// missile would fly into it; attack entry/disengage, RTB, and maneuver starts are
    /// deliberate decisions and use the full value. A degraded SA (T3.1b) stretches the
    /// delay - reflexes only mildly, deliberate decisions more. A pure function of the
    /// pilot's <see cref="Pilot.ReactionTime"/>, the decision kind, and the current SA (no
    /// RNG), so the battle stays deterministic. <see cref="ArmGate"/> then stretches the
    /// delay by the pilot's reaction-time variance (T3.1c, <see cref="ReactionVariance"/>)
    /// at arm time. Internal for tests.
    /// </summary>
    internal double ReactionDelay(PendingKind kind) =>
        _pilot.ReactionTime * KindFraction(kind) * SaFactor(kind);

    /// <summary>
    /// The per-kind reflex fraction of <see cref="Pilot.ReactionTime"/> (T1.4): a
    /// missile-approach warning to break is a trained reflex (25%) and a SAM break-away is
    /// 35%; deliberate tactical decisions (attack entry, disengage, RTB, a state change, a
    /// new maneuver) use the full value.
    /// </summary>
    private static double KindFraction(PendingKind kind) => kind switch
    {
        PendingKind.Evade => 0.25,
        PendingKind.SamBreak => 0.35,
        _ => 1.0,
    };

    /// <summary>
    /// The workload factor (T3.1b): how much the pilot's degraded situational awareness
    /// slows this kind of decision. Trained reflexes (evade, SAM break) degrade only
    /// mildly - x1.5 at fully degraded SA; deliberate decisions degrade more strongly - x2.
    /// A fatigued pilot who has been evading inbound missiles for a minute or so thinks
    /// slowly about tactics, but the trained missile-break reflex stays mostly sharp. At
    /// full SA the factor is 1 for every kind (the T1.4 behaviour, unchanged). A pure
    /// function of the SA and the decision kind (no RNG).
    /// </summary>
    private double SaFactor(PendingKind kind)
    {
        var saLoss = 1.0 - _sa;
        return 1.0 + saLoss * (kind is PendingKind.Evade or PendingKind.SamBreak ? 0.5 : 1.0);
    }

    /// <summary>
    /// The reaction-time variance factor (T3.1c): a uniform draw from the battle RNG
    /// (<see cref="BattleSimulation.Rng"/>) in [1 - spread, 1 + spread], where the spread
    /// is (1 - skill) times the kind's max variance - a skill-0 pilot varies by up to
    /// +/-30% on a deliberate decision (+/-15% on a trained reflex); a top-skill pilot is
    /// exactly on time (no variance, and no RNG draw). <see cref="ArmGate"/> multiplies
    /// the delay by this once per armed decision, so the battle stays deterministic
    /// (same seed => same draws => same battle). Internal for tests.
    /// </summary>
    internal double ReactionVariance(BattleSimulation sim, PendingKind kind)
    {
        var spread = (1.0 - _pilot.Aircraft.Skill) * (kind is PendingKind.Evade or PendingKind.SamBreak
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
    /// something at least as important) - the check runs before the variance draw, so a
    /// re-trigger of what is already pending consumes no RNG. Re-triggering the same
    /// decision does not reset its timer.
    /// </summary>
    internal void ArmGate(BattleSimulation sim, PendingDecision d)
    {
        if (_pending is { } p && Priority(d.Kind) >= Priority(p.Kind))
            return; // already holding something at least as urgent - no new decision, no draw
        var delay = ReactionDelay(d.Kind);
        if (delay <= 0)
        {
            _pilot.Apply(sim, d);
            return;
        }
        _pending = d;
        _reactionGate = delay * ReactionVariance(sim, d.Kind);
    }

    /// <summary>
    /// Tick the reaction gate down; on expiry re-validate the pending decision and apply
    /// it only if it is still warranted. Called at the start of the pilot's state body so
    /// an expired decision applies before the branches / state machine run.
    /// </summary>
    internal void TickGate(BattleSimulation sim, double dt)
    {
        if (_reactionGate <= 0) return;
        _reactionGate -= dt;
        if (_reactionGate > 0) return;
        var d = _pending;
        _pending = null;
        _reactionGate = 0;
        if (d is { } decision && _pilot.Revalidate(sim, decision))
            _pilot.Apply(sim, decision);
    }

    /// <summary>
    /// Free the gate and drop any pending decision (a new order supersedes it: the pilot
    /// complies immediately and a stale decision must not re-apply on expiry).
    /// </summary>
    internal void ClearGate()
    {
        _reactionGate = 0;
        _pending = null;
    }

    /// <summary>
    /// Hold a new-maneuver decision (the <see cref="PendingKind.Maneuver"/> kind) for the
    /// reaction time instead of starting it: the pilot keeps its current plan meanwhile.
    /// A pending decision is replaced only by a strictly more urgent one (see
    /// <see cref="Priority"/>) - a same-priority pending maneuver is deliberately kept:
    /// the pilot does not re-think a maneuver it is already committed to; the pending one
    /// starts on expiry if still valid. The caller (StartManeuver) then skips the
    /// immediate start - both the "held" and the "already holding" paths return.
    /// </summary>
    internal void HoldManeuverDecision(ManeuverKind kind, Vec3? reference, int side,
        Vec3? refVel, bool defense)
    {
        if (_pending is { } p && Priority(PendingKind.Maneuver) >= Priority(p.Kind))
            return; // already holding something at least as urgent
        var state = _pilot.State;
        _pending = new PendingDecision(PendingKind.Maneuver, state, state, kind, reference, side,
            maneuverRefVel: refVel, maneuverIsDefense: defense);
        _reactionGate = ReactionDelay(PendingKind.Maneuver);
    }
}