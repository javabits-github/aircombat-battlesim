using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.5(e): the validation matrix as a Slow canary — the canonical matchups (the three
/// pure-air legs plus the C4 combined-arms SEAD leg), 100
/// seeds each (base 1000 — the T3.4(d2) canary's seed range). Each seed's battle is
/// deterministic (the unit-(b) golden pins same-seed ⇒ same battle, across platforms), so
/// the 100-seed aggregate is a *fixed* number. Two references are checked against it
/// (T4.1e split them): the <b>regression guard</b> (<see cref="ValidationBands"/> — the
/// measured-baseline bands; a value outside one is a regression against the current
/// baseline) and the <b>external anchors</b> (<see cref="ExternalAnchorCatalog"/> — the
/// published/historical ranges; a value outside one is a model gap to close, the Tier 4
/// exit criterion). The canary asserts the guard matches the pinned set and pins the
/// *current* anchor gap exactly.
///
/// <para>After C2 (the marginal-hit gun damage — a round's damage scales with how close
/// its path came: full inside the 8 m lethal radius, tapering to zero at the 20 m sweep
/// edge), the known gaps are: the four F-16vMig29 Pk anchors (AIM-120D 0.06485, AIM-9X
/// 0.06133, R-73 0.02505 — all below the 0.1 floor; R-27 0 kills — below the 0.1 floor),
/// the four F-22vSu35 missile Pk anchors (AIM-120D 0.09109, AIM-9X 0.05779, R-73 0.0064,
/// R-77 0.03585 — below the 0.1 floor; the AIM-120D re-opened on the C2 re-shaped
/// dynamics — the terminal Pk roll against a defending target is the limiter), and the
/// one WWII anchor (the TTFK 57.7 s, below the 1-minute floor — the first kill is
/// pass-geometry limited, not damage limited; the design-space sweep measured it). Closed
/// by C2: the WWII gun anchor (0.00201 → 0.00125, inside the 1/600 ceiling) and the F-16
/// gun anchor (0.00518 → 0.00317, inside the 1/200 ceiling); the F-22 gun anchor (0.0023)
/// and the F-16 kill-ratio anchor (3.12 ≥ 2.0) stay closed. The guard is *not* clean for
/// the first time since T4.2(b): the F-16's R-27 is a dead weapon again on the C2
/// baseline (641 shots, 0 damaging hits — the C1 "live" state was dynamics-dependent), so
/// the dead-weapon guard fires on the unmutated F16vMig29 model; the WWII and F22 legs'
/// guards are clean. The decisive-end counts move with the re-shaped dynamics (85/100
/// F16vMig29, 27/100 F22vSu35, 100/100 WWII — not banded; documented in validation.md
/// and the roadmap). If a future unit closes any of these gaps, the pin fails on purpose:
/// update the expected sets and the docs.</para>
///
/// <para>C4 (the combined-arms validation) adds the fourth leg — the F-15EX strike
/// package vs the SAM network, the one-sided SEAD engagement. Its guard is *clean* (every
/// band holds; neither ARM nor SAM is a dead weapon — both damage targets), and its two
/// failing anchors are the leg's documented model gaps, both named by the plan: the ARM Pk
/// (0.0625, below the Desert Storm HARM floor of 0.2 — the reachability gap: the 150 km
/// launch envelope vs the 40 km seeker acquisition with no midcourse update for ground
/// emitters, which C5's named HARM content closes) and the loss exchange (0.14 aircraft
/// lost per site destroyed, above the published SEAD ceiling of 0.1 — the model's IADS
/// stays lethal for the whole engagement, with no suppression or radar-shutdown dynamics,
/// and the thin SEAD kill count makes each loss buy less). The SAM Pk anchor passes (the
/// model's 0.0127 sits inside the published Vietnam SA-2 band). The ground-kill rate (1.0
/// sites/battle — the fixed SAM battery, the only emitter reliably inside the placeholder
/// ARM's seeker acquisition along the route) is banded, not anchored.</para>
///
/// <para>C5 (the named HARM content — AGM-88C/E, Kh-31P, + bombs — replacing the
/// placeholder ARM) re-derived the fourth leg's bands around the measured reality:
/// <b>stand-off suppression</b>. The salvo goes out at 110–148 km (seeker range =
/// launch range, Mach 2.5) and the first AGM-88C kills the fixed battery while the
/// package is still ~40 km away; the battery never fires (0 of 8 missiles), so the Red
/// kill rate pins [0, 0], the SAM band is dropped (the SAM never fires), and the
/// time-to-first-kill band is dropped (no aircraft kill in any battle). The AGM-88C Pk
/// (0.0625 — 100/1600) lands exactly in the C4 ARM band: the same effectiveness under
/// its real name. The AGM-88E fires 1600× with 0 damaging hits — <b>salvo overkill</b>
/// (the battery died to the C's first, so every E re-targets a distant emitter and
/// attrites): the dead-weapon guard's <c>TargetLost</c> exemption (C5), and the guard
/// stays clean. The anchor set moved with the character: the loss-exchange gap closed
/// (the stand-off strike is loss-free — 0.0 per site destroyed, inside the published
/// at-most bounds), the HARM Pk anchor re-keyed to AGM-88C still fails (the per-shot
/// dilution gap — the historical figures are per-mission/per-site, the salvo fields
/// 4 ARMs per jet at one battery), and the SAM anchor is now unmeasurable (the SAM
/// never fires — kept as a documented gap, not edited away). All 100 battles are
/// identical: 100/100 decisive ("Blue stands down", the C1 dry-wing exit at ~4174 s),
/// 8/8 jets land, 0/0/100 W/L/T. The bombs never release at the battle level (the
/// route's geometry is the binding constraint — the accepted caveat; the mechanism is
/// pinned by BombTests).</para>
///
/// <para>C7 (the radar track quality — the scan ripple and the track confirmation riding
/// the reported fire-control quality) moved both BVR legs' dynamics — the
/// better-confirmed radar pictures land their missiles, so the F-16's edge grows
/// (3.12 → 4.23) and the F-22's too (4.03 → 4.69) — and moved the guard set once: the
/// F-16's R-27 lands its one damaging hit of 584 shots, so the dead-weapon guard stops
/// firing and the expected guard set is empty again (the C1/C2 dynamics-dependence,
/// documented in <see cref="ValidationBands"/>). The anchor sets are unchanged (the four
/// modern Pk anchors on each BVR leg still fail in kind — the terminal Pk roll, decision
/// point 4; the WWII TTFK and the SEAD gaps stand). The WWII dogfight and the SEAD leg
/// stand byte-identical (the props carry no radar; the SEAD decisions are
/// membership-driven). The bands were re-derived a fourteenth time.</para>
/// Setup, baselines, anchors, and citations: <c>docs/validation.md</c>.
/// </summary>
public class OutcomeDistributionTests
{
    [Fact, Trait("Category", "Slow")]
    public void F16_Vs_Mig29_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F16vMig29,
            ["Anchor Pk (AIM-120D)", "Anchor Pk (AIM-9X)", "Anchor Pk (R-27)", "Anchor Pk (R-73)"],
            []); // the guard is clean again under C7: the R-27's confirmation-boosted shots land one damaging hit (584 shots, 0 kills) — no longer a dead weapon

    [Fact, Trait("Category", "Slow")]
    public void Spitfire_Vs_Bf109_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.SpitfirevBf109,
            ["Anchor median time-to-first-kill"]);

    [Fact, Trait("Category", "Slow")]
    public void F22_Vs_Su35_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F22vSu35,
            ["Anchor Pk (AIM-120D)", "Anchor Pk (AIM-9X)", "Anchor Pk (R-73)", "Anchor Pk (R-77)"]);

    [Fact, Trait("Category", "Slow")]
    public void F15Ex_Vs_Sam_Network_The_Aggregate_Stays_In_Band() =>
        Assert_InBand(CanonicalEngagements.F15ExvSamNetwork,
            ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"],
            []); // the guard is clean: every band holds; the AGM-88E's 0 damage is salvo overkill (the TargetLost exemption, C5), not a dead weapon

    /// <summary>
    /// Run the engagement over the documented 100-seed baseline and assert: (1) the set
    /// of failing regression-guard checks is exactly <paramref name="expectedFailingGuards"/>
    /// (the pinned known gaps — empty for a clean baseline), and (2) the set of failing
    /// external anchors is exactly <paramref name="expectedFailingAnchors"/> (the pinned
    /// known gap). A failure names itself in the message.
    /// </summary>
    private static void Assert_InBand(
        CanonicalEngagement engagement,
        string[] expectedFailingAnchors,
        string[]? expectedFailingGuards = null)
    {
        expectedFailingGuards ??= [];

        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();

        var aggregate = ValidationMatrix.Run(engagement, roster, catalog, ValidationMatrix.DefaultSeeds);

        var failedGuardNames = ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();

        Assert.True(Enumerable.SequenceEqual(expectedFailingGuards.OrderBy(n => n), failedGuardNames),
            $"{engagement.Name} ({aggregate.Seeds} seeds) guard set changed — kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##}: expected [{string.Join(", ", expectedFailingGuards.OrderBy(n => n))}] " +
            $"but found [{string.Join("; ", ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Describe()))}]: " +
            "if the model legitimately changed, re-derive the bands and update this pin");

        var anchorChecks = ValidationMatrix.CheckAnchors(aggregate);
        var failingAnchors = anchorChecks.Where(c => !c.Pass).Select(c => c.Check).OrderBy(n => n).ToArray();
        Assert.True(Enumerable.SequenceEqual(expectedFailingAnchors.OrderBy(n => n), failingAnchors),
            $"the anchor gap changed — expected [{string.Join(", ", expectedFailingAnchors.OrderBy(n => n))}] but " +
            $"found [{string.Join(", ", failingAnchors)}]: if T4.3 closed the gap, update the expected set " +
            $"and docs/validation.md — " + string.Join("; ", anchorChecks.Where(c => !c.Pass).Select(c => c.Describe())));
    }
}
