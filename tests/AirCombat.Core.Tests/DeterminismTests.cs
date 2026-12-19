using AirCombat.Core.Air;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.4(b): the cross-platform determinism canary. A fixed-seed battle is run and its
/// <see cref="BattleFingerprint"/> (a culture-invariant, 1 m-rounded SHA-256 of the
/// event-type sequence + durable final state + result) is asserted to equal a committed
/// golden constant. The same constant must hold on every CI platform (Windows + Linux):
/// if a platform ever diverges - a floating-point, culture, or enumeration-order
/// difference - the hash differs and the canary fails.
///
/// <para>The golden was computed on Windows. It is deliberately coarse (1 m positions,
/// event *types* not messages) so that harmless ulp-level / culture differences cannot
/// flip it, while any real divergence (a different event, a jet ending elsewhere, a
/// different winner) does.</para>
/// </summary>
public class DeterminismTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>
    /// The canonical cross-platform battle: the modern scenario (24 aircraft, twelve
    /// data-driven types, ground + ships, all three missile guidance types, data links,
    /// EW) at its default seed, run for a fixed 500 s. Rich enough to exercise every
    /// code path; capped so CI stays fast and the snapshot is a fixed-length,
    /// deterministic point in the battle.
    /// </summary>
    private static BattleSimulation RunCanonical()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var sim = Scenarios.ModernBattle(roster).WithMissileCatalog(TestData.MissileCatalog()).Build();
        for (var i = 0; i < 5_000 && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }

    /// <summary>
    /// The golden fingerprint of <see cref="RunCanonical"/>. Computed on Windows; CI runs
    /// the same battle on Linux and asserts the identical value. If this ever changes, a
    /// behaviour change landed - investigate (and confirm it is intended and
    /// cross-platform-stable) before updating the constant.
    ///
    /// <para>Re-pinned 2026-12-03 for T4.1(a) (flyout fidelity): the propellant mass burn,
    /// the altitude-integrated drag, the real wave-drag shape, the L2 launch model, the
    /// 0.25*max-range loft, and the Steer S2 guidance all change the battle's trajectory,
    /// so the fingerprint moved. The change is intended (a more faithful flyout) and
    /// deterministic, so the new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-05 for T4.1(b): the two-body no-escape gate (and the SARH
    /// illumination gate, which requires a live radar return) change *which* missiles fire
    /// and how the battle resolves, so the fingerprint moved again. The change is intended
    /// (an honest launch gate) and deterministic - the same-seed determinism canary
    /// (<see cref="Fingerprint_Is_Deterministic_For_A_Fixed_Seed_And_Differs_Across_Seeds"/>)
    /// still passes - so the new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-06 for T4.2(a): the propeller branch, the wave-drag rise
    /// past each airframe's critical Mach, and the deleted top-speed clamp change every
    /// airframe's speed and energy behaviour, so the fingerprint moved again. The change
    /// is intended (physical top speeds instead of plateaus) and deterministic - the
    /// same-seed determinism canary still passes - so the new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-07 for T4.2(b): the per-aircraft gun spec (fire rate,
    /// muzzle velocity, energy-scaled round damage, mounting dispersion) changes every
    /// gun burst in the battle, so the fingerprint moved again. The change is intended
    /// (real gun physics instead of one hard-coded bullet) and deterministic - the
    /// same-seed determinism canary still passes - so the new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-07 for T4.2(c): the turn model (the altitude-dependent
    /// sustained turn, the AoA-limited instantaneous turn) changes every high-g turn in
    /// the battle - the banks, the energy bleed, and the evades all move - so the
    /// fingerprint moved again. The change is intended (era-appropriate turn authority)
    /// and deterministic - the same-seed determinism canary still passes - so the new
    /// golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-08 for T4.3(a): the live `Steer` now flies proportional
    /// navigation (`GuidanceLaw.PnAcceleration`) instead of extrapolating a lead point, so
    /// every missile fly-out in the battle re-aims - the event sequence and where the jets
    /// end up both move - and the fingerprint moved again. The change is intended (the real
    /// terminal-seeker law) and deterministic - the same-seed determinism canary still
    /// passes - so the new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-08 for T4.3(b): the IR launch doctrine - the aspect-scaled
    /// seeker lock gate (a head-on shot beyond 0.4x the lock range is not taken) and the
    /// 500 m minimum launch range on the IR types - changes *which* IR missiles fire in
    /// the battle, so the event sequence and the fingerprint moved. The change is intended
    /// (the seeker can only acquire the aspects and ranges it can actually lock) and
    /// deterministic - the same-seed determinism canary still passes - so the new golden
    /// is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-08 for T4.3(c): wipeout/attrition - damage now degrades the
    /// sensor suite's reach and the gun's rate (the `EffectiveMaxG` doctrine), a jet hit by
    /// a missile that survives loses its launch systems, and a badly damaged pilot aborts
    /// the mission (RTB) and lands - so wounded jets leave the fight instead of fighting on
    /// at full effectiveness, the event sequence and the end positions move, and the
    /// fingerprint moves. The change is intended (attrition, not just wipeout, decides a
    /// battle) and deterministic - the same-seed determinism canary still passes - so the
    /// new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-08 for T4.3(d): the notch - a pilot evading a radar-guided
    /// missile now flies its line of sight perpendicular (the `Notch` BFM law) instead of
    /// the energy/geometry picks, and the gate's defender mirrors the phase - so every BVR
    /// evade in the battle (and every launch the no-escape gate blesses) changes, the event
    /// sequence moves, and the fingerprint moves. The change is intended (the classic
    /// counter to a Doppler/PN seeker: at the beam the radial velocity the seeker needs
    /// collapses toward zero) and deterministic - the same-seed determinism canary still
    /// passes - so the new golden is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-09 for the Tier-4 exit load-factor fix: `StepMissiles`
    /// resets the missile's `LoadFactor` to 1.0 at the top of each tick, so a non-steering
    /// tick (a decoy coast, a dead target, post-burnout coast) relaxes to straight flight
    /// instead of sustaining the previous turn's induced drag - every coasting missile's
    /// energy changes, the event sequence and the end state move, and the fingerprint
    /// moved. The change is intended (drag was charged for turns not being made) and
    /// deterministic - the same-seed determinism canary still passes - so the new golden
    /// is the correct pin.</para>
    ///
    /// <para>Re-pinned 2026-12-09 for W2.2a (the beam-authority floor):
    /// `GuidanceLaw.PnAcceleration` now floors the closing-speed clamp at
    /// `BeamAuthorityFloor x |missile speed|` - a non-closing aspect gets a residual
    /// command in the LOS-drift direction (overshoot recovery) instead of a starved
    /// zero. Every missile that crosses the beam flies differently - the event sequence
    /// and the terminal state move, and the fingerprint moved. The change is intended
    /// (a real seeker's authority degrades on a beam aspect, it does not vanish) and
    /// deterministic - the same-seed determinism canary still passes - so the new
    /// golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-09 for W2.1b (the fire-and-forget launch exemption): an
    /// ARH (Fox 3) missile now launches on a fresh - even jamming-degraded - radar fix,
    /// below the skill-scaled quality bar; a SARH keeps the bar. *Which* missiles fire
    /// against a jamming defender changes (the BVR deadlock opens), so the event sequence
    /// and the fingerprint moved. The change is intended (the missile's own seeker does
    /// the terminal acquisition - the launcher's track only cues it) and deterministic -
    /// the same-seed determinism canary still passes - so the new golden is the correct
    /// pin.</para>
    /// <para>Re-pinned 2026-12-09 for W3(b) (the lethal-radius kill): a warhead that
    /// detonates inside its lethal radius is now a kill instead of a wound - the
    /// canonical battle's hit outcomes, the Kill/Hit event sequence, and the jets that
    /// end the battle alive all change, and the fingerprint moved. The change is
    /// intended (fragmentation inside the lethal radius is an airframe kill; the old
    /// wound-everything semantics let a pristine jet survive any single missile) and
    /// deterministic - the same-seed determinism canary still passes - so the new golden
    /// is the correct pin.</para>
    /// <para>Re-pinned 2026-12-09 for W5 (the lead-error dispersion): the aim error now
    /// carries a lead-error term (1/2*a*tGo^2) on top of the fixed sight cone - the range
    /// degradation real gunnery has (the WWII gun-Pk suspect, docs/validation.md). The
    /// canonical battle's merge-phase gun fights scatter wider at range, so their hit
    /// outcomes, damage, and survivors change, and the fingerprint moved. The change is
    /// intended and deterministic - the same-seed determinism canary still passes - so
    /// the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-10 for C2 (the marginal-hit gun damage): a round's damage
    /// now scales with how close its path actually came - full inside the 8 m lethal
    /// radius, tapering linearly to zero at the 20 m sweep edge, instead of full damage
    /// for every path inside the sweep. The canonical battle's merge-phase gun fights deal
    /// less damage per round (the WWII gun-Pk lever - the hit miss-distance p50 is 11-15
    /// m, outside the lethal radius), so their hit outcomes, damage, kills, and survivors
    /// change, and the fingerprint moved. The change is intended (the gun-side analogue of
    /// the missile's T2.2 miss-distance lethality) and deterministic - the same-seed
    /// determinism canary still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-10 for C5 (the named HARM content + bombs): the placeholder
    /// ARM is replaced by the AGM-88C/E (F-15EX) and the Kh-31P (Su-30SM), and the F-15EX
    /// carries CBU-87/Mk-82 bombs - the canonical battle fields both airframes over ground
    /// targets, so the SEAD and bomb employment changes (the ARMs' 148 km seeker reach and
    /// Mach 2.5 fly-out replace the 40 km subsonic placeholder's; the bomb drop solution is
    /// new machinery), and the fingerprint moved. The sorted catalog load (the FindIr
    /// determinism fix) is order-neutral here - the IR lock range it feeds is unchanged
    /// (R-3 -> AIM-9B, both 3000). The change is intended (the real weapons, not placeholders)
    /// and deterministic - the same-seed determinism canary still passes - so the new golden
    /// is the correct pin.</para>
    /// <para>Re-pinned 2026-12-10 for C7 (radar track quality): the scan ripple and the
    /// held-track confirmation now modulate the <i>reported</i> fire-control quality of the
    /// radar track (the per-target sensor selection still reads the base quality - which
    /// sensor sees the target best is a stable physical fact - while the ripple and the
    /// confirmation ride the winner's quality, the freshness the launch gate and the
    /// data-link merge read). The canonical battle's launch timing and merge dynamics move
    /// with it, so the fingerprint moved. The change is intended (the first behavior-changing
    /// unit since C5: track quality over time) and deterministic - the same-seed determinism
    /// canary still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-12 for G1 (aspect RCS): nine of the canonical battle's twelve
    /// types - the F-15EX, F-16, F/A-18F and the Su-35S, MiG-29, Su-30SM, Su-34, MiG-31,
    /// MiG-35 (the F-22/F-35A/F-35C were already anchored) - now declare aspect anchors (the
    /// conventional-jet model: front 0.5x, side 1.5x, rear 0.8x the scalar), so detection is
    /// aspect-dependent: who sees whom, when, and from which aspect all shift, which moves the
    /// launch timing, the merge geometry, and the end state. The change is intended (detection
    /// is now a function of the target's attitude, not just its nominal scalar) and
    /// deterministic - the same-seed determinism canary still passes - so the new golden is the
    /// correct pin.</para>
    /// <para>Re-pinned 2026-12-12 for G3 (mass as state): fuel stops being a timer - the burn
    /// is thrust-driven (TSFC, calibrated so the reference condition burns the old flat
    /// fuelBurn rate), burnt fuel and spent stores take mass off the airframe, and stores on
    /// the rack add drag area. The turn limits read the live mass, so every jet grows lighter
    /// and turns better as its sortie burns down, which moves the launch timing, the merge
    /// geometry, and the end state, and the fingerprint moved. The change is intended (fuel is
    /// weight, not a countdown) and deterministic - the same-seed determinism canary still
    /// passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-12 for F1 (the seeker gimbal): every missile now has a field
    /// of regard - a cone around its axis the seeker can only track within - so lock is lost
    /// (and the guidance falls through to its midcourse/pitbull/coast fallbacks) on every
    /// fly-out whose target leaves the cone, overshoots included, and the gate's two-body
    /// prediction reads the same cone. That reshapes the whole battle's missile exchanges -
    /// the launch timing, the merge geometry, and the end state all move - and the fingerprint
    /// moved with them. The change is intended (a seeker that cannot look behind itself) and
    /// deterministic - the same-seed determinism canary still passes - so the new golden is
    /// the correct pin.</para>
    /// <para>Re-pinned 2026-12-12 for F2 (endgame guidance completion): the PN law now
    /// adds a starved-weighted <b>lead bias</b> - zero on every closing aspect (the
    /// head-on/tail law stays bit-identical), ramping in as the closing starves toward the
    /// beam - bounded by the missile's <b>energy-aware turn budget</b> (the thrust-drag
    /// balance g, <c>MissileAero.SustainedLoadFactor</c>). Every missile that crosses the
    /// beam - the overshoot recovery, the notch fall-through, the terminal lead-pursuit
    /// blend - flies differently: the event sequence and the end state move, and the
    /// fingerprint moved. The change is intended (a real seeker closes the remaining gap
    /// with lead computation, and a commitment the energy state cannot pay for bleeds the
    /// missile out before it reaches the intercept) and deterministic - the same-seed
    /// determinism canary still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-12 for F4 (countermeasure discrimination): the countermeasure
    /// roll is no longer one flat burst probability - an IR seeker is now seduced by flares
    /// (aspect x altitude x thrust x burst count) and a radar seeker faces the chaff-cloud
    /// centroid competition (the cloud's RCS share against the target's own aspect-aware RCS,
    /// with an active seeker's ECCM discriminating the decelerating cloud). Every IR/SARH/ARH
    /// decoy outcome in the battle shifts - the event sequence and the end state move - and
    /// the fingerprint moved. The change is intended (countermeasures as per-seeker-type
    /// physics) and deterministic - the same-seed determinism canary still passes - so the
    /// new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-12 for I1 (subsystem damage): every damaging aircraft hit now
    /// rolls a <b>location</b> - the struck subsystem takes the damage on top of the
    /// structural channel - and a subsystem that crosses zero fires its mission effect: the
    /// engine loss (thrust out, glide-home or eject), the radar loss (dark, no radar-guided
    /// shots), the controls/pilot loss (the crash). The location roll is an RNG draw per
    /// damaging hit inside the weapons step, so it reshapes the whole battle's damage
    /// outcomes - the wound paths, the aborts, the end state all move - and the fingerprint
    /// moved. The change is intended (a hit now damages <i>something</i> specific, and the
    /// log names it) and deterministic - the same-seed determinism canary still passes - so
    /// the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-15 for P1 (pilot smoothing - the track-filter retune): the
    /// sensor <see cref="Sensors.Track"/> is now a dt-aware first-order filter - the position
    /// and velocity <b>time constants</b> (0.4 s and 1.5 s, <see cref="Tuning.Tracking"/>),
    /// not the fixed per-update gains (alpha 0.5 / beta 0.2) that were noise-dominated at the
    /// 0.1 s tick. Every air target's estimated position/velocity - which every pilot steers
    /// on, which the envelope gates and gun lead read, and which the data link and the ground
    /// radars share - is now motion-dominated instead of noise-dominated, so the launch
    /// timing, the evasion reactions, the merge geometry, and the end state all move, and the
    /// fingerprint moved. The EW passive-estimate trackers (MAW/RWR) are deliberately
    /// unchanged - their translated time constants reproduce the old per-tick gains exactly -
    /// and the missile seekers ride <see cref="Sensors.KalmanTrack"/>, which P1 does not touch.
    /// The change is intended (the pilot steers on a stable setpoint instead of the sensor
    /// noise - the twitch meter reads CRR -45%, saturation -16%, toggles -32% on the same
    /// window) and deterministic - the new law is pure IEEE-754 arithmetic, platform-stable
    /// like the rest, and the same-seed determinism canary still passes - so the new golden
    /// is the correct pin.</para>
    /// <para>Re-pinned 2026-12-15 for P2 (pilot smoothing - the control shaping): the pilot's
    /// steering and power commands now ride the <c>PilotControlShaper</c> - a heading-error
    /// deadband, retuned proportional gains with derivative damping (nav 1.6 -> 1.2, evade
    /// 3.0 -> 2.0), a command slew cap, and throttle/afterburner latch bands (<c>Tuning.Pilot</c>)
    /// - on the navigation path and the evasion hard break. Every battle's turn commands, their
    /// timing, and the power state move: the launch geometry, the evasion reactions, the RTB home
    /// legs, and the end state all shift, and the fingerprint moved. The unshaped paths are
    /// deliberately untouched (the SAM break, the map boundary, the BFM maneuvers, the stall/terrain
    /// safety, the landing flare, the loiter, the unconscious level flight, the manual seam), and
    /// the laws are pure arithmetic over the error history - no RNG, so the noise stream is intact.
    /// The change is intended (the twitch meter reads CRR -8%, saturation -36%, toggles -9%, lead
    /// jitter -51% on the same window; G-LOC +7% is the sustained-turn-without-recovery effect the
    /// plan assigns to P6) and deterministic - platform-stable like the rest, and the same-seed
    /// determinism canary still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-15 for P3 (pilot smoothing - the setpoint stabilization): the
    /// intercept solution now rides a per-pilot first-order low-pass - the intercept point and
    /// the closing speed each close <c>dt/(τ+dt)</c> of the innovation per tick
    /// (<see cref="Tuning.Pilot.InterceptTau"/>, 0.75 s, the P1 track-filter law one layer up:
    /// the track cleans the estimate, this cleans the solution derived from it). The first call
    /// and every target switch seed the raw solution (a target switch is a decision, not a
    /// twitch). It rides the two steering paths (<c>DoEngage</c>/<c>DoAttack</c>) of every AI
    /// pilot, both sides: every intercept chase, its launch geometry, the evasion repositioning,
    /// and the RTB home legs shift, and the end state moves with them. The unshaped paths are
    /// untouched (the SAM break, the map boundary, the BFM maneuvers, the stall/terrain safety,
    /// the landing flare, the loiter, the refuel track, the unconscious level flight, the manual
    /// seam - none of them rides <c>InterceptPoint</c>), and the law is pure arithmetic over
    /// existing state - no RNG, so the noise stream is intact. The change is intended (the
    /// twitch meter reads CRR -60%, saturation -10%, toggles -40%, transitions -11%, G-LOC -11%
    /// on the same window, and the new output-side setpoint-jitter metric reads 11.6x below the
    /// input-side lead jitter - the chase is quiet where the raw arithmetic still jumps) and
    /// deterministic - platform-stable like the rest, and the same-seed determinism canary
    /// still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-15 for P6 (pilot smoothing - G-aware flight): the pilot now
    /// moderates its commanded turn as the G-LOC exposure clock approaches blackout - the
    /// tolerance ramps down from the skill-scaled onset (0.70 – 0.3*skill) to the floor (3.5 g)
    /// across the exposure, the headroom hold caps the tolerance at the carried load when
    /// within 1.0 g of the threshold, the deliberate recovery floors the tolerance when
    /// exposure is elevated and the threat picture allows, the post-blackout cautious window
    /// holds a reduced tolerance for 3 s after waking, the maneuver gate refuses sustained-G
    /// turn commits (the scissors family + the 180-degree reposition family) while exposure is
    /// elevated, and the G cap bounds the shaper output so the resolved bank stays within the
    /// tolerance (<see cref="PilotControlShaper"/>, <see cref="PilotPhysiology"/>,
    /// <see cref="Maneuvers.SustainedTurn"/>, <see cref="Tuning.Pilot"/> P6 block). Every
    /// over-threshold turn, every maneuver start, every post-blackout recovery changes - the
    /// command stream, the event log, and the end state all move. The change is intended (the
    /// twitch meter's G-LOC probe established the epidemic - 96% of the over-threshold load is
    /// the navigation paths saturating against the instantaneous ceiling, pilots cycle in and
    /// out of consciousness; P6 reads G-LOC 23.56/100 aircraft-min on the meter's window
    /// (-54% - the first sustained elimination path; a scratch 80k-tick harness over the same
    /// seeds reads 0.00) and saturation 10.8% -> 9.0%) and deterministic - platform-stable
    /// like the rest, and the same-seed determinism canary still passes - so the new golden
    /// is the correct pin.</para>
    /// <para>Re-pinned 2026-12-15 for F2/F3 (evasion realism): two changes move the merge
    /// dynamics. F2 - the F-pole selector reads the stub's own exit threshold: a fast jet
    /// that cannot out-turn the missile flies Break (the geometric exit: the reference swings
    /// 90 deg around the nose, or the range opens) instead of a LowYoYo/UnloadedExtension
    /// stub that ends on its first check - and a pilot-level flap guard (a maneuver ending
    /// within 1.5x its minimum hold records a stub; BeginManeuver refuses a same-kind
    /// restart for <see cref="Tuning.Pilot.FlapCooldownSeconds"/> = 3.0 s). F3 - the
    /// climb-shed selections are gated on climb authority at the up-leg power setting
    /// (<see cref="FlightModel.ClimbAuthority"/> at 0.5 throttle, no AB;
    /// <see cref="Tuning.Pilot.YoYoClimbAuthorityFloor"/> = 0.10): the DoEngage HighYoYo
    /// merge climb and the evasion fast-branch's HighYoYoDefense/Pitchback - measured over
    /// the whole 36-airframe catalog, no airframe holds a real climb in the merge-speed band
    /// on half throttle, so the gate binds exactly where the stub pathology lives and the
    /// fast branch falls through to the scissors family. Every merge, every evade selection,
    /// every maneuver start/stop changes - the command stream, the event log, and the end
    /// state all move. The change is intended (the measured user battle: LowYoYo starts
    /// 161 -> 11, HighYoYo 8 -> 0, consecutive same-kind LowYoYo runs 28 -> 1 with
    /// the max run 14 -> 2 - the stub cycle is dead; the battle resolves faster, 27:13
    /// -> 23:13) and deterministic - neither change touches the RNG (the flap guard is
    /// timer arithmetic, the gate pure arithmetic over existing state) - and the same-seed
    /// determinism canary still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-16 for the seeker acquisition-transient fix: three changes
    /// move every missile's terminal flight. KalmanTrack's first fix no longer feeds the
    /// guidance law a zero-velocity estimate (the PN law's N*Vc/dist gain amplified it into
    /// a large wrong-way command at close range - the measured 395 m/s velocity error at
    /// 282 m range -> a 3729 m/s^2 command, a 50 g slam that bled the missile out and
    /// zigzagged past the fuse): a cold track initializes its velocity by two-point finite
    /// difference on the second fix (the covariance carries the differentiation noise), a
    /// seeker taking over from a fresh midcourse estimate seeds its track with that
    /// estimate instead of re-acquiring cold (<see cref="KalmanTrack.Seed">Seed</see>),
    /// and a track without a velocity estimate holds its steer the one tick the first fix
    /// lands. Every acquisition, every terminal flyout, every fuze timing changes - the
    /// command stream, the event log, and the end state all move. The change is intended
    /// (the hand-flighted miss - the missile that veered one way then the other and flew
    /// past - traced to the cold-start transient; the tracer reads the acquisition
    /// velocity-error spikes down from 395-495 m/s to the 14-64 m/s noise band) and
    /// deterministic - the filter draws no RNG (the measurement noise rides the caller's
    /// stream, unchanged) and the new code is pure IEEE-754 arithmetic - and the same-seed
    /// determinism canary still passes - so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-16 for the in-flight G moderation fix (G-LOC): the BFM
    /// maneuver's turn command now rides the shaper's G-tolerance cap
    /// (<see cref="PilotControlShaper.CapManeuverTurn"/> over <c>CapForG</c>) instead of
    /// bypassing it (<see cref="Pilot.StepManeuver"/>). P6's tolerance cap governed the
    /// normal command paths; the maneuver channel still ran the 13 g instantaneous ceiling
    /// (<see cref="FlightModel"/>'s min(EffectiveMaxG*1.8, 13)) to a blackout - the tracer
    /// split of the 22.0/100 aircraft-min baseline: CombatSpread 55.4% + Wingover 29.6% of
    /// blackouts, maneuver max G 13.00. The cap eases the commanded bank as the exposure
    /// clock fills: maneuver max G 9.11, over-threshold samples 9.4% -> 6.3%, and 314
    /// blackouts -> 0 across the tracer's seeds 1000-1004 (22.0 -> 0.0/100 aircraft-min).
    /// Every maneuver turn, every evade track, every engagement changes - the command
    /// stream, the event log, and the end state all move. The change is intended (the G-LOC
    /// epidemic's root cause; the twitch meter's G-LOC axis reads 21.11 -> 0.00 and
    /// saturation 9.24 -> 4.89 on its window) and deterministic - the cap is pure arithmetic
    /// over existing tolerance state, no new RNG draws - and the same-seed determinism
    /// canary still passes - so the new golden is the correct pin. The same commit carries
    /// the mission-kill accounting fix (a pilot / flight-controls loss is recorded as a Hit,
    /// not a Kill - the <c>DamageOutcome</c> split in <c>Lethality</c>); it is
    /// golden-neutral by construction: it changes only the shot records' classification -
    /// the event stream (the Kill / Crash events fire unchanged) and the durable state are
    /// untouched, and no RNG draw moves.</para>
    /// <para>Re-pinned 2026-12-17 for the wag fix + the damage-agility fix (two user
    /// reports, one commit). <b>The wag fix:</b> the shaper's deadband is now continuous at
    /// the band's edge (the P and D terms act on the error <i>beyond</i> the edge, so
    /// crossing it no longer jumps the command from zero to gain*deadband - the wingman's
    /// pre-merge station-bearing wag), the intercept's closing speed is the geometric range
    /// rate (the old own-speed + half-target proxy put the setpoint off the nose on a
    /// collision course), and the lead's target-velocity input rides its own low-pass
    /// (<see cref="Tuning.Pilot.InterceptVelocityTau"/>, seeded at zero - the raw track
    /// velocity's ~800 m/s RMS noise multiplied by tGo was the lead's post-contact wag).
    /// <b>The damage-agility fix:</b> the roll rate and the bank-response lag ride the
    /// airframe's damage factor (<see cref="Aircraft.DamageManeuverFactor"/>), and the hard
    /// G ceiling is the pristine hard ceiling scaled by the damage factor <i>squared</i>
    /// (<see cref="Aircraft.HardMaxG"/> - the old min(EffectiveMaxG*1.8, 13) let a 20%-
    /// integrity jet still pull ~9 g, evading like pristine); <see
    /// cref="Aircraft.InstantaneousTurnRate"/> reads the same eroded ceiling, so the
    /// pilot's F-pole decision degrades with damage too. Every steering command, every
    /// bank resolution, every engagement changes - the command stream, the event log, and
    /// the end state all move. Both changes are intended (the two user reports) and
    /// deterministic - pure arithmetic over existing state, no new RNG draws - and the
    /// same-seed determinism canary still passes - so the new golden is the correct pin.
    /// The twitch meter's window measures CRR 12.05 -> 4.31 and setpoint jitter 5,282 ->
    /// 1,809 m/s on it.</para>
    /// <para>Re-pinned 2026-12-17 for the no-escape scan fix (the "few BVR shots" defect):
    /// the coarse 8-point scan could step over every hit band of the non-monotone intercept
    /// verdict, collapsing the AIM-120D's no-escape from ~22 km to ~0.75 km at 11 km /
    /// 500 m/s - so the modern jets held fire until the merge. When the coarse scan finds
    /// no hit beyond r = 0, the search now rescans the first half of the range at a 1 km
    /// step; the modern battle fires its long-range shots at 15-32 km again. The change is
    /// intended (the user's BVR report), deterministic (pure gate arithmetic, no RNG draw),
    /// and the same-seed determinism canary still passes - so the new golden is the correct
    /// pin.</para>
    /// <para>Re-pinned 2026-12-18 for the modern scenario's high-altitude deployment (the
    /// user's request: the baseline altitude to a FL400-class cruise). <c>ModernBattle</c> now
    /// fields at <c>baseAltitude 12 000 m</c> (~39 400 ft) and <c>centerAltitude 13 000 m</c>
    /// (the engage waypoint keeps the deployment band's midpoint, as 9 000 was for 8 000 / 10 000),
    /// up from 8 000 / 9 000 m. The richer launch regime is the principled lever against the
    /// expired-short energy budget - the dominant missile-loss class: the jets leave the rail
    /// higher, with less climb to spend and a longer effective envelope. The deployment state
    /// moves, so every track, launch geometry, and event changes - but the edit is intended
    /// (the user's altitude request) and deterministic (a pure scenario-constant change, no new
    /// RNG draw, no model change), and both seed-pinned canaries still pass at the new altitude
    /// un-repinned - <c>Full_ModernBattle_Makes_All_Three_Fox_Calls</c> (seed 18) and
    /// <c>Sead_Happens_In_The_Modern_Battle</c> (seed 1002) - so the new golden is the correct
    /// pin.</para>
    /// <para>Re-pinned 2026-12-18 for the FL400 G-LOC fix (the turn cap + the output
    /// chokepoint). The FL400 deployment (12-13 km) exposed the G-LOC epidemic the prior
    /// epoch's moderation had kept in check at 8-10 km: the two saturated override writers
    /// (the SAM break, the map boundary) rode the 13 g instantaneous ceiling to blackout, and
    /// a stale command on a no-write state transition froze a hard pull while the G tolerance
    /// decayed toward the floor. The fix bounds the override writers' turn commands with the
    /// G-tolerance cap (<c>CapOverrideTurn</c>) and re-asserts that cap on the live command
    /// once per tick after every writer has run (<c>CapOutputTurn</c>), easing the stale pull
    /// toward the tolerance instead of riding it into a blackout. The physiological limit is
    /// untouched (<c>GLocThreshold</c> unchanged) - only the behavioral moderation layer moves.
    /// The blackouts are gone (the probe reads zero across seeds 1000-1002, where the FL400
    /// baseline had 13), but the cap now binds in the high-G regime where it never did at
    /// 8-10 km, so the canonical battle's trajectory moves - every turn command in a
    /// G-moderating merge changes. The edit is intended (the user's G-LOC report) and
    /// deterministic (pure clamping over existing state, no new RNG draw) - so the new golden
    /// is the correct pin.</para>
    /// <para>Re-pinned 2026-12-18 for the Su-27 roster swap (the user's request: the classic
    /// Flanker joins the modern roster, swapping in for the MiG-35's Red slot).
    /// <c>data/aircraft/su27.json</c> adds the 37th airframe — 17 t over 62 m², 2×AL-31F
    /// (245 kN), the N001-family radar at 100 km, the OLS-27 at 10 km, the GSh-30-1, and the
    /// classic loadout (6×R-73 + 4×R-27, the SARH BVR one generation behind the R-77 the
    /// Su-30SM/Su-35 field) — and <c>ModernBattle</c>'s Red array names it in place of the
    /// MiG-35 (the MiG-35's data stays in the roster; the hand-built fixtures still field it).
    /// A different airframe in the fight is a different battle: every trajectory, launch, and
    /// draw reshuffles, and the fingerprint moved. The change is intended (the user's roster
    /// request) and deterministic (a data addition + a roster swap, no model change) — so the
    /// new golden is the correct pin. Both seed-pinned canaries survive un-repinned:
    /// <c>Sead_Happens_In_The_Modern_Battle</c> (seed 1006 — the kill chain still resolves)
    /// and <c>Full_ModernBattle_Makes_All_Three_Fox_Calls</c> (seed 18 — all three guidance
    /// types still fire; the Su-27's R-27 keeps Fox 2 in the field).</para>
    /// <para>Re-pinned 2026-12-18 for N5 (the imperfect defender: the seeker-active MAW
    /// gate + the break scatter). Both halves of the unit move the canonical battle. The
    /// MAW gate (<c>IncomingMissileOn</c> now requires <c>MissileState.Seek</c> — the
    /// seeker's coast phase no longer cues the defender; N4's emission-gate half) moves
    /// every BVR defender's cue later — the cue now rides the seeker's turn-on, not the
    /// launch — so the evade, the launch decisions around it, and the engagement timelines
    /// all shift. The break scatter adds a seeded draw per missile at each cued defender's
    /// cue time (a commit latency + a rotated break reference, skill-scaled): the warned
    /// pilot flies a two-phase response — the general hard-break fallback during the
    /// commit, then the committed maneuver aimed off the true line of sight — which keeps
    /// a residual closing speed and the missile's PN law working where the perfect
    /// sustained notch starved it. The draws ride the battle RNG, so every cued defender's
    /// downstream decisions shift the whole stream. The change is intended (the measured
    /// BVR Pk fix — the defender's response was unrealistically clean and perfect) and
    /// deterministic (same seed => same draws => same battle; the determinism canary
    /// below still passes) — so the new golden is the correct pin.</para>
    /// <para>Re-pinned 2026-12-19 for lever 3 (the seeker-lock efficiency model —
    /// decision point 9). The uniform <c>BeamAuthorityFloor</c> residual is replaced by
    /// the seeker's own lock problem: <see cref="Weapons.SeekerLock"/> reads the true
    /// engagement geometry at the terminal-seeker step and scales the PN gain + the F2
    /// lead bias by the lock efficiency — a radar seeker's Doppler notch collapses the
    /// lock to zero on a held break (the notch defeats the missile), an IR seeker is
    /// notch-resistant and floors at 0.85. The lock model is pure arithmetic and
    /// consumes <b>no RNG</b> — the entire move is the changed missile fly-outs (the
    /// notched aspects' terminal commands starve, the closing aspects' hold lock
    /// unchanged), so every trajectory the changed missiles touch shifts downstream. The
    /// change is intended (the measured realized-Pk realism fix: the notch mechanism,
    /// not a uniform stand-in) and deterministic (the determinism canary below still
    /// passes) — so the new golden is the correct pin.</para>
    /// </summary>
    private const string ModernBattleGolden = "b6824b9bb5bdfff7475878300bd3d06e905d4f19ee0fe505433c64df969b5ccd";

    [Fact]
    [Trait("Category", "Slow")]
    public void ModernBattle_Hashes_To_The_Golden()
    {
        var actual = BattleFingerprint.Of(RunCanonical());
        Assert.Equal(ModernBattleGolden, actual);
    }

    /// <summary>
    /// The fingerprint is a function of the seed: two same-seed runs are identical, a
    /// different seed diverges. (This is the within-platform half of determinism; the
    /// golden above is the cross-platform half.)
    /// </summary>
    [Fact]
    public void Fingerprint_Is_Deterministic_For_A_Fixed_Seed_And_Differs_Across_Seeds()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        var a = BattleFingerprint.Of(RunSeeded(roster, 1234));
        var b = BattleFingerprint.Of(RunSeeded(roster, 1234));
        var c = BattleFingerprint.Of(RunSeeded(roster, 4321));

        Assert.Equal(a, b); // same seed => identical fingerprint
        Assert.NotEqual(a, c); // different seed => a different battle
    }

    private static BattleSimulation RunSeeded(IReadOnlyDictionary<string, AircraftModel> roster, int seed)
    {
        var sim = Scenarios.ModernBattle(roster, seed).WithMissileCatalog(TestData.MissileCatalog()).Build();
        for (var i = 0; i < 2_000 && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }
}
