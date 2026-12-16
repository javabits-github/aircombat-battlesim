using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(e): the validation matrix as a Slow canary - the canonical matchups (the three
/// pure-air legs, the C4 combined-arms SEAD leg, and the I2 naval-strike leg), 100
/// seeds each (base 1000 - the T3.4(d2) canary's seed range). Each seed's battle is
/// deterministic (the unit-(b) golden pins same-seed => same battle, across platforms), so
/// the 100-seed aggregate is a *fixed* number. Two references are checked against it
/// (T4.1e split them): the <b>regression guard</b> (<see cref="ValidationBands"/> - the
/// measured-baseline bands; a value outside one is a regression against the current
/// baseline) and the <b>external anchors</b> (<see cref="ExternalAnchorCatalog"/> - the
/// published/historical ranges; a value outside one is a model gap to close, the Tier 4
/// exit criterion). The canary asserts the guard matches the pinned set and pins the
/// *current* anchor gap exactly.
///
/// <para>After C2 (the marginal-hit gun damage - a round's damage scales with how close
/// its path came: full inside the 8 m lethal radius, tapering to zero at the 20 m sweep
/// edge), the known gaps are: the four F-16vMig29 Pk anchors (AIM-120D 0.06485, AIM-9X
/// 0.06133, R-73 0.02505 - all below the 0.1 floor; R-27 0 kills - below the 0.1 floor),
/// the four F-22vSu35 missile Pk anchors (AIM-120D 0.09109, AIM-9X 0.05779, R-73 0.0064,
/// R-77 0.03585 - below the 0.1 floor; the AIM-120D re-opened on the C2 re-shaped
/// dynamics - the terminal Pk roll against a defending target is the limiter), and the
/// one WWII anchor (the TTFK 57.7 s, below the 1-minute floor - the first kill is
/// pass-geometry limited, not damage limited; the design-space sweep measured it). Closed
/// by C2: the WWII gun anchor (0.00201 -> 0.00125, inside the 1/600 ceiling) and the F-16
/// gun anchor (0.00518 -> 0.00317, inside the 1/200 ceiling); the F-22 gun anchor (0.0023)
/// and the F-16 kill-ratio anchor (3.12 >= 2.0) stay closed. The guard is *not* clean for
/// the first time since T4.2(b): the F-16's R-27 is a dead weapon again on the C2
/// baseline (641 shots, 0 damaging hits - the C1 "live" state was dynamics-dependent), so
/// the dead-weapon guard fires on the unmutated F16vMig29 model; the WWII and F22 legs'
/// guards are clean. The decisive-end counts move with the re-shaped dynamics (85/100
/// F16vMig29, 27/100 F22vSu35, 100/100 WWII - not banded; documented in validation.md
/// and the roadmap). If a future unit closes any of these gaps, the pin fails on purpose:
/// update the expected sets and the docs.</para>
///
/// <para>C4 (the combined-arms validation) adds the fourth leg - the F-15EX strike
/// package vs the SAM network, the one-sided SEAD engagement. Its guard is *clean* (every
/// band holds; neither ARM nor SAM is a dead weapon - both damage targets), and its two
/// failing anchors are the leg's documented model gaps, both named by the plan: the ARM Pk
/// (0.0625, below the Desert Storm HARM floor of 0.2 - the reachability gap: the 150 km
/// launch envelope vs the 40 km seeker acquisition with no midcourse update for ground
/// emitters, which C5's named HARM content closes) and the loss exchange (0.14 aircraft
/// lost per site destroyed, above the published SEAD ceiling of 0.1 - the model's IADS
/// stays lethal for the whole engagement, with no suppression or radar-shutdown dynamics,
/// and the thin SEAD kill count makes each loss buy less). The SAM Pk anchor passes (the
/// model's 0.0127 sits inside the published Vietnam SA-2 band). The ground-kill rate (1.0
/// sites/battle - the fixed SAM battery, the only emitter reliably inside the placeholder
/// ARM's seeker acquisition along the route) is banded, not anchored.</para>
///
/// <para>C5 (the named HARM content - AGM-88C/E, Kh-31P, + bombs - replacing the
/// placeholder ARM) re-derived the fourth leg's bands around the measured reality:
/// <b>stand-off suppression</b>. The salvo goes out at 110-148 km (seeker range =
/// launch range, Mach 2.5) and the first AGM-88C kills the fixed battery while the
/// package is still ~40 km away; the battery never fires (0 of 8 missiles), so the Red
/// kill rate pins [0, 0], the SAM band is dropped (the SAM never fires), and the
/// time-to-first-kill band is dropped (no aircraft kill in any battle). The AGM-88C Pk
/// (0.0625 - 100/1600) lands exactly in the C4 ARM band: the same effectiveness under
/// its real name. The AGM-88E fires 1600x with 0 damaging hits - <b>salvo overkill</b>
/// (the battery died to the C's first, so every E re-targets a distant emitter and
/// attrites): the dead-weapon guard's <c>TargetLost</c> exemption (C5), and the guard
/// stays clean. The anchor set moved with the character: the loss-exchange gap closed
/// (the stand-off strike is loss-free - 0.0 per site destroyed, inside the published
/// at-most bounds), the HARM Pk anchor re-keyed to AGM-88C still fails (the per-shot
/// dilution gap - the historical figures are per-mission/per-site, the salvo fields
/// 4 ARMs per jet at one battery), and the SAM anchor is now unmeasurable (the SAM
/// never fires - kept as a documented gap, not edited away). All 100 battles are
/// identical: 100/100 decisive ("Blue stands down", the C1 dry-wing exit at ~4174 s),
/// 8/8 jets land, 0/0/100 W/L/T. The bombs never release at the battle level (the
/// route's geometry is the binding constraint - the accepted caveat; the mechanism is
/// pinned by BombTests).</para>
///
/// <para>C7 (the radar track quality - the scan ripple and the track confirmation riding
/// the reported fire-control quality) moved both BVR legs' dynamics - the
/// better-confirmed radar pictures land their missiles, so the F-16's edge grows
/// (3.12 -> 4.23) and the F-22's too (4.03 -> 4.69) - and moved the guard set once: the
/// F-16's R-27 lands its one damaging hit of 584 shots, so the dead-weapon guard stops
/// firing and the expected guard set is empty again (the C1/C2 dynamics-dependence,
/// documented in <see cref="ValidationBands"/>). The anchor sets are unchanged (the four
/// modern Pk anchors on each BVR leg still fail in kind - the terminal Pk roll, decision
/// point 4; the WWII TTFK and the SEAD gaps stand). The WWII dogfight and the SEAD leg
/// stand byte-identical (the props carry no radar; the SEAD decisions are
/// membership-driven). The bands were re-derived a fourteenth time.</para>
///
/// <para>The Phase 4 epoch (G1 aspect RCS + G3 mass as state + H1 the air-to-air radar
/// horizon) is the first <i>epoch-boundary</i> re-derivation: the cadence decision groups
/// the behavior-changing units into epochs and re-derives bands and pins once per epoch.
/// The measured moves (100 seeds): the F-16's edge shrinks (338/80 -> 311/95, ratio 4.23 ->
/// 3.27; decisive ends 92 -> 54) and the F-22's <i>grows</i> (394/84 -> 408/68, ratio 4.69 ->
/// 6.0; decisive ends 29 -> 19); the WWII dogfight moves for the first time since C2
/// (349/207 -> 363/208, ratio 1.69 -> 1.75 - back inside the near-parity anchor; G3's prop
/// burn re-shapes the attrition split: 164/17 crashes -> 346/130, 213/395 landings -> 98/233);
/// and the SEAD leg keeps its stand-off-suppression character (0/0 kills, 1.0 site/battle,
/// loss-free, the battery never fires) but its ending moves - decisive ends 100 -> 0 (every
/// battle runs to the cap with jets still flying) and landings 800 -> 287 (G3's burn/bingo
/// re-shape pulls the dry-wing RTB off the C5 ~4174 s stand-down). The anchor sets are
/// unchanged on all four legs (the eight modern Pk anchors still fail in kind - the
/// terminal Pk roll; G1's 20-seed AIM-120D closure did not survive G3's re-shuffle; the
/// WWII TTFK still sits under the 1-minute floor; the SEAD gaps stand). The guard state
/// moved twice, both absorbed by the re-derivation (the +/-20% rule's job): the F-16's
/// AIM-9X falls 1% under its stale C7 floor and the F-22's R-73 12% under its; the
/// dead-weapon guard stays silent at 100 seeds (the R-27's two damaging hits persist -
/// 2 of 695 shots - though it is dead again at the 20-seed subset, the
/// C1/C2/C7 dynamics-dependence). The bands
/// were re-derived a fifteenth time; the pins at both cadences re-measured.</para>
///
/// <para>The Phase 5 epoch (the review's Track F - F1 the seeker gimbal limit, F2 the
/// endgame guidance completion, F3 the warhead-class lethal radius, F4 the per-seeker
/// countermeasure discrimination) is the second epoch boundary and the sixteenth band
/// re-derivation (F5): decision point 2 resolves every remaining anchor gap - the eight
/// still-short modern Pk anchors, the WWII TTFK, and the SEAD ARM/SAM - as <b>dated,
/// sourced known-gap canaries</b> (no anchor range moves; re-anchoring would bless the
/// honest energy/semantics gap). The measured moves (100 seeds): the F-16's edge grows
/// (311/95 -> 363/100, ratio 3.27 -> 3.63; decisive ends 54 -> 56) and the F-22's shrinks
/// (408/68 -> 440/104, ratio 6.0 -> 4.23 - the Su-35's kills rise 68 -> 104; decisive ends
/// 19 -> 27); the WWII dogfight stands byte-identical (363/208 - guns-only, no missile
/// model for the F-track to move); and the SEAD leg keeps its stand-off-suppression
/// character with one landing shifting (287 -> 286 - an F1/F2 flyout-timing cascade; the
/// lethality identical). The anchor set shrinks 11 -> 9: <b>both AIM-120D anchors close</b>
/// (F-16 0.0897 -> 0.12897, F-22 0.09652 -> 0.15633 - the cumulative F1/F2/F4 endgame work
/// lifts them over the 0.1 floor); the nine remaining gaps are limited by the expired-short
/// energy budget (the finite motor running out chasing a defending target) and the terminal
/// Pk roll - the kinematic limiter F0 named that Track F did not own. The guard state is
/// fully absorbed by the re-derivation: all four legs are clean at 100 seeds (the Phase 4
/// era's over-ceiling failures - the F-16's AIM-120D/R-73, the F-22's Red kill rate /
/// AIM-120D / R-77 / R-73 - are all <i>improvements</i>, re-centered by the +/-20% rule),
/// and the dead-weapon guard stays silent everywhere (the R-27's one damaging hit of 711
/// shots persists at 100 seeds - though it is dead again at the 20-seed subset, the
/// C1/C2/C7 dynamics-dependence). The bands were re-derived a sixteenth time; the pins at
/// both cadences re-measured at the boundary.</para>
///
/// <para>The Track I epoch (the review's damage and combined-arms track - <b>I1 the
/// subsystem damage</b>, its first unit) is the third epoch boundary and the seventeenth
/// band re-derivation. I1 puts a <b>location model</b> on every damaging aircraft hit: the
/// struck subsystem (engine / radar / controls / pilot - <see cref="Tuning.Subsystems"/>'s
/// location weights) takes the damage on top of the structural channel, and a subsystem
/// that crosses zero fires its mission effect - the engine loss (thrust out; glide-home vs
/// eject), the radar loss (dark, no radar-guided shots), the controls/pilot loss (the
/// crash), the pilot injury (the G/SA penalty). The location roll is an RNG draw per
/// damaging hit inside the weapons step, so it reshapes the whole battle's damage outcomes.
/// The measured moves (100 seeds): the F-16's edge grows (363/100 -> 364/86, ratio 3.63 ->
/// 4.23 - the MiG-29's kills fall as its wounded jets lose thrust/radar) and its mission
/// kills appear (crashes 0/2 -> 6/8); the F-22's edge holds (440/104 -> 464/115, ratio 4.23
/// -> 4.03 - both sides kill more, the decisive ends ease 27 -> 19, crashes 0/0 -> 12/9); the
/// WWII dogfight's kills move by one (363/208 -> 362/208 - the props carry no missiles, so
/// the only I1 coupling is the gun) but its <b>attrition split shifts systematically</b>
/// (crashes 346/130 -> 320/115, landings 98/233 -> 117/268 - the fuel burn rides the live
/// thrust, so a gun-wounded engine sips less and more aircraft reach base to land; I1's
/// first measured second-order effect, the G3 TSFC model unchanged); and the SEAD leg stands
/// byte-identical (the ARMs target ground emitters - I1 damages aircraft; the ground damage
/// model is I2's). The anchor set is <b>unchanged</b> (the nine known-gap canaries stand -
/// decision point 2; both AIM-120D >=0.1 anchors still close, the F-16's now marginally at
/// 0.10359). The guard state moves once: the F-16's AIM-9X and R-73 Pks shift past their
/// stale F5 bands (legitimate I1 moves - the +/-20% rule re-centers them) and <b>the R-27 is
/// a dead weapon at 100 seeds again</b> (0 damaging hits of 785 shots - the I1 RNG
/// reshuffle did not keep its F5 damaging hit; dead at both cadences now, pinned as a known
/// failure - the C1/C2/C7 dynamics-dependence). The bands were re-derived a seventeenth
/// time; the pins at both cadences re-measured at the boundary.</para>
///
/// <para>I2 (armed, damageable ships - the naval-strike half of C4, the second I unit) is
/// <b>not</b> an epoch-boundary re-derivation: the ship-scoped fuze-vs-terrain guard
/// touches no air leg, the golden is unchanged, and the four existing legs stand
/// byte-identical - their bands and pins do not move. What I2 adds is the <b>fifth
/// leg</b> (<c>Fa18FvSurfaceGroup</c>), whose bands are its own first-measurement +/-20%
/// bands: an 8x F/A-18F strike package vs three armed Red ships (frigate / corvette /
/// destroyer, 8/4/8 area-defence SAMs) on the english-channel map. The measured
/// character (100 seeds): <b>a stand-off salvo that buys one hull - at the price of the
/// package's edge</b>. The whole 16-round salvo commits on the <i>nearest</i> hull (the
/// side action's best-contact scan does not re-target while a ship lives): the corvette
/// sinks - <b>exactly one ship per battle at both cadences</b> (100/100, 20/20) - while
/// the overkill tail dies on the corpse (1 467 of the 1 600 gate-predicted shots expire
/// short of the fuze gate; the 133 that close yield 100 damaging hits - all sinks: the
/// lethal radius equals the 30 m proximity fuze, so no AShM wound class exists,
/// Damaging = Kills = 100, Pk 0.0625). The cost side is the defended sea area's teeth:
/// the ships' area-defence SAMs (the generic "SAM", 20 rounds - 8/4/8 - + the 60 s
/// reload) shoot <b>3.34 jets per battle</b> (334/6 125, Pk 0.0545) - the package pays
/// ~42% of its strength for the mission kill (0W / 96L / 4T by kills, 2 decisive ends,
/// 12 crashes / 87 landings; the Blue kill rate is the structural [0, 0] pin of the
/// one-sidedness, the ship-kill rate the mission metric). The <b>ship SAM anchor
/// closes</b> (0.0545 ∈ [0.009, 0.057] - the Vietnam SA-2/SA-3 series reused: the ship
/// SAM is the same generic catalog type engaging the same target class; it opens by 0.8%
/// at the 20-seed subset, 0.0575, pinned subset-only - sampling scatter, the nightly run
/// is the authority); the AGM-84D is banded, not anchored (the Falklands 1982
/// air-launched Exocet record - 5 fired / 3 hit / 2 sunk - is a hit record at n=5 whose
/// quantity mapping is ambiguous; the C5 dropped-SAM-band precedent governs). The guard
/// is clean at both cadences (both weapons kill - no dead-weapon trip). The fifth
/// leg's pins are re-derived from its first measurement (never hand-edited).</para>
///
/// <para>The pilot-smoothing epoch (the twitch fix - <b>P0</b> the twitch meter,
/// <b>P1</b> the dt-aware track filter, <b>P2</b> the control shaping, <b>P3</b> the
/// setpoint stabilization, <b>P6</b> the G-aware flight; <b>P4</b> measured,
/// untriggered) is the fourth epoch boundary and the eighteenth band re-derivation.
/// The epoch cleans how the AI pilots fly, so every engagement's dynamics reshape
/// (D3's budget: smoother pilots fly slightly less effective intercepts - and they
/// do). The measured moves (100 seeds): the F-16's edge shrinks (364/86 -> 333/90,
/// ratio 4.23 -> 3.7; decisive ends 56 -> 58) and <b>the R-27 comes back to life at
/// 100 seeds</b> (1 kill / 735 shots - its first kill; the I1 epoch pinned it dead at
/// 0/785 - dead again at the 20-seed subset, where the guard fires); the WWII
/// dogfight's edge narrows (362/208 -> 322/232, ratio 1.74 -> 1.39 - still inside the
/// near-parity anchor); the F-22's edge shrinks too (464/115 -> 441/123, ratio 4.03
/// -> 3.59) and <b>the F-22's AIM-9X >=0.1 anchor closes</b> (0.05798 -> 0.1188 -
/// the first known-gap closure since decision point 2); the SEAD leg keeps its
/// stand-off-suppression character but its endgame timing moves (landings 286 -> 600 -
/// the dry-wing RTB now completes for most jets); and the naval leg holds its
/// character (exactly one hull per battle, the AGM-84D byte-identical 100/1600, the
/// ship SAM 334/6125 -> 322/6264 - and the subset's 0.8% SAM-anchor open is gone).
/// The anchor set shrinks 9 -> 8 (the F-22's AIM-9X closes; the eight remaining
/// known-gap canaries stand - decision point 2). The guard set is <b>empty at 100
/// seeds on every leg</b> (the epoch's four stale-band failures - the F-16's R-73 over
/// its ceiling, the WWII gun Pk a hair over its ceiling, the F-22's R-73 under its
/// floor and its AIM-9X far over - are all legitimate moves the +/-20% rule re-centers;
/// the R-27's first kill silences the dead-weapon guard at this cadence). The subset
/// carries the sampling residuals a fifth of the sample produces (the R-27's
/// dead-weapon trip, low-count Pks swinging past the re-centered bands) - the nightly
/// run is the authority. The bands were re-derived an eighteenth time; the pins at
/// both cadences re-measured at the boundary.</para>
///
/// <para>The flight-behavior arc (the TacView replay's four symptoms - <b>F1</b> the
/// launch-gate telemetry (the observer that answered the "few BVR shots" question with
/// data: physics + doctrine, not a mis-wired gate), <b>F2</b> the evasion hysteresis
/// (the F-pole selector reads the stub's own exit threshold - a fast jet that cannot
/// out-turn the missile flies Break, the geometric exit - plus the pilot-level flap
/// guard: a maneuver ending within 1.5x its minimum hold is a stub, the same kind
/// refused for 3.0 s), and <b>F3</b> the yo-yo power realism (the climb-shed selections
/// gated on climb authority at the up-leg's half throttle - FlightModel.ClimbAuthority,
/// floor 0.10 ~ 6 deg sustained climb)) is the fifth epoch boundary and the nineteenth
/// band re-derivation. The epoch changes how the AI pilots defend and merge - the
/// waggle dies at its source (the measured modern battle: LowYoYo starts 161 -> 11,
/// HighYoYo 8 -> 0, Break 36 -> 129; the consecutive same-kind LowYoYo runs 28 -> 1,
/// max run 14 -> 2) - so every engagement's dynamics reshape. The measured moves
/// (100 seeds): the F-16's edge grows (333/90 -> 318/70, ratio 3.7 -> 4.54; decisive
/// ends 58 -> 54) and the R-27's second kill lands (2/752 - its baseline re-centers on
/// a non-zero Pk for the second time); the WWII dogfight's merges reshape under F3's
/// gate (322/232 -> 331/239, ratio 1.39 -> 1.38 - still near-parity; the attrition
/// split reshapes again: crashes 321/163 -> 316/154, landings 64/278 -> 67/250); the
/// F-22's edge shrinks (441/123 -> 441/146, ratio 3.59 -> 3.02; decisive ends 22 -> 16)
/// and <b>the AIM-9X >=0.1 anchor RE-OPENS</b> (0.1188 -> 0.07007, 59/842 - the P5
/// closure was real at its baseline, but the un-yoyo'd merges + the reshaped evasion
/// cost the F-22's IR fight, and the 20-seed slice's 0.07059 was the leading edge of
/// the authority's move, not scatter); the SEAD leg stands byte-identical (stand-off
/// suppression never reaches the evasion layer) and the naval leg keeps its character
/// (exactly one hull per battle, 100/100; the AGM-84D byte-identical 100/1600) while
/// its cost side reshapes with the package's new evasion (the ship SAM 322/6264 ->
/// 306/6498, crashes 18 -> 22, landings 95 -> 76). The anchor set grows 8 -> 9 (the
/// F-22's AIM-9X re-opens - decision 2's known-gap canaries: no anchor edit). The
/// guard state moves twice - the F-16's R-27 over its stale ceiling (0.00266 in [0,
/// 0.00163]) and the F-22's AIM-9X under its stale floor (0.07007 in [0.09504,
/// 0.14256]) - both legitimate epoch moves the +/-20% rule re-centers. The bands were
/// re-derived a nineteenth time; the pins at both cadences re-measured at the
/// boundary.</para>
/// Setup, baselines, anchors, and citations: <c>docs/validation.md</c>.
///
/// <para><b>Cadence (J5).</b> The seed count is the cadence's: 20 for the PR subset
/// (seeds 1000-1019), 100 for the nightly baseline. The expected failing sets live in
/// <see cref="MatrixPins"/>, keyed by seed count - the run reads
/// <c>AIRCOMBAT_MATRIX_SEEDS</c> (default 100), so the same five tests serve both jobs
/// without a second copy or a second code path.</para>
/// </summary>
public class OutcomeDistributionTests
{
    [Fact, Trait("Category", "Slow")]
    public void F16_Vs_Mig29_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F16vMig29);

    [Fact, Trait("Category", "Slow")]
    public void Spitfire_Vs_Bf109_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.SpitfirevBf109);

    [Fact, Trait("Category", "Slow")]
    public void F22_Vs_Su35_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F22vSu35);

    [Fact, Trait("Category", "Slow")]
    public void F15Ex_Vs_Sam_Network_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F15ExvSamNetwork);

    [Fact, Trait("Category", "Slow")]
    public void Fa18F_Vs_Surface_Group_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.Fa18FvSurfaceGroup);

    /// <summary>
    /// Run the engagement at this run's cadence (<see cref="MatrixPins.Seeds"/>) and assert
    /// (1) the set of failing regression-guard checks is exactly the pinned one and (2) the
    /// set of failing external anchors is exactly the pinned one. Both mismatches are
    /// reported together, so a single run names every set that moved - the measurement
    /// loop for re-deriving the pins.
    /// </summary>
    private static void Assert_InBand(CanonicalEngagement engagement)
    {
        var pin = MatrixPins.For(engagement.Name);

        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();

        // The map loader (I2): the naval leg names its map (english-channel) - the tests
        // resolve it (Core is location-agnostic). The era-default legs name no map, so
        // the loader is never called for them.
        var aggregate = ValidationMatrix.Run(engagement, roster, catalog, MatrixPins.Seeds,
            mapLoader: engagement.Map is null ? null : TestData.MapLoader());

        var guardChecks = ValidationMatrix.Check(aggregate);
        var failedGuards = guardChecks.Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();

        var anchorChecks = ValidationMatrix.CheckAnchors(aggregate);
        var failedAnchors = anchorChecks.Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();

        var problems = new List<string>(2);
        if (!Enumerable.SequenceEqual(pin.Guards.OrderBy(n => n), failedGuards))
        {
            problems.Add(
                $"guard set changed — expected [{string.Join(", ", pin.Guards.OrderBy(n => n))}] " +
                $"but found [{string.Join("; ", guardChecks.Where(c => !c.Pass).Select(c => c.Describe()))}]");
        }

        if (!Enumerable.SequenceEqual(pin.Anchors.OrderBy(n => n), failedAnchors))
        {
            problems.Add(
                $"anchor gap changed — expected [{string.Join(", ", pin.Anchors.OrderBy(n => n))}] " +
                $"but found [{string.Join("; ", anchorChecks.Where(c => !c.Pass).Select(c => c.Describe()))}]");
        }

        Assert.True(problems.Count == 0,
            $"{engagement.Name} ({aggregate.Seeds} seeds) pins changed: {string.Join(" | ", problems)}. " +
            "If the model legitimately changed, re-derive MatrixPins at the epoch boundary " +
            "(the run above is the measurement; never edit a pin by hand to bless a failure).");
    }
}
