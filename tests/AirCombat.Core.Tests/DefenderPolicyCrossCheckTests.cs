using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.AI;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;
using AirCombat.Core.Vectors;
using Xunit.Abstractions;

namespace AirCombat.Core.Tests;

/// <summary>
/// B1 measurement-first: the gate-vs-live defender cross-check. The no-escape gate
/// (<see cref="MissileKinematics"/>'s two-body model) re-implements the defender evasion
/// *policy* the live <see cref="BfmController"/> flies - the phase schedule (notch or break
/// to the beam, then the cold turn away; the F-pole extension when the defender cannot
/// out-turn), the phase timing (the Break/Notch safety caps), the climb rules (level notch,
/// +/-80 break around 3 km, -150 extension, the combat-altitude floor), and the direction
/// rules (beam vs cold-away) - and the sync is enforced by comments only (T4.3(d) had to
/// update both sides by hand). Drift is silent and invalidates the gate, and with it the
/// validation harness.
///
/// <para><b>The measurement.</b> A geometry sweep (missile x aspect x range) runs both
/// sides on the same launch state: the live side is a real battle - the launcher pinned
/// straight, the defender free to run its own DoEvade policy (no countermeasures, so the
/// shot is not decoyed; no weapons on either side, so nothing else flies) - and the gate
/// side is the traced two-body <see cref="MissileIntercept.Intercept"/> on the same
/// geometry. The test pins the measured agreement: the verdict pattern (does the gate's
/// intercept prediction match how the live shot actually resolved), the defender's
/// maneuver sequence (what the live policy flies), and the defender trajectory divergence
/// (the two defender models' positions/speeds over time).</para>
///
/// <para><b>The divergences are the documented coarseness, measured.</b> The gate assumes
/// the defender evades from launch (the live MAW only warns inside 7 km -
/// <see cref="BattleSimulation.IncomingMissileOn"/>), flies the true-state defender (the
/// live pilot has noisy estimates), uses a representative airframe (the launcher does not
/// know the target's), and integrates two-body against the full flight model. This test
/// baselines all of it: the B1 policy extraction must leave every pinned number unchanged
/// (and the golden byte-identical), or the policy drifted - re-pin like the golden, with
/// the rationale, only on a deliberate model change.</para>
/// </summary>
public class DefenderPolicyCrossCheckTests
{
    private const double Tick = 0.1;

    /// <summary>The canary seed (the cross-check inherits the canary battle's seed).</summary>
    private const int Seed = 1003;

    private const double Altitude = 6_000;
    private const double Speed = 250.0;

    /// <summary>
    /// The formation origin: 50 km inside the battle-area corner. The corner itself (0,0)
    /// is a trap - a missile that drifts a hair west/south of it trips the left-area check
    /// (<c>X &lt; 0 || Y &lt; 0</c>) before its fly-out means anything (the beam geometries
    /// died that way in the first measurement: the launcher sat on the corner, the missile
    /// flew ballistically along the X=0 edge, and a -0.0 transient ended the shot at 1.4 s).
    /// </summary>
    private static readonly Vec3 Origin = new(50_000, 50_000, Altitude);

    /// <summary>
    /// The tick cap (360 s): the live fly-out gets at least the gate model's own time
    /// budget (<see cref="MissileKinematics"/>'s <c>MaxTimeOfFlight</c> is 300 s), so a
    /// shot that is still flying at the cap is a model divergence, not a measurement
    /// artifact. Measured: the longest is the AIM-120D beam 25 km chase (282 s - the PN
    /// law cannot convert a 90° beam aspect, the missile overshoots, spirals, and ends
    /// <see cref="ShotOutcome.OutOfEnergy"/>). A shot that does not resolve inside the cap
    /// is a finding, not a pass.
    /// </summary>
    private const int MaxTicks = 3600;

    private readonly ITestOutputHelper _output;

    public DefenderPolicyCrossCheckTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// The pinned baseline - the measured summary lines (re-pin only deliberately, like
    /// the golden: the B1 policy extraction must leave every line identical; a change here
    /// is a behavior change in the gate or the live policy and needs the rationale).
    /// Re-pinned 2026-12-09 for C1 (the weapons-expended RTB): the unarmed defender now
    /// flies home while evading, which moves the live fly-out details - the AIM-120D
    /// head-on Kill/Hit resolves become Misses (the RTB-bound defender's evasion geometry),
    /// the AIM-120D tail 25 km ends <see cref="ShotOutcome.TerrainImpact"/> instead of
    /// OutOfEnergy, and the beam rows lose their evasions (the RTB home leg keeps the
    /// missile outside the 7 km MAW band, so the live pilot never breaks and the missile
    /// ends OutOfEnergy on its own energy budget). The verdict the test exists to guard is
    /// unchanged: agreement 8/12, the same three conservative head-on shots (AIM-120D
    /// head-on 25 km, AIM-9X head-on 10/25 km - the gate would refuse shots the fly-out
    /// reaches; the AIM-9X head-on 10 km Miss is a *reached* shot whose Pk roll failed -
    /// safe for the fire gate) and the same one optimistic beam chase (the AIM-120D beam
    /// 10 km, where the PN law cannot convert a 90° aspect and the missile ends
    /// OutOfEnergy). The divergence maxima are the two defender models' coarseness: the
    /// gate evades from launch (the live MAW only warns inside 7 km) with a representative
    /// airframe's break/notch/extension profile, the live pilot flies its own full
    /// maneuver set (lag rolls, yo-yos, spirals, splits, scissors) on the real flight
    /// model.
    /// Re-pinned again 2026-12-10 for C7 (radar track quality): the scan ripple rides the
    /// reported fire-control quality, and under the jamming-coasted tracks of the two beam
    /// 25 km geometries the data link's best-quality merge flips between the relayed
    /// (rippled-history) self-copy and the own coasted estimate - moving just those two
    /// divergence maxima ~5% (AIM-120D 51 231 -> 48 203 m, AIM-9X 18 681 -> 17 887 m).
    /// Every gate verdict, live outcome, reached flag, and maneuver count is unchanged:
    /// the agreement above (8/12) holds.
    /// Re-pinned 2026-12-12 for G1 (aspect RCS): the two fielded airframes - the F-16
    /// launcher and the MiG-29 defender - now declare aspect anchors (the conventional-jet
    /// model: front 0.5x, side 1.5x, rear 0.8x the scalar), so the battle's detection/track
    /// picture is aspect-dependent. The beam geometry presents the defender's largest lobe
    /// (its side), and the beam 25 km rows are the known-sensitive case (C7 above: the
    /// jamming-coasted tracks whose data-link merge flips) - so just those two divergence
    /// maxima drift ~0.5% (AIM-120D 48 203 -> 47 980 m, AIM-9X 17 887 -> 17 970 m). Every
    /// gate verdict, live outcome, reached flag, and maneuver count is unchanged: the
    /// agreement (8/12) holds.
    /// Re-pinned 2026-12-12 for G3 (mass as state): the burn now sheds mass as fuel goes
    /// and TSFC re-times it, so the live fly-out details move. One row changes shape: the
    /// AIM-120D tail 25 km defender runs one maneuver fewer (n 7 -> 6) with a wider traced
    /// divergence (23 201 -> 32 842 m) - the lighter, re-fuelled defender's evasion sequence
    /// drifts off the gate's traced profile. The remaining rows' divergence maxima drift
    /// &lt;= ~1% (AIM-120D beam 25 km 47 980 -> 47 917 m; the AIM-9X rows +/-tens of metres).
    /// Every gate verdict, live outcome, reached flag, and the agreement count are
    /// unchanged: 8/12, the same three conservative head-on shots and the same one
    /// optimistic beam chase.
    /// Re-pinned 2026-12-12 for F1 (the seeker gimbal): the seeker now has a field of
    /// regard - a cone around the missile's axis it can only track within - and an
    /// <b>overshooting</b> missile (one that has flown past the target at close range,
    /// the target now behind its axis) loses lock and falls through to the guidance
    /// fallbacks. The AIM-120D tail 25 km row is the geometry that moves: the missile
    /// passes behind the hard-turning defender at t~28 s (the first gimbal-blind tick
    /// logs 55 m at 180°; the 25 m fuze radius never fires - a miss on both models, as
    /// the gate's no-escape call says). The old fly-out re-homed on the target from
    /// behind and eventually struck the terrain (the C1-era outcome); the gimbal-blind
    /// seeker instead falls back on the launcher's midcourse datalink picture (the
    /// pinned F-16 still holds the target), flies that solution, and decays before it
    /// re-acquires - <see cref="ShotOutcome.OutOfEnergy"/>, the pre-C1 outcome via a
    /// different mechanism. The defender's MAW reaction timing moves with the changed
    /// approach (n 6 -> 7) and the traced divergence widens (32 842 -> 45 623 m). Every
    /// gate verdict, reached flag, and the agreement count are unchanged: 8/12 - both
    /// outcomes are misses, so the gate's conservatism on this geometry stands.
    /// The two AIM-120D beam rows also drift &lt;= ~1% (35 445 -> 35 749 m; 47 917 -> 47 889 m):
    /// a beam shot starts ~90° off the launch axis - outside the 60° cone - so the fly-out
    /// now begins on the midcourse datalink solution (the real ARH seeker cannot see
    /// 90° abeam either) and turns into the cone before the seeker takes over. The gate
    /// trace is unchanged for a radar-guided type, so the drift is entirely the live
    /// fly-out; verdicts, shapes, and the agreement count are untouched.
    /// Re-pinned 2026-12-12 for F2 (endgame guidance completion): the PN law's starved-weighted
    /// lead bias + energy-aware turn budget reshapes every fly-out that crosses the beam (the
    /// overshoot recovery, the notch fall-through, the terminal lead-pursuit blend). The
    /// closing-aspect law stays bit-identical, so the four head-on rows are untouched - but
    /// every fly-out that crosses the beam flies differently (the lead bias activates exactly
    /// where the closing starves: the beam and tail rows' starved phases). The two AIM-9X tail
    /// rows change outcome <i>label</i>: the energy-budgeted missile now ends
    /// <see cref="ShotOutcome.OutOfEnergy"/> (it holds speed through the commitment and decays
    /// on the coast) instead of <see cref="ShotOutcome.Expired"/> (the old starved grind bled it
    /// out on the timer) - one fewer maneuver each (n 39->38, 8->7), the traced divergence moving
    /// both ways (AIM-9X tail 10 km 19 349 -> 34 197 m; tail 25 km 26 740 -> 14 813 m) as the live
    /// defender's evasion drifts off the gate's traced profile. Both stay non-<c>reached</c>
    /// (gate=no-escape). The AIM-120D tail 25 km and beam 25 km divergence maxima move the same
    /// way (45 623 -> 20 956 m; 47 889 -> 23 354 m). Every gate verdict, reached flag, and the
    /// agreement count are unchanged: 8/12 - the same three conservative head-on shots and the
    /// same one optimistic beam chase. The AIM-120D beam 10 km row - the optimistic chase the
    /// abort clause names - keeps its PIN line byte-identical (the defender never evades on that
    /// geometry, so the divergence is defender-vs-defender and the budget does not touch it); only
    /// its resolve time moves (41 -> 142 s: the missile survives the motor phase at full speed and
    /// decays on the coast instead of bleeding out mid-commitment), and the gate's "intercept"
    /// call on it stays the model's honest optimism against a fly-out that now flies longer.
    /// Re-pinned 2026-12-15 for P1 (the track-filter retune): the live fly-outs and the defender's
    /// reactions ride the retuned sensor tracks (motion-dominated estimates instead of the
    /// noise-dominated ones), so the live side moves on seven rows - the terminal Pk rolls flip
    /// four of them (AIM-120D head-on 25 km Miss -> Kill, tail 10 km Kill -> Miss; the two AIM-9X
    /// head-on shots Miss -> Hit - all four were already <c>reached</c> shots), the AIM-9X tail
    /// 10 km ends <see cref="ShotOutcome.Expired"/> again (the F2-era label flip reverses; n=38 and
    /// the first maneuver unchanged), the AIM-9X tail 25 km's evasion sequence reshapes (n 7 -> 22,
    /// first DefensiveSpiral -> LowYoYo; still OutOfEnergy, still unreached), and the AIM-120D tail
    /// 25 km now <i>reaches</i> (Miss - the fuze fires, the Pk roll fails; the defender's sequence
    /// runs n 7 -> 5 from a LagDisplacementRoll instead of n 7 from a Notch). Every <b>gate
    /// verdict</b> is unchanged - the gate reads true state, not tracks, so its intercept calls
    /// (the same three rows) cannot move; the agreement count moves 8/12 -> 7/12 because that
    /// tail 25 km row joins the conservative side (the gate would refuse a shot the fly-out
    /// reaches). The three conservative head-on shots and the one optimistic beam chase stand. The
    /// AIM-120D beam 25 km divergence maxima also more than doubles (23 354 -> 48 267 m): the
    /// retuned midcourse picture stretches the fly-out's timing, and the divergence window
    /// (clamped to the resolve time) now reaches a later, wider probe age - the defender still
    /// never evades (n=0, verdict shape unchanged).
    /// Re-pinned 2026-12-15 for P2 (the pilot control shaping): the live side's steering now rides
    /// the <c>PilotControlShaper</c> - the weapons-dry defender's RTB home leg navigates under the
    /// nav-channel law (deadband, 1.2 gain, derivative damping, slew cap, power latch) and the
    /// hard-break fallback rides the evade channel (2.0 gain, the same laws) - so the live fly-outs
    /// move on nine of the twelve rows (every divergence maximum drifts; six rows change shape). The
    /// outcome changes: AIM-120D head-on 25 km Kill -> Miss (the terminal Pk roll flips back; still
    /// reached); AIM-9X head-on 10 km Hit -> Miss (the Pk roll flips; still reached, n 1 -> 2);
    /// AIM-9X head-on 25 km Hit -> <see cref="ShotOutcome.OutOfEnergy"/> (the shaped home leg shifts
    /// the geometry at MAW onset - the defender now runs the long evasion sequence, n 1 -> 22 - and
    /// the missile decays before it arrives; no longer reached); AIM-120D tail 25 km Miss ->
    /// <see cref="ShotOutcome.TerrainImpact"/> (the defender notches - first LagDisplacementRoll n=5
    /// becomes first Notch n=6 - and the missile flies past into the terrain; no longer reached);
    /// AIM-9X tail 10 km Expired -> OutOfEnergy (the F2-era label oscillation reverses once more;
    /// n=38 unchanged); AIM-9X tail 25 km reshapes again (first LowYoYo n=22 becomes first
    /// DefensiveSpiral n=7). Every <b>gate verdict</b> is unchanged - the gate reads true state, not
    /// the tracks or the shaping, so its intercept calls (the same three rows) cannot move - and the
    /// agreement count moves 7/12 -> 9/12: two rows rejoin the agreeing side (the tail 25 km
    /// TerrainImpact/unreached agrees with no-escape; the 9X head-on 25 km OutOfEnergy/unreached
    /// agrees with no-escape). The conservative set shrinks to the two shots (AIM-120D head-on 25 km,
    /// AIM-9X head-on 10 km - the gate would refuse shots the fly-out reaches; safe for the fire
    /// gate) and the one optimistic beam chase (AIM-120D beam 10 km, the documented PN-law 90°
    /// conversion failure) stands.
    /// Re-pinned 2026-12-15 for P3 (pilot smoothing - the setpoint stabilization): the intercept
    /// solution now rides a per-pilot first-order low-pass (<see cref="Tuning.Pilot.InterceptTau"/>,
    /// 0.75 s - the point and the closing speed each close dt/(τ+dt) of the innovation per tick;
    /// the first call and every target switch seed the raw solution). The weapons-dry defender's
    /// fly-out flies under the same pilot law - its repositioning and home-leg navigation chase
    /// the filtered setpoint - so every fly-out moves (all twelve divergence maxima drift; the
    /// maneuver shapes reshape on every row that evades - AIM-9X tail 10 km's first maneuver even
    /// changes kind, LagDisplacementRoll n=38 -> DefensiveSpiral n=36). Four outcomes change:
    /// AIM-120D tail 10 km Miss -> Hit (the terminal Pk roll flips; still reached, still
    /// intercept/agree); AIM-120D head-on 25 km Miss -> <see cref="ShotOutcome.OutOfEnergy"/>
    /// (the settled chase shifts the geometry at MAW onset - no longer reached, n 1 -> 5; rejoins
    /// the agreeing side); AIM-120D tail 25 km TerrainImpact -> Miss (the notch leg's home
    /// navigation settles - reached again, n 6 -> 1; leaves the agreeing side); AIM-9X head-on
    /// 25 km OutOfEnergy -> Miss (the shaped home leg arrives - reached, n 22 -> 2; leaves the
    /// agreeing side).
    /// Every <b>gate verdict</b> is unchanged - the gate reads the launch geometry, not the tracks -
    /// and the agreement count moves 9/12 -> 8/12: two rows leave the agreeing side (the two shots
    /// the gate refuses but the fly-out now reaches - the conservative set grows to three: AIM-120D
    /// tail 25 km, AIM-9X head-on 10 km, AIM-9X head-on 25 km) and one rejoins it (AIM-120D head-on
    /// 25 km OutOfEnergy/unreached agrees with no-escape). The one optimistic beam chase (AIM-120D
    /// beam 10 km, the documented PN-law 90° conversion failure) stands.
    /// Re-pinned 2026-12-15 - the re-pin P6 (pilot smoothing - G-aware flight) owed: the P6 commit
    /// re-pinned the golden and the meter ceilings but not this baseline, so the fast suite has been
    /// red since P6 landed. P6's sustained-turn maneuver gating (the scissors family + the 180-degree
    /// reposition family declined while G-exposure is elevated) and the G-LOC moderation reshape the
    /// weapons-dry defender's evasion: ten of the twelve divergence maxima drift and the hard-pull
    /// rows' evasion sequences reshape - AIM-9X head-on 25 km's first maneuver leaves the gated
    /// DefensiveSpiral (n=2) for LowYoYo (n 2 -> 15) and the shot now decays OutOfEnergy/unreached
    /// instead of Miss/reached; AIM-9X tail 10 km's first leaves DefensiveSpiral (n=36) for
    /// LagDisplacementRoll (n 36 -> 38); AIM-9X tail 25 km stays on DefensiveSpiral but runs longer
    /// (n 18 -> 28); AIM-120D tail 10 km's terminal result flips Hit -> Miss (still reached, still
    /// intercept/agree); AIM-120D tail 25 km's notch leg runs one maneuver longer (n 1 -> 2, still
    /// reached). The two short-range single-maneuver rows are byte-identical (AIM-120D head-on 10 km,
    /// AIM-9X head-on 10 km). Every <b>gate verdict</b> is unchanged - the gate reads the launch
    /// geometry, not the maneuvers - and the agreement count moves 8/12 -> 9/12: AIM-9X head-on 25 km
    /// rejoins the agreeing side (the gate's no-escape now matches the fly-out's OutOfEnergy/
    /// unreached). The conservative set (the gate would refuse shots the fly-out reaches) shrinks from
    /// three to two (AIM-120D tail 25 km, AIM-9X head-on 10 km - AIM-9X head-on 25 km leaves it); the
    /// one optimistic beam chase (AIM-120D beam 10 km, the documented PN-law 90° conversion failure)
    /// stands.
    /// Re-pinned 2026-12-15 for F2/F3 (evasion realism): the F-pole selector's F2 fix (a fast
    /// jet that cannot out-turn the missile flies Break - the geometric exit - instead of the
    /// 1.1 s LowYoYo/UnloadedExtension stub that ends on its first check) and the pilot-level
    /// flap guard (a maneuver ending within 1.5× its minimum hold records a stub; BeginManeuver
    /// refuses a same-kind restart for Tuning.Pilot.FlapCooldownSeconds = 3.0 s) reshape the
    /// weapons-dry defender's evasion. Nine of the twelve rows are byte-identical. AIM-9X
    /// head-on 25 km's first maneuver leaves the stub's LowYoYo (n=15) for Break (n=12) - the
    /// F-pole fix - and its divergence maxima move (posGap 14361 -> 12572m, vΔ 76 -> 127m/s,
    /// zΔ unchanged); AIM-9X tail 10 km keeps LagDisplacementRoll but the flap guard cuts the
    /// maneuver count (n 38 -> 21) and the maxima drift (posGap 20797 -> 24565m, vΔ 114 -> 92m/s,
    /// zΔ 739 -> 817m); AIM-9X tail 25 km keeps DefensiveSpiral and its maxima byte-identical,
    /// the count halved (n 28 -> 15). Every <b>gate verdict</b> is unchanged - the gate reads the
    /// launch geometry, not the maneuvers - and the agreement count holds at 9/12; the
    /// conservative set (AIM-120D tail 25 km, AIM-9X head-on 10 km) and the one optimistic beam
    /// chase (AIM-120D beam 10 km) stand.
    /// Re-pinned 2026-12-16 for the seeker acquisition-transient fix (the seeded midcourse
    /// handoff + the two-point cold velocity initialization + the first-fix steer hold): the
    /// cold track's zero-velocity first fix - which the PN law's gain amplified into a large
    /// wrong-way command at close range - is gone, so the fly-outs that used to slam and bleed
    /// out now track cleanly. Four of the twelve rows move. <b>AIM-120D head-on 25 km
    /// OutOfEnergy/unreached -> Miss/reached</b> - the fidelity win the fix exists for: the
    /// long-range head-on shot no longer bleeds out on the acquisition transient (the old
    /// fly-out diverged 39,862 m from its traced defender and ran dry; the new one closes to
    /// 6,336 m and fuzes), n 5 -> 1 - and the row leaves the agreeing side (the gate's
    /// no-escape now mismatches the reached fly-out). AIM-120D tail 25 km drifts 1 m (posGap
    /// 7782 -> 7783m). AIM-9X head-on 25 km's Break runs one maneuver longer (n 12 -> 13).
    /// AIM-9X tail 10 km's maxima drift (posGap 24565 -> 29205m, vΔ 92 -> 97m/s). The other
    /// eight rows are byte-identical. Every <b>gate verdict</b> is unchanged - the gate reads
    /// the launch geometry, not the tracks - and the agreement count moves 9/12 -> 8/12: one
    /// row leaves the agreeing side (AIM-120D head-on 25 km), none rejoins. The conservative
    /// set (the gate would refuse shots the fly-out reaches) grows to three (AIM-120D head-on
    /// 25 km, AIM-120D tail 25 km, AIM-9X head-on 10 km); the one optimistic beam chase
    /// (AIM-120D beam 10 km, the documented PN-law 90° conversion failure) stands.
    /// Re-pinned 2026-12-16 for the G-LOC fix (in-flight G moderation: the BFM maneuver's
    /// turn command now rides the shaper's G-tolerance cap - <c>CapManeuverTurn</c> - so a
    /// maneuver eases off as the exposure clock fills instead of running the 13 g
    /// instantaneous ceiling to a blackout). The defender's evasions now fly inside its own
    /// G tolerance, which reshapes the fly-outs. Six of the twelve rows move.
    /// <b>AIM-120D tail 25 km Miss -> Kill</b> - the fidelity win the fix exists for: the
    /// tail-chase defender that used to shake the shot with an uncapped break (riding the
    /// 13 g ceiling into a blackout) now eases its Notch inside tolerance, bleeds out less,
    /// and is killed; n 2 -> 1. AIM-120D head-on 10 / 25 km and AIM-9X head-on 25 km / tail
    /// 10 km drift in maneuver count and divergence maxima (the G cap reshapes each evasive
    /// track); AIM-9X tail 25 km keeps byte-identical maxima but its count drops (n 15 ->
    /// 14). The other six rows are byte-identical. Every <b>gate verdict</b> is unchanged -
    /// the gate reads the launch geometry, not the maneuvers - and no row changes side: the
    /// moved rows' <c>reached</c> flags are untouched (tail 25 km is a Kill now but still
    /// reached), so the agreement count holds at 8/12. The conservative set is unchanged at
    /// three (AIM-120D head-on 25 km, AIM-120D tail 25 km - now a Kill, still reached -,
    /// AIM-9X head-on 10 km); the one optimistic beam chase (AIM-120D beam 10 km, the
    /// documented PN-law 90° conversion failure) stands.
    /// Re-pinned 2026-12-17 for the wag fix (the continuous deadband on the effective error
    /// + the geometric closing speed + the second-stage intercept-velocity low-pass seeded
    /// at zero): the weapons-dry defender's navigation and evade commands now fly the
    /// smoothed laws, so the live fly-outs move. Six rows change shape/outcome:
    /// AIM-120D tail 25 km Kill -> Miss (the smoothed evasion reshapes the shot: maxima 7935->6819 m, vΔ 130->168 m/s);
    /// AIM-9X head-on 10 km Miss -> Hit and head-on 25 km OutOfEnergy -> Kill (the smoothed
    /// evasions let the fuzes fire); AIM-9X tail 10/25 km drift in count (n 20->15, 14->10)
    /// with new maxima; the AIM-120D beam 10 km maxima widen (33064->39172 m). Every gate
    /// verdict is unchanged - the gate reads the launch geometry, not the tracks - and the
    /// agreement count moves 8/12 -> 7/12: the AIM-120D tail 25 km row rejoins the
    /// conservative side (the gate refuses a shot the fly-out reaches); the two AIM-9X
    /// head-on rows stay reached (so their no-escape mismatch stands). The conservative set
    /// grows back to three (AIM-120D tail 25 km, AIM-9X head-on 10 km, AIM-9X head-on 25 km)
    /// plus the one optimistic beam chase (AIM-120D beam 10 km). Re-derived from this run's
    /// measured output (never hand-edited).
    /// Re-pinned 2026-12-18 for N5 (the imperfect defender: the seeker-active MAW gate +
    /// the break scatter). <b>The two AIM-120D head-on rows flip Miss -> Hit / Kill</b> -
    /// the unit's intended effect, measured at the merge geometries: the warned defender
    /// used to fly a textbook-perfect break (a full-authority notch held at the exact
    /// beam, 8 g, sustained), which starved the missile's PN guidance (the zero-closing
    /// beam aspect collapses its authority to the <c>BeamAuthorityFloor</c> residual) so
    /// it expired or missed close; the N5 scatter (skill 0.55 -> a commit latency up to
    /// 0.68 s + a reference error up to ~6.8 deg) makes the break imperfect - the flown
    /// aspect rides off the true line of sight, the residual closing speed keeps the PN
    /// law working, and the fuzes land. The <b>AIM-9X rows re-roll</b> on the shifted
    /// stream (the cue-time scatter draw) and the new two-phase profile: head-on 25 km
    /// Kill -> OutOfEnergy (the IR missile now expires against the reshaped evasion);
    /// tail 10 km's profile shifts (LagDisplacementRoll n=15 -> Break n=23, posGap
    /// 7719 -> 22902 m - the commit phase's hard-break fallback evolves the picture
    /// differently before the committed maneuver takes over); tail 25 km keeps the
    /// DefensiveSpiral but its count drops (n 10 -> 6). The AIM-120D tail rows drift in
    /// their divergence maxima (same outcomes). The four beam rows are <b>byte-identical</b>
    /// - the defender never evades there (no cue, no draw, the stream intact). Every
    /// <b>gate verdict</b> is unchanged - the gate reads the launch geometry, not the
    /// tracks. The agreement count moves 7/12 -> 8/12: the AIM-9X head-on 25 km row
    /// rejoins the agreeing side (no-escape vs. the now-unreached fly-out); the
    /// conservative rows (the gate would refuse a shot the fly-out reaches) are AIM-120D
    /// head-on 25 km (a Kill now, still reached), AIM-120D tail 25 km, and AIM-9X
    /// head-on 10 km; the one optimistic beam chase (AIM-120D beam 10 km, the documented
    /// PN-law 90 deg conversion failure) stands. Re-derived from this run's measured
    /// output (never hand-edited).
    /// Re-pinned 2026-12-19 for lever 3 (the seeker-lock model: the radar seeker's hard
    /// Doppler notch + the IR seeker's notch-resistant floor replace the uniform
    /// <c>BeamAuthorityFloor</c> residual as the mechanism that starves a notched seeker -
    /// decision point 9). <b>No outcome flips anywhere</b> - the agreement count holds at
    /// 8/12 and every gate verdict is unchanged (the gate reads the launch geometry, not
    /// the tracks). The six AIM-120D rows are byte-identical: the head-on/tail geometries
    /// close at hundreds of m/s - the range rate stays above the notch closing, the lock
    /// holds, the guidance is untouched (the T4.3(a) closing wins ride) - and the beam
    /// rows were already OutOfEnergy/unreached with the defender never evading there (the
    /// divergence measures the defender's track, which the lock model does not touch).
    /// The three AIM-9X rows drift: head-on 25 km's posGap widens 17335 -> 17365 m;
    /// tail 10 km sheds one maneuver (n 23 -> 22) with the maxima drifting (posGap 22902
    /// -> 23709 m, vΔ 99 -> 100 m/s); tail 25 km's posGap drifts 16153 -> 16155 m. The
    /// IR seeker's lock floor (0.85 at the beam) sits slightly below the old uniform
    /// residual, so the IR missile flies marginally differently when the defender's
    /// evasion swings the aspect toward the beam - the close interactions reshape
    /// (the defender's cue timing shifts against the slightly-changed fly-out; the lock
    /// model consumes no RNG, so the draw stream is intact). The conservative rows (the
    /// gate would refuse a shot the fly-out reaches) are unchanged: AIM-120D head-on 25
    /// km (a Kill, still reached), AIM-120D tail 25 km, AIM-9X head-on 10 km; the one
    /// optimistic beam chase (AIM-120D beam 10 km, the documented PN-law 90 deg conversion
    /// failure) stands. Re-derived from this run's measured output (never hand-edited).
    /// </summary>
    private static readonly string[] ExpectedBaseline =
    [
        "AIM-120D head-on 10km gate=intercept live=Hit reached=True first=Notch n=1 max=(1778m,21m/s,1m)",
        "AIM-120D head-on 25km gate=no-escape live=Kill reached=True first=Notch n=1 max=(6673m,16m/s,723m)",
        "AIM-120D tail 10km gate=intercept live=Miss reached=True first=LagDisplacementRoll n=2 max=(3088m,26m/s,67m)",
        "AIM-120D tail 25km gate=no-escape live=Miss reached=True first=Notch n=1 max=(6819m,167m/s,1103m)",
        "AIM-120D beam 10km gate=intercept live=OutOfEnergy reached=False first=none n=0 max=(39172m,74m/s,1056m)",
        "AIM-120D beam 25km gate=no-escape live=OutOfEnergy reached=False first=none n=0 max=(47717m,111m/s,1158m)",
        "AIM-9X head-on 10km gate=no-escape live=Hit reached=True first=DefensiveSpiral n=1 max=(3691m,39m/s,491m)",
        "AIM-9X head-on 25km gate=no-escape live=OutOfEnergy reached=False first=Break n=10 max=(17365m,38m/s,1161m)",
        "AIM-9X tail 10km gate=no-escape live=OutOfEnergy reached=False first=Break n=22 max=(23709m,100m/s,756m)",
        "AIM-9X tail 25km gate=no-escape live=OutOfEnergy reached=False first=DefensiveSpiral n=6 max=(16155m,122m/s,1122m)",
        "AIM-9X beam 10km gate=no-escape live=OutOfEnergy reached=False first=none n=0 max=(19007m,51m/s,1090m)",
        "AIM-9X beam 25km gate=no-escape live=OutOfEnergy reached=False first=none n=0 max=(18331m,104m/s,1222m)",
    ];

    private sealed record Telemetry(double Time, Vec3 Pos, double Speed);

    private sealed record GeometryResult(
        string Weapon,
        string Aspect,
        double RangeM,
        bool GateSaysIntercept,
        string LiveOutcome,
        bool Reached,
        double ResolveTime,
        IReadOnlyList<(ManeuverKind Kind, double StartT)> Maneuvers,
        IReadOnlyList<(double Age, double PosGap, double SpeedDelta, double AltDelta)> Divergence,
        double MaxPosGap,
        double MaxSpeedDelta,
        double MaxAltDelta);

    [Fact]
    public void GateVsLive_DefenderPolicyAgreement_Baseline()
    {
        var results = new List<GeometryResult>();
        foreach (var weapon in new[] { "AIM-120D", "AIM-9X" })
        foreach (var aspect in new[] { "head-on", "tail", "beam" })
        foreach (var range in new[] { 10_000, 25_000 })
            results.Add(RunGeometry(weapon, aspect, range));

        _output.WriteLine("");
        _output.WriteLine("=== the gate-vs-live defender cross-check (12 geometries) ===");
        _output.WriteLine("gate = the two-body Intercept prediction on the launch geometry;");
        _output.WriteLine("live = how the real fly-out resolved (reached = Hit/Kill/Miss — the fuze fired);");
        _output.WriteLine("divergence = the gate's traced defender vs the live defender at the probe ages.");
        _output.WriteLine("");
        foreach (var r in results)
        {
            _output.WriteLine(
                $"{r.Weapon,-9} {r.Aspect,-8} {r.RangeM / 1000,2} km: gate={(r.GateSaysIntercept ? "intercept" : "no-escape  ")} " +
                $"live={r.LiveOutcome,-14} ({r.ResolveTime,5:0.0}s) reached={r.Reached,-5} agree={(r.GateSaysIntercept == r.Reached ? "YES" : "NO ")}");
            _output.WriteLine($"    maneuvers: {(r.Maneuvers.Count == 0 ? "(none — the defender never evaded)" : string.Join(", ", r.Maneuvers.Select(m => $"{m.Kind}@{m.StartT:0.0}s")))}");
            _output.WriteLine("    divergence: " + (r.Divergence.Count == 0
                ? "(no probe ages inside the resolve time)"
                : string.Join("   ", r.Divergence.Select(d => $"t={d.Age,4:0}s gap={d.PosGap,7:0}m vΔ={d.SpeedDelta,4:0}m/s zΔ={d.AltDelta,4:0}m"))));
            _output.WriteLine($"    maxima: posGap={r.MaxPosGap,7:0}m speedΔ={r.MaxSpeedDelta,4:0}m/s altΔ={r.MaxAltDelta,4:0}m");
            _output.WriteLine("");
        }

        // Every shot resolves inside the cap - an unresolved shot is a finding.
        Assert.All(results, r => Assert.True(r.ResolveTime > 0,
            $"{r.Weapon} {r.Aspect} {r.RangeM / 1000} km: the shot did not resolve inside {MaxTicks * Tick:0} s"));

        // --- the pinned baseline (measured 2026-12-09 - re-pin only on a deliberate model
        // change, like the golden: the B1 policy extraction must leave every line identical) ---
        var agreeCount = results.Count(r => r.GateSaysIntercept == r.Reached);
        var gateSaysCount = results.Count(r => r.GateSaysIntercept);
        _output.WriteLine($"=== aggregate: verdict agreement {agreeCount}/12 (gate says intercept on {gateSaysCount}/12) ===");
        var summary = results.Select(r =>
            $"{r.Weapon} {r.Aspect} {r.RangeM / 1000:0}km gate={(r.GateSaysIntercept ? "intercept" : "no-escape")} " +
            $"live={r.LiveOutcome} reached={r.Reached} first={(r.Maneuvers.Count == 0 ? "none" : r.Maneuvers[0].Kind.ToString())} " +
            $"n={r.Maneuvers.Count} max=({r.MaxPosGap:0}m,{r.MaxSpeedDelta:0}m/s,{r.MaxAltDelta:0}m)").ToArray();
        foreach (var line in summary)
            _output.WriteLine("PIN  " + line);
        Assert.Equal(ExpectedBaseline, summary);
    }

    // --- the harness -------------------------------------------------------------------

    private GeometryResult RunGeometry(string weapon, string aspect, double rangeM)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var f16 = roster["F-16 Fighting Falcon"];
        var mig = roster["MiG-29 Fulcrum"];
        var type = catalog.Find(weapon) ?? throw new InvalidOperationException($"{weapon} not in the catalog");

        // The launcher: 50 km inside the area corner, flying north (heading 0).
        var blueStart = Origin;
        const double blueHeading = 0.0;
        // The defender's placement sets the aspect (its heading relative to the launcher->
        // defender line of sight): head-on faces the launcher, tail flees it, beam crosses
        // perpendicular to the line of sight.
        var (redStart, redHeading) = aspect switch
        {
            "head-on" => (Origin + new Vec3(0, rangeM, 0), Math.PI),
            "tail" => (Origin + new Vec3(0, rangeM, 0), 0.0),
            "beam" => (Origin + new Vec3(rangeM, 0, 0), 0.0), // LOS due east; heading north = crossing
            _ => throw new ArgumentOutOfRangeException(nameof(aspect)),
        };

        var scenario = new Scenario
        {
            Name = $"crosscheck-{weapon}-{aspect}-{rangeM / 1000:0}km",
            Era = Era.Modern,
            Weather = Weather.Clear(),
            Seed = Seed,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Blue", Faction = Faction.Blue, Model = f16,
                    Start = blueStart,
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = blueStart + Vec3.FromHeading(blueHeading) * 100_000 },
                    Skill = 0.55, Count = 1,
                    // The launcher carries nothing (its pilot cannot fire; the cross-check
                    // shot is force-launched below) and is pinned straight every tick.
                    Loadout = new Loadout(0, 0, 0),
                },
                new()
                {
                    Name = "Red", Faction = Faction.Red, Model = mig,
                    Start = redStart,
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = redStart + Vec3.FromHeading(redHeading) * 100_000 },
                    Skill = 0.55, Count = 1,
                    // The defender carries nothing (C1): a weapons-dry jet now RTBs home,
                    // so the comparison baseline is a defender that evades while bound for
                    // base - the live policy as it stands. No return fire (nothing else
                    // flies to perturb the comparison) and no countermeasures (the gate's
                    // defender model has no decoy phase - a decoyed shot would not be a
                    // policy comparison). It is *free* to run its own evasion policy.
                    Loadout = new Loadout(0, 0, 0),
                },
            },
        }.WithMissileCatalog(catalog);

        var sim = scenario.Build();
        var blue = sim.Aircraft.Single(a => a.Faction == Faction.Blue);
        var red = sim.Aircraft.Single(a => a.Faction == Faction.Red);

        SetStraight(blue, blueStart, blueHeading, Speed);
        SetStraight(red, redStart, redHeading, Speed);

        Assert.True(sim.Weapons.LaunchMissile(blue, red, type),
            $"{weapon} {aspect} {rangeM / 1000} km: the cross-check shot failed to launch");

        // The gate side: the two-body intercept on the same launch state, traced. The
        // production gate's inputs (WeaponsSystem.TryLaunchMissile): the launcher's true
        // state at launch (the missile inherits it), the no-escape reaction constant, the
        // scenario weather.
        var trace = new List<MissileIntercept.DefenderSample>();
        var gateSays = MissileIntercept.Intercept(type, blue.Pos, blue.Velocity,
            red.Pos, red.Velocity, MissileKinematics.EvadeReactionTime, Weather.Clear(), trace);

        // The live side: the defender flies its own policy; the launcher is pinned.
        var telemetry = new List<Telemetry>();
        var maneuvers = new List<(ManeuverKind Kind, double StartT)>();
        var lastManeuver = ManeuverKind.None;
        Shot? shot = null;
        for (var i = 0; i < MaxTicks && shot is null; i++)
        {
            sim.Tick(Tick);
            PinStraight(blue, blueStart, blueHeading, Speed, sim.Time);
            telemetry.Add(new Telemetry(sim.Time, red.Pos, red.Speed));
            var m = sim.GetPilot(red.Id)?.ActiveManeuver ?? ManeuverKind.None;
            if (m != lastManeuver && m != ManeuverKind.None)
                maneuvers.Add((m, sim.Time));
            lastManeuver = m;
            shot = sim.ShotRecords.FirstOrDefault(s => s.WeaponName == type.Name && s.LauncherId == blue.Id);
        }

        var reached = shot is { Outcome: ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss };
        var resolveTime = shot?.Time ?? 0.0;

        // The divergence at the probe ages (clamped to the resolve time): the gate's
        // traced defender vs the live defender - position gap, speed delta, altitude delta.
        var divergence = new List<(double Age, double PosGap, double SpeedDelta, double AltDelta)>();
        var maxPos = 0.0;
        var maxSpd = 0.0;
        var maxAlt = 0.0;
        foreach (var age in new[] { 2.0, 4.0, 6.0, 8.0, 10.0, 15.0, 20.0, 30.0, 45.0, 60.0, 90.0, 120.0 })
        {
            if (age > resolveTime) break;
            var g = Nearest(trace, age);
            var l = Nearest(telemetry, age);
            if (l is null) continue; // no live sample at this age (the gate trace is never empty)
            var posGap = (g.Pos - l.Pos).Length;
            var spdDelta = Math.Abs(g.Speed - l.Speed);
            var altDelta = Math.Abs(g.Pos.Z - l.Pos.Z);
            divergence.Add((age, posGap, spdDelta, altDelta));
            maxPos = Math.Max(maxPos, posGap);
            maxSpd = Math.Max(maxSpd, spdDelta);
            maxAlt = Math.Max(maxAlt, altDelta);
        }

        return new GeometryResult(weapon, aspect, rangeM, gateSays,
            shot?.Outcome.ToString() ?? "unresolved", reached, resolveTime, maneuvers,
            divergence, maxPos, maxSpd, maxAlt);
    }

    private static MissileIntercept.DefenderSample Nearest(List<MissileIntercept.DefenderSample> trace, double age)
    {
        MissileIntercept.DefenderSample best = default;
        var bestDist = double.MaxValue;
        foreach (var s in trace)
        {
            var d = Math.Abs(s.Age - age);
            if (d < bestDist) { bestDist = d; best = s; }
        }
        return best;
    }

    private static Telemetry? Nearest(List<Telemetry> telemetry, double age)
    {
        Telemetry? best = null;
        var bestDist = double.MaxValue;
        foreach (var s in telemetry)
        {
            var d = Math.Abs(s.Time - age);
            if (d < bestDist) { bestDist = d; best = s; }
        }
        return best;
    }

    // --- the straight-line pin (mirrors the weapon canaries) ----------------------------

    private static void SetStraight(Aircraft a, Vec3 pos, double heading, double speed)
    {
        a.Pos = pos;
        a.PrevPos = pos;
        a.Heading = heading;
        a.Speed = speed;
        a.ClimbRate = 0.0;
        a.Bank = 0.0;
        a.RollAttitude = 0.0;
        a.Throttle = 1.0;
        a.Afterburner = false;
    }

    private static void PinStraight(Aircraft a, Vec3 start, double heading, double speed, double t)
    {
        var dir = Vec3.FromHeading(heading);
        var pos = start + dir * (speed * t);
        a.Pos = pos;
        a.PrevPos = pos - dir * (speed * Tick);
        a.Heading = heading;
        a.Speed = speed;
        a.ClimbRate = 0.0;
        a.Bank = 0.0;
        a.RollAttitude = 0.0;
    }
}