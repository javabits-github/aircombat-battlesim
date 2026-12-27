namespace AirCombat.Core;

/// <summary>
/// The central tuning registry (B3): the simulation's scattered magic constants, moved
/// here <i>same-valued</i> - every value is byte-identical to its pre-B3 home, the golden
/// is untouched - and documented in one place instead of prose scattered across the code
/// (the 2026-12-09 review's finding: "magic constants ... documented in prose but
/// scattered"). The rule for this registry: a <i>move</i>, never a <i>change</i> - editing
/// a value here is a deliberate model change (re-run the validation matrix, re-pin the
/// golden if the behavior moves), which is exactly what <c>TuningRegistryTests</c> pins.
///
/// <para><b>What is not here.</b> The defender-evasion <i>policy</i> constants are not
/// scattered tuning knobs but a shared card consumed by both the live BFM and the gate's
/// two-body defender model - they live in <see cref="AI.DefenderProfile"/> (B1), and the
/// gate's notch/break phase caps (<c>reactionTime + NotchDuration/BreakDuration</c>) are
/// the card's, not duplicated here. Constants that live with one mechanism and are
/// documented in place (the flight model's, the B2-era pilot collaborators') stay there;
/// this registry holds the review-named set the prose pointed at but no single file owned:
/// the MAW detection band (TODO N4), the no-escape gate's approximation constants, and
/// the post-launch crank window.</para>
/// </summary>
public static class Tuning
{
    /// <summary>The EW / sensor-model constants.</summary>
    public static class Ew
    {
        /// <summary>
        /// The missile-approach-warning (MAW) detection band (m): the true-range gate
        /// <see cref="BattleSimulation.IncomingMissileOn"/> uses to decide whether an
        /// inbound missile is "on" an aircraft. A deliberate sensor model (a real MAW has
        /// a detection range) and not a god-view leak - X10 made the missile's <i>position</i>
        /// honest; this band is only the detection threshold. N4's emission half is now
        /// implemented (N5): the gate also requires the missile's seeker to be active
        /// (<see cref="Weapons.MissileState.Seek"/> - a coasting missile emits nothing), so
        /// the cue is late by the seeker's activation, not instant at launch. TODO N4 still
        /// defers the band varying by missile type, weather, or the airframe's own sensors -
        /// that realism upgrade is a model change (Track-C territory), explicitly deferred;
        /// this registry resolves N4's "magic constant" half (documented, central, tunable).
        /// </summary>
        public const double MawDetectionRange = 7_000.0;
    }

    /// <summary>
    /// The air-track filter constants (pilot smoothing P1): the <see cref="Sensors.Track"/>
    /// filter's two time constants. They are <i>new</i> model values (a deliberate P1 model
    /// change, not a B3 same-valued move): the pre-P1 filter was a fixed per-update gain
    /// (position α = 0.5, velocity β = 0.2) tuned for no particular fix cadence - at the
    /// sim's 0.1 s tick it passed half of each fix's sensor noise straight into the
    /// position estimate and chased the innovation-derived velocity at an effective ~0.4 s
    /// loop, so at combat ranges the reported velocity estimate swung at the scale of
    /// hundreds of m/s per tick and the pilot steered on a jumping setpoint (measured: the
    /// twitch meter's lead jitter, 90 km/s RMS). The retune makes the filter <b>dt-aware</b>
    /// - the time constants, not per-update gains, are the model, so the same filter
    /// behaves the same at any fix cadence - and slows both loops so the estimate is
    /// motion-dominated instead of noise-dominated. Editing a value re-runs the validation
    /// matrix and re-pins the golden.
    /// </summary>
    public static class Tracking
    {
        /// <summary>
        /// The position time constant (s): <b>0.4</b>. Per fix, the position closes
        /// <c>gap/(PositionTau + gap)</c> of the innovation - at the 0.1 s tick that is
        /// α ≈ 0.2, down from the fixed 0.5. A first-order lag's τ is the honest knob: a
        /// 0.4 s position loop averages ~10 independent fixes (the sensor's per-tick error
        /// draws), cutting the position-estimate noise to ~1/3 of the old filter's while
        /// staying fast enough that a crossing target's track does not visibly lag.
        /// </summary>
        public const double PositionTau = 0.4;

        /// <summary>
        /// The velocity time constant (s): <b>1.5</b>. The innovation-derived velocity
        /// (<c>innovation/gap</c>) is chased at <c>gap/(VelocityTau + gap)</c> per fix -
        /// at the 0.1 s tick a ~3.2x softer gain than the old fixed 0.2, which was an
        /// effective ~0.4 s loop (noise-dominated: successive fixes are independent draws,
        /// so a fast velocity loop reports the noise differences as target motion). 1.5 s
        /// is mid-band of the P1 plan's 1-2 s candidate range: slow enough that the
        /// velocity estimate is motion-dominated at radar ranges, fast enough that a
        /// maneuvering target's lead converges within the engagement geometry's patience
        /// (the twitch meter's lead jitter + CRR are the tuning authority; the P5 matrix
        /// the responsiveness check).
        /// </summary>
        public const double VelocityTau = 1.5;
    }

    /// <summary>
    /// The no-escape gate's approximation constants (<see cref="Weapons.MissileKinematics"/>):
    /// the geometry-class quantization bands (the memo key and the canonical inputs share
    /// them - the single source of truth for both), the two-body integration steps, and the
    /// boundary search's resolution. They shape the launch filter's <i>fidelity</i> (how
    /// coarsely it approximates the live two-body problem), not its policy - the defender's
    /// evasion policy is <see cref="AI.DefenderProfile"/>'s.
    /// </summary>
    public static class Gate
    {
        // --- Geometry-class quantization bands --------------------------------------------
        // The memo's key quantizes the gate's inputs into geometry classes, and the
        // integration runs on the canonical representative of each class, so the cached
        // value is a pure function of the key. The bands below are the single source of
        // truth for both the key and the canonical inputs.

        /// <summary>The launch-altitude band (m): 1 km.</summary>
        public const double AltBand = 1_000.0;

        /// <summary>The target-aspect band (rad): ~11°.</summary>
        public const double AspectBand = 0.2;

        /// <summary>The launch-aspect band (rad): ~17°.</summary>
        public const double LaunchAspectBand = 0.3;

        /// <summary>The speed band (m/s): 100 m/s.</summary>
        public const double SpeedBand = 100.0;

        /// <summary>The air-density band (kg/m^3): 1 g/m^3.</summary>
        public const double DensityBand = 0.001;

        /// <summary>The reflex-length band (s): 0.25 s.</summary>
        public const double ReactionBand = 0.25;

        /// <summary>
        /// The reference range (m) of the canonical target: the search re-places the target
        /// along the line of sight, so any value works - it only fixes the class's frame.
        /// </summary>
        public const double CanonicalRange = 1_000.0;

        // --- Integration steps + search resolution ------------------------------------------

        /// <summary>
        /// The integration step (s) for the two-body intercept check: finer than the
        /// straight-line range estimate's step (the turn dynamics need it) but still coarser
        /// than the sim's 0.1 s tick - the estimate is a coarse launch gate, and the result
        /// is memoized per geometry class, so the cost is bounded.
        /// </summary>
        public const double InterceptDt = 0.25;

        /// <summary>
        /// The coarser step (s) the intercept check uses in the coast phase (after burnout)
        /// once the missile is far from the target. The swept proximity fuze needs the live
        /// step while the missile is fast or close (a coarse step could tunnel past the fuse
        /// boundary), but a coasting missile more than the gate's coast-accuracy range away
        /// cannot reach the fuse in one step (at most <c>v*dt</c> + the target's own motion,
        /// well under the range), so the wider step only coarsens a phase where the fuze
        /// cannot fire. The 4-point fuze test is conservative (it can miss a kill, never
        /// claim one), so the coarser step keeps the gate sound: it can only shrink the
        /// no-escape range, never grow it.
        /// </summary>
        public const double CoastDt = 0.5;

        /// <summary>
        /// The number of scan intervals (n) the no-escape boundary search divides the
        /// (capped) max range into - 8 intervals, 9 sample points. The scan includes
        /// r = 0 (a degenerate intercept: the target is on our head) so the search always
        /// has a lower bound; that matters for a target that can out-turn the missile (the
        /// F-pole "break is effective" case): the intercept only succeeds at close range,
        /// and the no-escape range is that close-range boundary. A few bisection steps
        /// between the last hit and the first miss refine the found boundary.
        /// </summary>
        public const int ScanPoints = 8;
    }

    /// <summary>
    /// The pilot's control constants: the weapon-employment window (T2.1c), the
    /// control-shaping laws (pilot smoothing P2), and the intercept-solution low-pass
    /// (pilot smoothing P3).
    /// </summary>
    public static class Pilot
    {
        /// <summary>
        /// How long (s) the post-launch afterburner runs (T2.1c). A fighter cranks for a
        /// few seconds after a launch to build the energy to escape a counter-attack; 15 s
        /// is a generous window that covers the post-launch spread + the first
        /// counter-attack. Held by <c>PilotWeaponEmployment</c> (set on a successful
        /// launch, decremented each tick so it expires regardless of state); the pilot's
        /// DoAttack reads it (with its own fuel-reserve gate) to keep the afterburner on.
        /// </summary>
        public const double PostLaunchCrankDuration = 15.0;

        /// <summary>
        /// The climb-authority floor (F3, the high-yoyo realism fix): the minimum
        /// (T - D)/(m*g) at wings-level, <b>at the climb the maneuver actually flies at</b>
        /// (0.5 military throttle, no AB - the yo-yo family's up-leg), for the pilot to
        /// select an energy-climb maneuver (HighYoYo / HighYoYoDefense / Pitchback). Below
        /// the floor the jet is climbing at less than the floor's sustained climb angle
        /// (0.10 ≈ 6°) - it would fly a flat glide and bleed the speed the
        /// maneuver exists to manage - so the selection falls through instead. Measured
        /// over the whole 36-airframe catalog: the floor is never reached below the
        /// merge-speed band at up-leg power, so the gate binds exactly where the stub
        /// pathology lives (no airframe can hold a meaningful climb at 0.8+ MaxSpeed on
        /// half throttle - the measured 2026-12-15 floor is ~-0.1..-4 for every jet);
        /// the value is a documented boundary, not a tuned fit.
        /// </summary>
        public const double YoYoClimbAuthorityFloor = 0.10;

        /// <summary>
        /// The defensive-flap cooldown (F2): after a defensive maneuver ends having been
        /// flown for less than 1.5× its minimum hold (1.5 s — it never got past
        /// the stub phase), the same kind is refused for this long. The 1.1-second flap
        /// cycle (a stub start, a tick of hard-break fallback, a re-start) is the
        /// limit-cycle symptom; the guard breaks it while the evasion's hard-break
        /// fallback (which is not a maneuver and is never gated) keeps the defense alive
        /// throughout.
        /// </summary>
        public const double FlapCooldownSeconds = 3.0;

        // --- Pilot smoothing P2: the control-shaping laws -------------------------------
        // The shaping constants (the PilotControlShaper collaborator): the steering laws
        // that ride the navigation and evasion paths - a deadband, a retuned proportional
        // gain with derivative damping, a command slew cap - and the throttle/afterburner
        // latch bands that replace the per-tick range comparisons. They are *new* model
        // values (a deliberate P2 model change, not a B3 same-valued move): the pre-P2
        // laws were a bare P loop at gain 1.6 (navigation) / 3.0 (the hard break) with
        // no deadband, no damping, and no cap - the saturated, twitchy command channel
        // the twitch meter measures. Editing a value re-runs the validation matrix and
        // re-pins the golden.

        /// <summary>
        /// The navigation path's proportional steering gain (1/s): <b>1.2</b>, down from
        /// the inline 1.6. The command is <c>gain * heading error</c> (clamped to the
        /// airframe's turn authority); the lower gain trades a little convergence speed
        /// for a command that sits further from the rails on the same error - the
        /// saturation the meter measures.
        /// </summary>
        public const double NavTurnGain = 1.2;

        /// <summary>
        /// The evasion path's proportional steering gain (1/s): <b>2.0</b>, down from the
        /// inline 3.0 (the hard-break fallback). The break stays the harder of the two -
        /// it is the emergency channel - but it keeps the same laws (deadband, damping,
        /// slew), so the last-degree chatter goes too.
        /// </summary>
        public const double EvadeTurnGain = 2.0;

        /// <summary>
        /// The heading-error deadband (rad): <b>2°</b>. Below it the pilot holds heading
        /// (no command) - the last degree of error is sensor/track residual, not a real
        /// bearing to correct, and chasing it is exactly the sub-degree chatter the
        /// meter's reversal count measures. The law is continuous at the band's edge
        /// (the wag fix, 2026-12-17): the P and D terms act on the error <i>beyond</i>
        /// the edge (<c>sign(err) * max(0, |err| - TurnDeadband)</c>), so crossing the
        /// edge no longer jumps the command from zero to <c>gain * deadband</c>.
        /// </summary>
        public const double TurnDeadband = 2.0 * Math.PI / 180.0;

        /// <summary>
        /// The derivative gain (s): <b>0.25</b>. The command also carries
        /// <c>gain * d(error)/dt</c> - damping on the error rate. Damping is what kills
        /// the limit cycle: a command that anticipates the error closing toward zero
        /// stops overshooting it. The first call has no previous error and runs pure P
        /// (no spurious kick).
        /// </summary>
        public const double TurnDerivative = 0.25;

        /// <summary>
        /// The command slew cap (rad/s²): <b>6</b>. Each tick, the shaped command moves
        /// at most <c>slew * dt</c> from the previous command (0.6 rad/s per tick at the
        /// 0.1 s cadence) - even a bad setpoint cannot whip the command between the
        /// rails in one tick. The cap rides every shaped output, the deadband's zero
        /// included, so the whole channel is one invariant.
        /// </summary>
        public const double TurnSlewRate = 6.0;

        /// <summary>
        /// The full-power latch band (m): full throttle above <b>2 400</b>, 0.6 below
        /// <b>1 600</b>, hold the previous state inside the band. The pre-P2 law was a
        /// bare <c>dist &gt; 2 000</c> comparison - a jittery range popped the throttle
        /// every tick across the boundary (the meter's toggle count).
        /// </summary>
        public const double FullPowerAbove = 2_400.0;

        /// <summary>The band's lower edge (m) - see above.</summary>
        public const double FullPowerBelow = 1_600.0;

        /// <summary>
        /// The pre-P2 full-power boundary (m): <b>2 000</b>. Kept only to seed the latch
        /// on its first call (the same first-fix precedent as the track filter), so the
        /// battle's first tick sees the pre-P2 power state.
        /// </summary>
        public const double FullPowerRange = 2_000.0;

        /// <summary>
        /// The afterburner latch band (m): a ±500 m latch around the 10 km crank boundary
        /// - on above <b>10 500</b>, off below <b>9 500</b>, hold inside. The fuel-reserve
        /// gate is not latched: a jet under reserve never cranks, whatever the latch
        /// holds.
        /// </summary>
        public const double AbAfterburnerAbove = 10_500.0;

        /// <summary>The band's lower edge (m) - see above.</summary>
        public const double AbAfterburnerBelow = 9_500.0;

        /// <summary>
        /// The pre-P2 afterburner boundary (m): <b>10 000</b> - the first-call seed, as
        /// above.
        /// </summary>
        public const double AbAfterburnerRange = 10_000.0;

        // --- Pilot smoothing P3: the setpoint stabilization -----------------------------
        // The intercept solution's low-pass (the L3 setpoint the navigation chases): the
        // lead arithmetic amplifies the residual estimate noise at BVR ranges (the meter's
        // lead jitter read 38 km/s RMS after P1+P2 - the track is clean, the setpoint
        // still jumps kilometers per tick), so the intercept point and the closing speed
        // ride a per-pilot first-order low-pass (the P1 precedent: each step closes
        // dt/(tau+dt) of the innovation, cadence-independent). A *new* model value: the
        // pre-P3 solution was the raw arithmetic, recomputed from the noisy estimates
        // every tick. Editing the value re-runs the validation matrix and re-pins the
        // golden; the twitch meter's setpoint-jitter ceiling guards the behavior.

        /// <summary>
        /// The intercept-solution low-pass time constant (s): <b>0.75</b> (mid-band of the
        /// plan's 0.5-1 s range - the meter re-decides it). Each tick, the filtered
        /// intercept point and closing speed close <c>dt/(tau+dt)</c> of the innovation
        /// (0.1/0.85 ~= 0.118 at the 0.1 s cadence) - the same first-order law as the
        /// track filter (<see cref="Tracking.PositionTau"/>), one layer up: the track is
        /// the estimate, this is the solution derived from it. The first call and every
        /// target switch seed the solution at pure pursuit (target velocity filter zeroed;
        /// a target switch is a decision, not a twitch - the meter's own rule); within a
        /// continuous hold the low-pass runs.
        /// </summary>
        public const double InterceptTau = 0.75;

        /// <summary>
        /// The intercept target-velocity low-pass time constant (s): <b>60.0</b> - the
        /// second-stage filter on the contact velocity the lead arithmetic reads. The
        /// shared <see cref="Sensors.Track"/> filter's velocity estimate still leaves
        /// ~800 m/s RMS of white-noise jitter at BVR (radar position error ~1.4 km
        /// re-drawn every 0.1 s fix); the lead term multiplies that noise by tGo (tens
        /// of seconds), so the raw solution swings tens of kilometres per tick.
        /// <see cref="InterceptTau"/> smooths the solution after the fact, not the
        /// estimate it is built on: a second first-order stage on the target velocity -
        /// seeded at zero on the first call / target switch like the solution itself -
        /// cuts the lead jitter before the arithmetic. The value is the measured upper
        /// end of the residual-wag sweep (τ 15-90 across five seeds: the lead's post-
        /// contact bank reversals fall from ~44/min to ~1.5-2.7/min at 60 s); the zero
        /// seed keeps the transient pure pursuit while the filter builds the lead. A
        /// *new* model value; editing it re-runs the validation matrix and re-pins the
        /// golden.
        /// </summary>
        public const double InterceptVelocityTau = 60.0;

        // --- Pilot smoothing P6: G-aware flight -----------------------------------------
        // The G side of the same root (the G-LOC probe: 96% of the over-threshold load is
        // the navigation paths saturating against the instantaneous ceiling; pilots cycle
        // in and out of consciousness). The physiology already models the limits; these are
        // the *behavior* constants that use them: the moderation ramp's onset + floor, the
        // headroom margin that activates the "do not deepen" hold, the maneuver gate, the
        // deliberate-recovery trigger/resume, and the post-blackout cautious window. All
        // are *new* model values (the pre-P6 pilot had zero G-awareness - nothing eased
        // bank as exposure approached onset, nothing gated maneuver starts on exposure,
        // nothing used the exposure decay deliberately, and there was no hysteresis).
        // Editing a value re-runs the validation matrix and re-pins the golden; the twitch
        // meter's G-LOC ceiling guards the behavior (the plan's verification: the counter
        // falls, the ceiling tightens in the same commit).

        /// <summary>
        /// The moderation onset (fraction of the blackout exposure clock, <b>0.70</b>): a
        /// zero-skill pilot starts moderating its commanded turn - the tolerance ramps down
        /// toward the floor - once this much of the 5 s exposure has accumulated. The
        /// G-LOC threshold is already skill-scaled (9 g at top skill, 7 g at poor); the
        /// behavior scales the same way (the plan's anticipation): onset shifts down by
        /// <see cref="GlocModerateOnsetShift"/> x skill, so a top-skill pilot starts
        /// moderating at 0.40 - earlier and, the ramp being steeper, harder.
        /// </summary>
        public const double GlocModerateOnset = 0.70;

        /// <summary>
        /// The skill shift of the moderation onset (<b>0.30</b>): the onset fraction minus
        /// 0.30 x skill (top skill moderates from 0.40 of the exposure clock, a poor one
        /// from 0.70). A pure function of skill - no RNG.
        /// </summary>
        public const double GlocModerateOnsetShift = 0.30;

        /// <summary>
        /// The tolerance floor (g, <b>3.5</b>): where the moderation ramp bottoms out at
        /// full exposure - the ramp is linear from the (skill-scaled) onset (tolerance =
        /// threshold) to full exposure (tolerance = floor), so a pilot at 80% of the onset
        /// clock pulls noticeably softer than one at 20%. The floor sits below every
        /// skill-scaled threshold (7-9 g), so a moderated pull always lets the exposure
        /// decay (the tau = 2 s tolerance recovery) instead of accumulating it.
        /// </summary>
        public const double GlocToleranceFloorG = 3.5;

        /// <summary>
        /// The headroom margin (g, <b>1.0</b>): while the live load factor is within this
        /// margin of the pilot's threshold, the G cap activates regardless of the exposure
        /// clock - the jet already riding near its limit does not deepen the pull (the
        /// command cannot exceed the load it is already carrying) - and the same margin
        /// holds the command at the current load until the ramp takes over.
        /// </summary>
        public const double GlocHeadroomMarginG = 1.0;

        /// <summary>
        /// The maneuver gate (fraction of the exposure clock, <b>0.50</b>): a sustained-G
        /// turn commit (the scissors family + the 180-degree reposition family -
        /// <see cref="AirCombat.Core.AI.Maneuvers.SustainedTurn"/>) does not start at or above this
        /// exposure, and never during the post-blackout cautious window. The gate is on
        /// the start decision only - the BFM layer's own minimums and exit rules are
        /// untouched (principle 4), and a maneuver already running finishes its committed
        /// window. The short hard pulls (the break, the pitchback, the guns defense - the
        /// missile/guns defense reflexes) are not gated: a single short pull cannot
        /// accumulate the 5 s blackout exposure on its own, and they are the deliberate
        /// aggressive responses the plan leaves alone.
        /// </summary>
        public const double GlocManeuverGate = 0.50;

        /// <summary>
        /// The deliberate-recovery trigger (fraction of the exposure clock, <b>0.75</b>):
        /// at or above it, with the threat picture allowing (no inbound missile), the
        /// pilot eases off deliberately - the tolerance floors immediately - and lets the
        /// exposure decay (the tau = 2 s law the model already has) instead of riding the
        /// turn to blackout. A threat ends the recovery: a pilot with a missile inbound
        /// keeps pulling what it must (the ramp + the cap still moderate).
        /// </summary>
        public const double GlocRecoveryOnset = 0.75;

        /// <summary>
        /// The deliberate-recovery resume (fraction of the exposure clock, <b>0.30</b>):
        /// the recovery holds until the exposure decays to here (hysteresis - the trigger
        /// and the resume bound a band, so the pilot does not chatter between fighting
        /// and recovering at the edge), then the tolerance returns to the ramp.
        /// </summary>
        public const double GlocRecoveryResume = 0.30;

        /// <summary>
        /// The post-blackout cautious window (s, <b>3.0</b>): after regaining consciousness
        /// the pilot holds a reduced tolerance (threshold minus
        /// <see cref="GlocCautiousMarginG"/>) and does not start sustained-G commits -
        /// no instant re-entry into the commit that caused the blackout (the probe's loop:
        /// blackout, level flight, recovery, the same saturation, blackout again).
        /// </summary>
        public const double GlocCautiousWindow = 3.0;

        /// <summary>
        /// The cautious window's tolerance reduction (g, <b>1.5</b>): below the
        /// skill-scaled threshold for the window's duration (a top-skill pilot wakes up
        /// moderating at 7.5 g, a poor one at 5.5 g) - cautious, but not crippled: the
        /// jet still flies.
        /// </summary>
        public const double GlocCautiousMarginG = 1.5;
    }

    /// <summary>
    /// The BFM law scaling constants (U12 — state-scaled laws): the knobs the
    /// closed-loop guidance laws (<see cref="AI.BfmController"/>) read to scale each
    /// template's intensity (climb/dive rate, throttle, afterburner) from the live energy
    /// state, so two jets at different energies flying the same kind fly different command
    /// signatures — the fight varies the maneuver, not a seed's (principle 2: all pure
    /// functions of the state, no RNG).
    ///
    /// <para>The merge/gain speed fractions are <i>moves</i> of the existing trigger/exit
    /// conventions into the registry (the high yo-yo's 0.8*MaxSpeed trigger,
    /// <see cref="AI.BfmController.HighYoYoTrigger"/>, and the energy family's 1.5*StallSpeed
    /// gain exit, <see cref="AI.BfmController.ShouldExit"/>) — same-valued, so the laws'
    /// intensity references and the triggers share one source (the B3 rule: a move, never a
    /// change). The partial-power throttle is likewise a move of the inline 0.5 (the yo-yo
    /// up-leg / scissors part power). The intensity floor is a <i>new</i> model value (a
    /// deliberate U12 change). Editing any of them re-runs the validation matrix and re-pins
    /// the golden.</para>
    /// </summary>
    public static class Bfm
    {
        /// <summary>
        /// The partial-power throttle setting (<b>0.5</b>): the bleed laws' part power —
        /// the high yo-yo's up-leg and the scissors family part-power here (the bleed is
        /// the point, and the margin pays for it). Moved same-valued from the inline 0.5
        /// (B3 convention); a move, never a change.
        /// </summary>
        public const double PartPowerThrottle = 0.5;

        /// <summary>
        /// The climb/dive-intensity floor (<b>0.25</b>): the energy-scaled laws keep
        /// commanding at least this fraction of the max climb/dive while their family runs,
        /// even as the energy decays toward the corner — the law's intent stays alive and
        /// the flight model resolves what the airframe can actually hold (near corner the
        /// sustained climb is ~0 anyway, so the floor binds only in the transient before
        /// the family's exit backstop ends it). A <i>new</i> model value (a deliberate U12
        /// change).
        /// </summary>
        public const double EnergyIntensityFloor = 0.25;

        /// <summary>
        /// The merge-line speed fraction (<b>0.8</b>): the climb-intensity reference — the
        /// energy margin at 0.8*MaxSpeed is intensity 1.0 (a jet at the merge line pulls
        /// the full climb), decaying toward the floor as it sheds toward its corner.
        /// Mirrors the high yo-yo's trigger line (a.Airspeed &gt; 0.8*MaxSpeed), so the
        /// laws' reference and the trigger share one source. Moved same-valued from the
        /// inline 0.8.
        /// </summary>
        public const double MergeSpeedFraction = 0.8;

        /// <summary>
        /// The gain-line speed fraction (<b>1.5</b>): the dive-intensity reference — the
        /// speed deficit is measured from 1.5*StallSpeed (the energy family's gain exit
        /// line), so a jet at stall dives at full depth and one back at the gain line eases
        /// to the floor (the dive flattens as the speed is regained). Mirrors the
        /// ShouldExit gain exit (a.Airspeed &gt; 1.5*StallSpeed). Moved same-valued from
        /// the inline 1.5.
        /// </summary>
        public const double GainSpeedFraction = 1.5;
    }

    /// <summary>
    /// The defender-break imperfection constants (N5): the seeded, skill-scaled scatter
    /// that makes a defender's break against an inbound missile imperfect. The BVR trace
    /// (2026-12-18) measured the flaw it fixes: the warned defender entered Evade inside
    /// the reaction window and then flew a textbook-perfect break - a full-authority notch
    /// held at the exact beam, 8 g, sustained - which starved the missile's PN guidance
    /// (the zero-closing beam aspect collapses its authority to the <c>BeamAuthorityFloor</c>
    /// residual) so it expired or missed close. Two terms, drawn once per inbound missile
    /// from the battle RNG (the T3.1c precedent) and scaled by (1 - skill) - a top-skill
    /// pilot draws nothing and breaks perfectly:
    /// <list type="bullet">
    /// <item><b>Commit latency</b> (<see cref="BreakCommitLatencyMax"/>): the delay, on
    /// top of the reaction gate, before the committed defensive maneuver starts - while it
    /// runs the pilot flies the general hard-break defense (the fallback, no committed
    /// maneuver). The real-world cue-to-committed-break is 1-3 s; the pre-N5 sim was
    /// ~0.5 s (the trained-reflex floor) and then perfect.</item>
    /// <item><b>Reference error</b> (<see cref="BreakReferenceErrorMax"/>): the angular
    /// error the break is aimed at - the threat reference is rotated by it, so the flown
    /// aspect rides off the true line of sight by the same amount (the notch holds its
    /// beam on the rotated reference; the missile then sees residual closing instead of
    /// the starved beam, and its guidance keeps working). The MAW estimate error (X10) is
    /// the sensing side of an imperfect break; this is the execution side - the two
    /// compose.</item>
    /// </list>
    /// They are <i>new</i> model values (a deliberate N5 model change, not a B3 same-valued
    /// move): editing one re-runs the validation matrix and re-pins the golden.
    /// </summary>
    public static class Evasion
    {
        /// <summary>
        /// The maximum commit latency (s) at zero skill: the draw is uniform in
        /// [0, max x (1 - skill)] - up to 1.5 s for a poor pilot, none for a top-skill
        /// one. It stacks on the reaction gate (the state-entry delay), so the worst-case
        /// cue-to-commit is the reaction reflex plus this.
        /// </summary>
        public const double BreakCommitLatencyMax = 1.5;

        /// <summary>
        /// The maximum reference error (rad, <b>~15°</b>) at zero skill: the draw is
        /// uniform in [-max, +max] x (1 - skill) - up to ~15° off the true line of sight
        /// for a poor pilot, none for a top-skill one. At the terminal speeds (~1000+
        /// m/s) a 15° error leaves ~250 m/s of residual closing for the missile's seeker
        /// - the beam the PN law starves on is not held perfectly.
        /// </summary>
        public const double BreakReferenceErrorMax = 15.0 * Math.PI / 180.0;
    }

    /// <summary>
    /// The missile guidance law's lead-bias constants (F2): the augmented-proportional-
    /// navigation completion that lets a <i>non-closing</i> aspect convert. Pure PN
    /// (<see cref="Weapons.GuidanceLaw"/>) commands <c>N*V_c*λ̇</c> - its gain scales with
    /// the closing speed, so on a beam aspect (the target crossing perpendicular, the range
    /// not shrinking) the command is starved to the <c>BeamAuthorityFloor</c> residual and,
    /// on a parallel beam, points anti-parallel to the velocity: the missile flies straight
    /// past and expires. Real seekers complete PN with <b>lead computation</b> - they fly to
    /// the predicted intercept point when the aspect stops closing. These constants shape
    /// that completion (<see cref="Weapons.GuidanceLaw.PnAcceleration"/>): when the bias
    /// activates, how far ahead the lead point is projected, and how hard the missile turns
    /// onto it. They are <i>new</i> model values (a deliberate F2 model change, not a B3
    /// same-valued move) - editing one re-runs the validation matrix and re-pins the golden.
    /// </summary>
    public static class Guidance
    {
        /// <summary>
        /// The closing fraction (relative to the missile's own speed) below which an aspect
        /// counts as <b>starved</b> and the lead bias activates: the bias weight ramps linearly
        /// from 0 at <c>closing = LeadBlendClosing*v</c> to 1 at <c>closing = 0</c>. 0.5 mirrors
        /// the launch gate's own boundary (<see cref="Weapons.MissileIntercept"/> treats
        /// <c>closing &lt; v*0.5</c> as "not usefully closing" for its time-to-go) - an aspect
        /// closing slower than half the missile speed is not closing in any useful sense, so the
        /// lead computation takes over there and pure PN keeps every genuinely closing geometry
        /// (head-on, tail chase) bit-identical.
        /// </summary>
        public const double LeadBlendClosing = 0.5;

        /// <summary>
        /// The time-to-go floor (fraction of the missile's speed) for the lead-point
        /// extrapolation: on a starved aspect the law assumes the missile can close at its own
        /// speed (it is faster than the target), giving <c>tGo = dist / (LeadClosingFloor*v)</c>
        /// - a finite, reachable lead point instead of the infinite one a zero closing would
        /// produce. 1.0 mirrors the gate's effective beam time-to-go (<c>dist/v</c>), so the
        /// live lead point lands where the gate's does and the two agree on the conversion.
        /// </summary>
        public const double LeadClosingFloor = 1.0;

        /// <summary>
        /// The lead-bias gain (1/s): the acceleration commanded toward the lead point per unit
        /// of direction error, scaled by the missile's speed - so the commanded turn <i>rate</i>
        /// (<c>LeadGain*|leadDir - curDir|</c>) is speed-independent. 0.25 is the *uncapped*
        /// commitment rate - enough to bend onto the intercept within a few seconds when the
        /// energy state can pay for it (at 90° off the lead direction: ~20°/s at full bias).
        /// In practice the energy-aware turn budget
        /// (<see cref="Weapons.MissileKinematics.SustainedLoadFactor"/>) usually binds first -
        /// a thrust-balanced ~26 g at cruise turns the same 90° at ~11°/s <i>while holding
        /// speed</i> - so the gain sets the bias's shape while unbound (the gentle end of the
        /// ramp) and the budget sets its affordability (the hard end). A deliberate F2 model
        /// value: editing it re-runs the validation matrix and re-pins the golden.
        /// </summary>
        public const double LeadGain = 0.25;

        /// <summary>
        /// Lever 3 (decision point 9) - the seeker-lock model. The radial-velocity (range-rate)
        /// scale of the lock ramp (m/s): the seeker's lock efficiency ramps linearly from 1 at
        /// <c>|radial| >= NotchClosing</c> down to its floor at <c>|radial| = 0</c> (a beam
        /// aspect - the target crossing, the range rate collapsed). This is the radar seeker's
        /// <b>Doppler notch</b> threshold: a Doppler seeker discriminates the target on its
        /// range rate, and when the defender holds a break the radial velocity falls into the
        /// clutter notch and the lock drops - the same absolute-m/s band the ground radar's MTI
        /// notch uses (<see cref="Sensors.RadarPhysics.NotchWidth"/>, 30 m/s), widened here for
        /// the missile's own terminal seeker. The IR seeker shares the scale but degrades only
        /// to <see cref="IrLockFloor"/> (a heat seeker has no Doppler gate - it is notch-
        /// resistant). A deliberate lever-3 model value: editing it re-runs the validation
        /// matrix and re-pins the golden.
        /// </summary>
        public const double NotchClosing = 120.0;

        /// <summary>
        /// Lever 3 (decision point 9) - the seeker-lock model. The residual lock efficiency an
        /// <b>IR</b> seeker keeps at a beam aspect (<c>|radial| = 0</c>): the gentle beam
        /// degradation that stands in for the notch-resistance of a heat seeker. A radar seeker
        /// collapses to 0 on a held perfect notch (the Doppler gate loses the target); the IR
        /// seeker keeps this fraction - it degrades with the target's aspect (less plume seen
        /// broadside) but never loses lock, so the defender's notch does not defeat it (the
        /// T4.3(d) anchor: a defender does not notch a heat seeker). A deliberate lever-3 model
        /// value: editing it re-runs the validation matrix and re-pins the golden.
        /// </summary>
        public const double IrLockFloor = 0.85;
    }

    /// <summary>
    /// The warhead-class lethality falloff exponents (F3): the miss-distance geometry
    /// term <c>L^n/(L^n + d^n)</c> - which preserves the lethal radius <c>L</c> as the
    /// half-Pk distance for every class - with the exponent <c>n</c> set by the warhead
    /// class (<see cref="Weapons.WarheadClass"/>). A steeper exponent collapses the Pk
    /// faster beyond <c>L</c>; a shallower one carries it further. They are <i>new</i> model
    /// values (a deliberate F3 model change, not a B3 same-valued move): editing one re-runs
    /// the validation matrix and re-pins the golden.
    /// </summary>
    public static class Warhead
    {
        /// <summary>
        /// The fragmentation exponent: <b>3</b> (cubic). A fragmentation warhead's killing
        /// mechanism is the casing-fragment cloud - a <i>finite</i> cloud that disperses, so
        /// the effective fragment density (and the Pk) collapses beyond the nominal lethal
        /// radius faster than inverse-square: fragments decelerate, spread, and lose lethality
        /// with distance. The cubic tail approximates that finite reach while keeping <c>L</c>
        /// the half-Pk distance. Near the burst (d &lt; L) the cubic term is marginally higher
        /// than inverse-square (a dense cloud) - a small, documented near-field effect swamped
        /// by the lethal-radius ordering at any realistic miss distance.
        /// </summary>
        public const double FragmentationExponent = 3.0;

        /// <summary>
        /// The continuous-rod exponent: <b>2</b> (the historical inverse-square geometry,
        /// <c>L^2/(L^2+d^2)</c>). A continuous-rod warhead (the AIM-120D's WDU-41/B) jets into an
        /// expanding ring whose lethality within the ring is carried by the lethal radius; the
        /// ring's far-field falloff matches the inverse-square term the model has always used.
        /// Keeping it at 2 leaves the rod-class Pk - and the closed AIM-120D anchor - bit-identical.
        /// </summary>
        public const double ContinuousRodExponent = 2.0;

        /// <summary>
        /// The blast exponent: <b>2</b> (the historical inverse-square geometry). A large
        /// blast/impulse warhead (the SAM / ARM / bomb class) carries its shot with a wide
        /// lethal radius <c>L</c>; its far-field impulse falloff matches the inverse-square
        /// term, and the fuze-class geometry that reaches it is near-field (d &lt;= L), where the
        /// exponent is second-order. Keeping it at 2 leaves the blast-class Pk - and the SEAD
        /// leg - bit-identical.
        /// </summary>
        public const double BlastExponent = 2.0;
    }

    /// <summary>
    /// The countermeasure-discrimination constants (F4): the per-seeker-type model that
    /// replaces the single flat burst-probability with physics - flare seduction as a
    /// function of the burst's aspect/altitude/thrust/count, and chaff as a centroid-vs-
    /// range-gate competition whose brightness share is read against the target's own
    /// (aspect-aware) RCS, with an active-seeker ECCM discrimination. They are <i>new</i>
    /// model values (a deliberate F4 model change, not a B3 same-valued move): editing one
    /// re-runs the validation matrix and re-pins the golden.
    /// </summary>
    public static class Countermeasures
    {
        /// <summary>
        /// The flare-altitude gain: <b>0.25</b>. Flare seduction of an IR seeker improves
        /// with altitude - a cold, clean sky background and thin, dry air (less IR
        /// attenuation over the terminal path, less ground-clutter masking) let the flare
        /// stand out as a clean, hot point source the seeker's amplitude tracker locks onto.
        /// The factor ramps from 1.0 at sea level to <c>1 + gain</c> at
        /// <see cref="FlareAltRefAlt"/>, then saturates. An engineering estimate (the
        /// background-contrast mechanism), not a sourced per-type number.
        /// </summary>
        public const double FlareAltitudeGain = 0.25;

        /// <summary>
        /// The flare-altitude reference altitude (m): <b>10 000</b>. The altitude at which
        /// the <see cref="FlareAltitudeGain"/> saturates (above it, no further gain).
        /// </summary>
        public const double FlareAltRefAlt = 10_000.0;

        /// <summary>
        /// The afterburner mask: <b>0.65</b>. An afterburning target's plume is a far brighter
        /// IR source than a flare, so the flare must outshine it to win the seeker's
        /// amplitude discrimination - seduction of an afterburning jet is harder. The factor
        /// multiplies the flare burst's success by this when the defender has the afterburner
        /// lit (dry thrust: 1.0). An engineering estimate (the plume-masking mechanism).
        /// </summary>
        public const double FlareAfterburnerMask = 0.65;

        /// <summary>
        /// The flare-burst floor: <b>0.70</b>. The seduction multiplier of the smallest burst
        /// (one flare). A burst presents several competing IR sources to the seeker - the more
        /// flares, the harder the discrimination - so the factor ramps linearly from this floor
        /// at one flare to 1.0 at a full burst (the EW suite's burst size). It is also how
        /// depletion bites: an aircraft down to its last flares presents a weaker burst, so its
        /// IR Pk rises late in a battle.
        /// </summary>
        public const double FlareBurstFloor = 0.70;

        /// <summary>
        /// The chaff-cloud RCS per dispensed countermeasure: <b>8 m^2</b>. A chaff burst forms a
        /// dipole cloud whose resonance-scattering cross-section outshines the airframe it
        /// protects - the seeker's centroid tracker is pulled toward the brighter cloud. Each
        /// countermeasure in the burst contributes this much effective RCS (an engineering
        /// abstraction of a resonance-sized dipole sub-cloud; a full burst's cloud dominates a
        /// conventional airframe's ~1-10 m^2 return). The cloud's share of the total return,
        /// <c>σ_cloud / (σ_cloud + σ_target)</c>, is the centroid competition; the target's own
        /// aspect-aware RCS (G1) is the denominator, so a brighter target resists the pull.
        /// </summary>
        public const double ChaffCloudRcsPerStrip = 8.0;

        /// <summary>
        /// The active-seeker chaff discrimination: <b>0.25</b>. An active-radar seeker (Fox 3,
        /// fire-and-forget) carries ECCM - Doppler processing separates the chaff cloud, which
        /// decelerates rapidly under drag and drifts with the wind, from the target, which keeps
        /// flying at speed; the cloud is discriminated and the missile stays on the target. A
        /// semi-active seeker (Fox 2 - riding the launcher's illumination with a simpler tracker)
        /// and a command-guided SAM (Fox 0 - its fire-control track) lack that discrimination and
        /// are fully pulled by a bright cloud (factor 1.0). This is the per-seeker-type
        /// discrimination the F0 baseline already hinted at (the ARH R-77 decoyed ~0.8% vs the
        /// SARH R-27 ~30%); F4 makes it an explicit model term rather than pure geometry.
        /// </summary>
        public const double ArhChaffDiscrimination = 0.25;
    }

    /// <summary>
    /// The subsystem-damage constants (I1): the <b>location model</b> - the weights with
    /// which a damaging hit picks the subsystem it strikes - and the engine-loss
    /// <b>glide reach</b> that decides glide-home vs eject. They are <i>new</i> model
    /// values (a deliberate I1 model change, not a B3 same-valued move): editing one
    /// re-runs the validation matrix and re-pins the golden. The weights are one shared
    /// table (the review's "a location model", singular) - representative doctrine
    /// coefficients, no published anchor, in the same convention as the other damage
    /// ramps (<see cref="Air.Aircraft.EffectiveSensorFactor"/>); a per-airframe
    /// vulnerability table is a data unit, not this one.
    /// </summary>
    public static class Subsystems
    {
        /// <summary>
        /// The engine's share of the location roll: <b>0.30</b>. The engine is a large,
        /// consequential target (the intake path, the engine face behind it) - the most
        /// frequently struck subsystem on a forward-hemisphere hit, but still protected
        /// by the airframe around it.
        /// </summary>
        public const double EngineLocationWeight = 0.30;

        /// <summary>
        /// The radar's share: <b>0.20</b>. The radome is a small, expendable nose section
        /// - less often struck than the engine or the cockpit, but a hit there routinely
        /// destroys the radar (the antenna behind a composite radome does not survive).
        /// </summary>
        public const double RadarLocationWeight = 0.20;

        /// <summary>
        /// The flight controls' share: <b>0.25</b>. Control runs and hydraulics thread
        /// the whole airframe (wing roots, fuselage spine), so a hit anywhere can sever
        /// them - the second-most-struck subsystem, and the one whose loss is
        /// unrecoverable (the jet crashes).
        /// </summary>
        public const double FlightControlsLocationWeight = 0.25;

        /// <summary>
        /// The pilot's share: <b>0.25</b>. The cockpit is a known hit zone - protected
        /// (the cockpit box, the canopy frame) but not immune; a hit here wounds the
        /// pilot (G/SA penalties) or, on the worst rolls, kills him (the jet crashes).
        /// </summary>
        public const double PilotLocationWeight = 0.25;

        /// <summary>
        /// The glide ratio (distance per altitude) the engine-loss decision assumes:
        /// <b>10</b>. A clean fighter glides on the order of 10-20:1 at best glide; the
        /// decision heuristic ("is base inside <c>glideRatio x AGL</c>?") takes the
        /// conservative end. It is the pilot's <i>decision</i> criterion, not a promise:
        /// the flight model's dead-engine descent (the stall floor's ~20 m/s sink) is
        /// worse than the clean-glide figure, so a jet that takes the glide home may
        /// still crash short - the honest outcome of a bad decision made on good
        /// information.
        /// </summary>
        public const double GlideRatio = 10.0;
    }

    /// <summary>
    /// The naval constants (I2 - armed, damageable ships): the <b>surface-return</b>
    /// scaling that gives a ship's radar cross-section its detection-range weight, the
    /// <b>sea-skimmer geometry</b> (the launch floor an anti-ship missile must fly
    /// above to reach a ship - a sea-skimming target is hard to hit from above), and
    /// the <b>strike-discipline ranges</b> the pilot's anti-ship side action gates on.
    /// They are <i>new</i> model values (a deliberate I2 model change, not a B3
    /// same-valued move): editing one re-runs the validation matrix and re-pins the
    /// golden. The convention matches the other damage/envelope ramps
    /// (<see cref="Subsystems"/>): representative doctrine coefficients, no published
    /// anchor - the per-ship class data (RCS, SAM magazine) lives on the ship itself.
    /// </summary>
    public static class Naval
    {
        /// <summary>
        /// The surface-return RCS scaling: <b>0.02</b>. A ship's radar cross-section is
        /// enormous (a frigate is ~5 000 m^2 - orders of magnitude above a fighter), but
        /// the sea-surface return is violently cluttered: the detection range scales
        /// with RCS to the 1/4 power, so the raw figure would hand a surface searcher an
        /// unphysically long reach. The 0.02 factor folds the clutter-limited surface
        /// search into the effective return a surface-search radar actually resolves -
        /// the same "the physics says, the sensor says less" convention as the jamming
        /// and clutter factors.
        /// </summary>
        public const double SurfaceRcsFactor = 0.02;

        /// <summary>
        /// The sea-skimmer launch floor: <b>300 m</b>. A ship presents a low, small
        /// target near the sea surface; an anti-ship missile launched from a high
        /// altitude must dive through the sea-skimming layer to reach it, and the
        /// strike gate refuses a shot from below this altitude-over-target (the
        /// engagement geometry the seeker's dive profile demands). It is the strike
        /// discipline's floor, not the missile's own minimum launch range.
        /// </summary>
        public const double SeaSkimLaunchFloor = 300.0;

        /// <summary>
        /// The strike engagement's preferred altitude band, upper bound: <b>9 000 m</b>.
        /// A strike package loiters above the SAM envelopes but low enough that the
        /// anti-ship missile's dive to a sea-skimmer stays within its energy budget -
        /// the side action prefers a contact this high or lower (the release geometry
        /// the ballistic/dive solution is comfortable with).
        /// </summary>
        public const double StrikeCeiling = 9_000.0;
    }

    /// <summary>
    /// Aerial refueling (K1): the tanker's offload geometry and rate. The eight
    /// constants are the mechanism's whole model - the envelope a receiver must hold
    /// to receive, the rate at which a tanker offloads, the range within which a
    /// fuel-critical fighter diverts to a tanker instead of returning to base, the three
    /// station-keeping figures of the approach law (the braking-curve deceleration it
    /// plans on, the dash margin it caps the closing speed at, and the hold point astern
    /// of the tanker the receiver rides), and the tanker's racetrack geometry (leg length
    /// and turn rate - the refueling airway pattern the track flies).
    /// </summary>
    public static class Refueling
    {
        /// <summary>
        /// The refueling envelope (m): <b>150</b>. The radius within which a receiver
        /// holds station to take fuel. <b>A documented playability divergence</b>: a
        /// real boom connection is a ~10-30 m formation act, but in-sim aircraft fly
        /// at combat speeds (200+ m/s) and the navigation granularity is hundreds of
        /// metres - a real-geometry envelope would never be held. 150 m is the band
        /// the station-keeping law closes and holds (measured): the approach law
        /// flies a hold point <see cref="HoldDistance"/> astern - inside it with
        /// margin - its braking-curve dash and terminal station-keep bring it in
        /// matched, so the jet rides the wake and the transfer accumulates; the transfer
        /// is still a
        /// deliberate act - the receiver must commit to the tanker's track and
        /// hold it. (The first design's pure-pursuit station-keeping against a
        /// <i>circling</i> tanker was measured to beat against it - closest approach
        /// ~900 m, then divergence - which is why the tanker flies a racetrack
        /// track (<see cref="TrackLegLength"/>) and the approach law is a braking-curve
        /// formation law, not pursuit; a receiver that arrives hot beats against the
        /// hold point too, which is what <see cref="BrakeDecel"/>'s conservative
        /// sizing is against.)
        /// </summary>
        public const double Envelope = 150.0;

        /// <summary>
        /// The offload rate (kg/s): <b>30</b>. The tanker's total fuel flow to its
        /// receivers - the KC-135 boom's published ballpark (a few tens of kg/s), and
        /// paced to matter: it fills an F-16's 3 000 kg in ~100 s, a real commitment
        /// (a minute of station-keeping in a fight), not an instant top-off. Shared
        /// evenly between the receivers inside the envelope at once (one pump, however
        /// many hoses): two receivers drain the tanker at twice the per-receiver rate.
        /// </summary>
        public const double RateKgPerSecond = 30.0;

        /// <summary>
        /// The diversion range (m): <b>150 km</b>. The range within which a
        /// fuel-critical fighter diverts to a tanker instead of returning to base -
        /// beyond it, the tanker is not worth the detour and the jet goes home (the
        /// existing RTB path, unchanged). A tanker's on-station broadcast reaches the
        /// whole faction (the same principle as the shared ground picture), so the
        /// range is a doctrine choice, not a sensor limit.
        /// </summary>
        public const double DiversionRange = 150_000.0;

        /// <summary>
        /// The braking-curve deceleration (m/s^2): <b>0.9</b>. The deceleration the
        /// approach law's speed plan assumes when it computes the speed from which the
        /// receiver can bleed to the tanker's speed exactly at the hold point
        /// (v = √(v_tanker^2 + 2*a*runway) - the approach-speed law's shape). Sized
        /// <i>conservative</i> against the measured idle deceleration in the refueling
        /// band (~1.0 m/s^2 at 190 m/s rising to ~1.3 at 260, parasitic-dominated):
        /// the curve is always trackable, so the receiver arrives matched or slightly
        /// cold - a cold jet trails the hold point benignly and stays in the envelope,
        /// while a hot one overshoots and beats against it (the failure both earlier
        /// sizings hit: a proportional margin bled over 5 km demanded ~2.0 m/s^2, above
        /// the airframe's whole authority, and the jet arrived ~30 m/s hot and orbited;
        /// at the 300 m/s dash speed itself thrust ~ drag through the transonic wave
        /// drag, the sustained bank floored at 1g, and the jet could not turn with the
        /// tanker at all). Do not raise it past the measured idle bleed - the margin
        /// between the curve and the authority is what guarantees the matched arrival.
        /// </summary>
        public const double BrakeDecel = 0.9;

        /// <summary>
        /// The dash-margin cap (m/s): <b>40</b>. The most the approach law flies over
        /// the tanker's speed in the dash phase - the cap on the braking curve's target,
        /// so a long divert (a jet 150 km out) dashes in at a join-compatible margin
        /// instead of arriving hundreds of m/s hot. The curve itself takes over inside
        /// the range where √(v_tanker^2 + 2*<see cref="BrakeDecel"/>*runway) falls below
        /// the cap (~9 km at the tanker's cruise), handing the jet a flyable bleed;
        /// inside the station-keeping gate the terminal P-loop takes over entirely (see
        /// <see cref="StationKeepClosure"/>), which is the phase that actually closes the
        /// last miles - the curve alone decays them exponentially and never arrives.
        /// </summary>
        public const double StationKeepSpeed = 40.0;

        /// <summary>
        /// The terminal closure cap (m/s): <b>8</b>. The most the approach law closes
        /// over the tanker's speed inside the station-keeping gate - the join's closing
        /// figure, an order of magnitude below the dash margin (<see cref="StationKeepSpeed"/>,
        /// which caps the far-out dash). Sized against the envelope's slack: the worst-case
        /// residual closure at the hand-over stops in ~32 m at the measured idle bleed
        /// (~1 m/s^2 in the refueling band), landing the jet at hold point + 32 m - inside
        /// the <see cref="Envelope"/>'s 70 m of margin. It also sizes the gate: the runway
        /// at which the braking curve's closure (~ a*runway/v_t) equals this cap is where
        /// the dash and terminal plans hand over, continuously in speed, at any tanker
        /// speed (the gate is derived in the law, not tuned as a constant of its own).
        /// </summary>
        public const double StationKeepClosure = 8.0;

        /// <summary>
        /// The station-keeping range gain (1/s): <b>0.02</b>. The terminal phase's P-loop
        /// gain on the range error - inside the gate the closing speed is
        /// (distance - hold point) x this gain, capped at <see cref="StationKeepClosure"/>.
        /// The proportional band (cap / gain ~ 400 m) is what eases the arrival: the closure
        /// eases to zero at the hold point instead of stepping, so the jet settles on the
        /// boom position matched rather than beating against it.
        /// </summary>
        public const double StationKeepGain = 0.02;

        /// <summary>
        /// The hold distance (m): <b>80</b>. The station-keeping point is this far
        /// astern of the tanker, at the tanker's altitude - the boom position in
        /// effect. It sits inside the <see cref="Envelope"/> (150 m) with 70 m of
        /// margin, so a jet holding its station point is taking fuel.
        /// </summary>
        public const double HoldDistance = 80.0;

        /// <summary>
        /// The racetrack leg length (m): <b>40 000</b>. The tanker's refueling track
        /// (the real airway pattern: straight legs joined by 180° turns) flies this
        /// far down each leg before turning. Paced on the transfer: a straight leg at
        /// the tanker's measured cruise (~190 m/s) is ~210 s - a full F-16 top-off
        /// (~100 s at <see cref="RateKgPerSecond"/>, ~19 km at cruise) fits inside one
        /// leg with margin, so a receiver that joins on a leg can complete its transfer
        /// before the turn. The offset between the two legs emerges from the turn itself
        /// (twice the turn radius, <see cref="TrackTurnRate"/>), so the track shuttles
        /// around its entry point instead of drifting across the map.
        /// </summary>
        public const double TrackLegLength = 40_000.0;

        /// <summary>
        /// The racetrack turn rate (rad/s): <b>π/75</b> (2.4°/s) - re-derived from
        /// measurement, not the standard-rate figure. A standard rate (π/60, 3°/s) at
        /// the tanker's cruise resolves to n = 1.46 sustained - above the KC-135's
        /// full-power sustained limit (1.44 at 200 m/s / 8 km / full mass, measured) -
        /// so the track's turn floor saturates at full throttle against the reversed
        /// speed command and the tanker bleeds 300 -> 186 m/s through the turn, then
        /// mushes to its stall floor (measured). π/75 needs n = 1.32 at 200 m/s (floor
        /// ~ 0.92, inside the 1.44 limit with margin): the tanker holds 198-200 m/s
        /// and 8 000 m through the whole 75 s turn (measured). The fighter receiver
        /// turns at the same rate inside the hold (its own bank for it is sustainable).
        /// Sustainable band at π/75: ~174-353 m/s.
        /// </summary>
        public const double TrackTurnRate = Math.PI / 75.0;
    }
}
