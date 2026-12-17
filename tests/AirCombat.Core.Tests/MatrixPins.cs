using System.Globalization;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// The validation-matrix pins per cadence (J5): the <b>PR subset</b> (20 seeds) and the
/// <b>full baseline</b> (100 seeds). The tests do not hardcode either set - the matrix
/// class asks this table, which is keyed by seed count, and the seed count comes from
/// <c>AIRCOMBAT_MATRIX_SEEDS</c> (default: the full baseline).
///
/// <para><b>Why two sets.</b> The PR gate runs a fixed 20-seed slice of the documented
/// 100-seed baseline (seeds 1000-1019). The slice is deterministic, so its aggregate -
/// and therefore its failing guard/anchor set - is a fixed value; but a 20-battle sample
/// is a coarser instrument than 100, so the two sets are not interchangeable and each is
/// measured and pinned on its own. The pilot-smoothing epoch ends the R-27's both-cadences
/// dead-weapon run at the nightly cadence (its first kill, 1/735 - the guard is silent at
/// 100 seeds, where the Track I epoch pinned it dead; dead again at the 20-seed subset,
/// where the guard still fires - the flight-behavior arc's second kill, 2/752, keeps the
/// nightly guard silent and the slice's 147-shot dead run persists), and the subset
/// carries the additional sampling residuals a fifth of the sample produces (a kill rate
/// outside a +/-20% band on a seed slice - the arc boundary leaves two such marginal
/// trips on the naval leg - a low-count weapon's Pk past a band edge); that is why the
/// subset pins are measured separately and the nightly baseline is the one that gates a
/// merge at the epoch boundary.
/// A set that differs between the two cadences is <i>statistics</i>, not a regression -
/// the nightly run is the authority.</para>
///
/// <para><b>Re-derivation.</b> Both tables are measured at an epoch boundary, exactly like
/// <see cref="ValidationBands"/>: the run prints the found sets in the failure message, so
/// a legitimate model change is re-pinned from the measurement, never edited by hand. The
/// mid-epoch CI policy applies unchanged - the subset job is informational between epochs.
/// </para>
/// </summary>
internal static class MatrixPins
{
    /// <summary>The documented 100-seed baseline (the nightly/pre-release cadence).</summary>
    public const int FullSeeds = ValidationMatrix.DefaultSeeds;

    /// <summary>The fixed 20-seed PR subset (seeds 1000-1019 - the first fifth of the baseline).</summary>
    public const int PrSubsetSeeds = 20;

    /// <summary>The seed count this run's pins were derived at - <c>AIRCOMBAT_MATRIX_SEEDS</c>, default 100.</summary>
    public static int Seeds { get; } = Parse(Environment.GetEnvironmentVariable("AIRCOMBAT_MATRIX_SEEDS"));

    /// <summary>
    /// One cadence's pinned failing set for one engagement: the regression-guard checks
    /// (<see cref="ValidationMatrix.Check"/>) and the external-anchor checks
    /// (<see cref="ValidationMatrix.CheckAnchors"/>). Empty = the cadence is clean.
    /// </summary>
    public sealed record Pin(string[] Guards, string[] Anchors);

    /// <summary>
    /// Parse <c>AIRCOMBAT_MATRIX_SEEDS</c>. Only the two documented cadences have pins -
    /// asking for a third count fails loudly rather than silently comparing against the
    /// wrong table.
    /// </summary>
    internal static int Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return FullSeeds;
        if (!int.TryParse(raw.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seeds))
            throw new InvalidOperationException(
                $"AIRCOMBAT_MATRIX_SEEDS='{raw}' is not a positive integer; use {PrSubsetSeeds} (the PR subset) or {FullSeeds} (the full baseline)");

        if (seeds != PrSubsetSeeds && seeds != FullSeeds)
            throw new InvalidOperationException(
                $"AIRCOMBAT_MATRIX_SEEDS={seeds}: no pin table for that seed count — add one to MatrixPins " +
                $"(the documented cadences are {PrSubsetSeeds} and {FullSeeds})");

        return seeds;
    }

    /// <summary>The pinned failing set for <paramref name="engagement"/> at this run's cadence.</summary>
    public static Pin For(string engagement)
    {
        if (Pins.TryGetValue((Seeds, engagement), out var pin)) return pin;
        throw new InvalidOperationException(
            $"no {Seeds}-seed pin for '{engagement}' — add it to MatrixPins (Coverage_Locks_Every_Cadence shows the gap)");
    }

    /// <summary>The whole table (the coverage test reads it).</summary>
    public static IReadOnlyDictionary<(int Seeds, string Engagement), Pin> All => Pins;

    // --- The pins --------------------------------------------------------------------
    // Re-derived at the epoch boundary from the measured run (the assertion message
    // prints the found sets). The full-baseline entries carry the known-gap commentary
    // that used to sit in the test bodies; the subset entries are the same measurement
    // at 20 seeds, sampling caveats included.

    private static readonly IReadOnlyDictionary<(int Seeds, string Engagement), Pin> Pins =
        new Dictionary<(int Seeds, string Engagement), Pin>
        {
            // F-16 vs MiG-29 (BVR), the T3.4(d2) canary matchup.
            [(FullSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix (the golden moved; the trajectories reshuffled, and the
                // accounting fix reclassifies every mission-kill shot from a Kill to a Hit -
                // the I1 design the shot records now keep). The guard set turns over: the
                // R-27's Pk trip RETIRES - 0/623, the accounting fix reclassifying its
                // mission kills as Hits (Pk 0 lands inside its [0, 0.003191] band, the 0
                // floor the dead-weapon guard's duty) and its damaging hits keeping the
                // dead-weapon guard silent - and three trips open BELOW their floors: the
                // AIM-9X's 0.03333 (18/540), the gun's 0.00192 (212/110457 - the same
                // reclassification on the gun's mission-kill rounds), and the R-73's 0.01316
                // (3/228). A lower, honest Pk across the board is the accounting fix's direct
                // consequence (a mission kill is a crash, not a credited shoot-down); the
                // bands predate that correction, so mid-epoch the pins carry the trips and
                // the bands stay put (re-centering on the honest Pk is the epoch boundary's
                // job). Re-derived from this run's found set (never hand-edited).
                Guards: ["Pk (AIM-9X)", "Pk (gun)", "Pk (R-73)"],
                // The anchor set grows 3 -> 5. The AIM-120D anchor RE-OPENS (0.08863, 85/959 -
                // the accounting fix drops its Pk ~17% as its mission kills become Hits, under
                // the 0.1 floor; it was CLOSED at 0.10629 at the seeker fix's re-derivation),
                // and the convergence-bound TTFK anchor trips (394.4 s in [400, 1200] - 1.4%
                // under the ~280 km closing-speed floor, the G-capped merges reshuffling the
                // first-kill timing). The AIM-9X (0.03333), R-27 (0/623), and R-73 (0.01316)
                // anchors stay below the 0.1 floor (decision point 2's known-gap canaries -
                // the expired-short energy budget + the terminal Pk roll are the limiters).
                // Re-derived from this run's found set (never hand-edited).
                Anchors:
                [
                    "Anchor Pk (AIM-120D)",
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                    "Anchor median time-to-first-kill",
                ]),

            // Spitfire Mk IX vs Bf 109 G-6 (WWII dogfight), guns only.
            [(FullSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                Guards: [],
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix: the guard set stays EMPTY, but the anchor set gains the gun
                // Pk - 0.0017 (607/357632, ~589 rounds/kill), grazing the 0.00167 published
                // ceiling by 1.6%. The G-capped merges reshape the props' dogfight into a
                // slightly more gun-efficient engagement (the accounting fix's mission-kill
                // reclassification works the other way - fewer credited gun kills - so the
                // reshuffle's efficiency gain dominates); ~589 rounds/kill edges past the
                // published 7.7mm best case (~608), a known-gap-canary graze (decision point
                // 2), mid-epoch carried by the pin. The TTFK anchor stays (49.4 s under the
                // 60 s floor - pass-geometry limited, the leg's standing known gap). Prior:
                // the flight-behavior arc's TTFK 56.1 s / gun 0.00143 (~700 rounds/kill,
                // 570/398934, inside the published spread). Re-derived from this run's found
                // set (never hand-edited).
                Anchors: ["Anchor Pk (gun)", "Anchor median time-to-first-kill"]),

            // F-22 vs Su-35S (stealth BVR).
            [(FullSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix (the golden moved; the trajectories reshuffled, and the
                // accounting fix reclassifies mission-kill shots from Kills to Hits). The
                // guard set opens FIVE trips - the accounting fix's honest-lower Pk + kill
                // tally dominating: the Blue kill rate's 2.83 kills/battle lands under its
                // [3.528, 5.292] floor (the mission kills Blue's weapons land are crashes
                // now, not credited shoot-downs, so the per-battle kill tally drops), and
                // four Pk trips - the R-77's 0.02973 (39/1312) and the AIM-9X's 0.03877
                // (24/619) and the gun's 0.00167 (146/87437) under their floors, the R-73's
                // 0.0179 (14/782) over its 0.01548 ceiling (a low-count quantity the
                // reshuffled merge's scatter moves up). The bands predate the accounting
                // fix's correction, so mid-epoch the pins carry the trips and the bands stay
                // put (re-centering on the honest Pk is the epoch boundary's job). The anchor
                // set is unchanged (AIM-9X, R-73, R-77 - the slice's AIM-9X stays under the
                // 0.1 floor, R-73 / R-77 the standing known-gap canaries). Re-derived from
                // this run's found set (never hand-edited).
                Guards: ["Blue kill rate", "Pk (AIM-9X)", "Pk (gun)", "Pk (R-73)", "Pk (R-77)"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            // F-15EX strike package vs the SAM network (the C4/C5 SEAD leg).
            [(FullSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                // The flight-behavior arc (100 seeds): the leg stands byte-identical to
                // the pilot-smoothing baseline - stand-off suppression never reaches the
                // evasion layer (the battery dies before the package enters its envelope),
                // so the F2/F3 reshuffle never touches it (0 kills, 100 sites destroyed,
                // 0 aircraft lost, landings 600, AGM-88C 97/1600, AGM-88E 3/1600). The
                // AGM-88E's salvo overkill stays exempt two ways: the C5 TargetLost
                // exemption (every shot lost its launch designation to a sibling kill) AND
                // the kills themselves (3/1600). Re-measured at the boundary, unchanged.
                Guards: [],
                // The AGM-88C Pk (0.06063, 97/1600) is below the Desert Storm HARM floor
                // (0.2) - the per-shot dilution gap; the SAM anchor is unmeasurable (the
                // stand-off salvo kills the battery before it fires - a documented gap).
                // Re-derived from this run's found set (the set is unchanged -
                // re-measured, not assumed).
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            // F/A-18F strike package vs surface group (the I2 naval-strike leg).
            [(FullSeeds, CanonicalEngagements.Fa18FvSurfaceGroup.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix: the guard set gains the ship SAM's Pk - 0.05873 (366/6232),
                // 4% over its [0.03767, 0.05651] ceiling (the G-capped package evasion + the
                // accounting fix's reclassified mission kills reshape the slice's air-side
                // attrition; the SAM's Pk climbs as the reshuffled battles fire fewer SAMs at
                // a similar kill count). The leg's I2 character holds: exactly one hull per
                // battle (100/100), the AGM-84D tally fixed geometry (every damaging hit
                // sinks - the lethal radius equals the 30 m proximity fuze, so no AShM wound
                // class exists). Re-derived from this run's found set (never hand-edited).
                Guards: ["Pk (SAM)"],
                // The SAM anchor RE-OPENS at the nightly cadence too - 0.05873 lands 3% over
                // the published 0.057 ceiling (the Vietnam SA-2/SA-3 spread's top end; it was
                // CLOSED at 0.04709 at the seeker fix's re-derivation, where the reopen was
                // subset-only). The AGM-84D stays banded, not anchored (the Falklands n=5
                // quantity ambiguity - documented qualitatively, not bent into a range).
                // Re-derived from this run's found set (never hand-edited).
                Anchors: ["Anchor Pk (SAM)"]),

            // --- The PR subset (20 seeds: 1000-1019) ---------------------------------
            // These are the same measurement at a fifth of the sample, so the subset is
            // coarser than the nightly baseline: its found sets carry 20-battle sampling
            // scatter around the 100-seed picture - a low-count weapon's Pk swinging past
            // its band on a handful of kills, a kill rate landing outside a +/-20% band on
            // a Blue-leaning seed slice, the R-27's dead-weapon trip (the dynamics-
            // dependence the C1/C2/C7/I1 chronicle documents - dead at the subset only
            // since the pilot-smoothing epoch's first kill silenced it at 100), and the
            // low-count Pk swings the pilot-smoothing boundary leaves on two legs. Pinning
            // them keeps the subset a deterministic exact-set check.
            //
            // Re-derived mid-epoch for F1 (2026-12-12) - a deliberate deviation from G1's
            // "stale by design until the epoch boundary": the plan's organizing principle 2
            // names the merge signal for a mid-epoch behavior-changing commit as the fast
            // suite + golden + canaries, and since J5 the canaries job *is* the 20-seed
            // subset - so the subset pins stay current per behavior-changing unit, or the
            // PR gate stops being a signal. The found sets below are the measurement
            // (never hand-edited). The pilot-smoothing epoch boundary (P5) re-measured
            // both cadences and the bands together (decision point 1); the flight-behavior
            // arc's epoch boundary (F2/F3 + the close) re-derives them again - the entries
            // below are that boundary's 20-seed re-derivation.
            [(PrSubsetSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix (the golden moved; the leg's trajectories reshuffled, and the
                // accounting fix reclassifies every mission-kill shot from a Kill to a Hit).
                // The guard set gains the gun's Pk - the accounting fix's direct consequence:
                // a gun round crossing the pilot / flight-controls subsystem is a mission kill
                // (a crash), no longer credited to the gun's Pk as a shoot-down (the I1 design
                // the shot records now keep), so the gun's 0.00165 (40/24237) lands under its
                // [0.00245, 0.00367] floor. The R-73's Pk climbs to 0.03509 (2/57) - 53% over
                // its 0.022857 ceiling (the reshuffled merges fire 67 fewer R-73s at two kills;
                // a low-count quantity the slice's scatter moves). The R-27's dead weapon holds:
                // 123 shots (the arc's 161 - the G-capped merges fire fewer), still 0 damaging
                // hits. The anchor set is unchanged: the three known-gap canaries stay put (the
                // anchor check rides the published ranges, which the band re-derivation does not
                // move). Mid-epoch: the pins carry the trips, the bands stay put. Re-derived from
                // this run's found set (never hand-edited).
                Guards: ["Dead weapon (R-27)", "Pk (gun)", "Pk (R-73)"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix: the guard set gains the TTFK - the median time-to-first-kill
                // drops to 44.1 s, under its [44.88, 67.32] floor (the G-capped merges ease the
                // props' first exchanges - neither side pulls to a blackout - and the accounting
                // fix reclassifies the gun's mission-kill rounds from Kills to Hits, so the first
                // *credited* kill lands on a different round than before). The anchor set is
                // unchanged - the TTFK known-gap canary (decision point 2) rides the published
                // 1-minute floor, which the band re-derivation does not move. Mid-epoch: the pin
                // carries the trip. Re-derived from this run's found set (never hand-edited).
                // (Prior: pilot-smoothing epoch, 20 seeds - the guard set went EMPTY, the TTFK
                // the leg's one known-gap anchor; re-measured at the flight-behavior arc
                // boundary, unchanged.)
                Guards: ["Median time-to-first-kill"],
                Anchors: ["Anchor median time-to-first-kill"]),

            [(PrSubsetSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix (the golden moved; the leg's trajectories reshuffled, and the
                // accounting fix reclassifies mission-kill shots from Kills to Hits). The guard
                // set turns over again: the R-77's subset residual RETIRES (its slice climbs back
                // inside its floor), and three trips open - the Blue kill rate's 3.3 lands under
                // its [3.528, 5.292] floor (the accounting fix's direct consequence: the mission
                // kills Blue's weapons land are crashes now, not credited shoot-downs, so the
                // per-battle kill tally drops), the gun's 0.00201 (36/17931) under its
                // [0.00227, 0.00341] floor (the same reclassification on the gun), and the R-73's
                // 0.02069 (3/145) - 34% over its 0.015477 ceiling (a low-count quantity the
                // reshuffled merge's scatter moves up). The AIM-9X's 0.0458 (6/131) stays under
                // its 0.056057 floor (the prior trip persists). A fifth of the sample on 2-6-kill
                // quantities, the scatter in both directions - the nightly run is the authority.
                // The anchor set is unchanged (AIM-9X, R-73, R-77): the slice's AIM-9X stays under
                // the 0.1 floor and R-73 / R-77 are the unchanged known-gap canaries. Re-derived
                // from this run's found set (never hand-edited).
                Guards: ["Blue kill rate", "Pk (AIM-9X)", "Pk (gun)", "Pk (R-73)"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                // Pilot-smoothing epoch (20 seeds): clean at both cadences - the leg's
                // character is the matrix's most stable (the salvo economics are fixed
                // geometry; the re-centered AGM-88C band absorbs the slice). Re-measured
                // at the flight-behavior arc boundary, unchanged - the leg stands
                // byte-identical at nightly too (stand-off suppression never reaches the
                // evasion layer), so the slice has nothing to move.
                Guards: [],
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            [(PrSubsetSeeds, CanonicalEngagements.Fa18FvSurfaceGroup.Name)] = new(
                // Re-derived 2026-12-16 for the in-flight G moderation + the mission-kill
                // accounting fix: the leg turns FULLY CLEAN at the subset - both marginal trips
                // retire and the SAM anchor re-closes. The ship SAM's Pk and the Red kill rate -
                // the two trips that sat within 1-6% of their edges since the flight-behavior
                // arc (sampling scatter on a fifth of the sample) - both climb back inside their
                // bands (the G-capped package evasion + the accounting fix's reclassified
                // mission kills reshape the slice's air-side attrition just enough), and the ship
                // SAM's Pk drops back under the published 0.057 anchor ceiling (the anchor that
                // re-opened 5.5% over at the seeker fix's re-derivation closes again). The leg's
                // character holds: exactly one hull per battle (20/20), the AGM-84D tally fixed
                // geometry. This is the matrix's most stable leg at the subset - the nightly run
                // is the authority, and it holds clean there too. Re-derived from this run's
                // found set (never hand-edited).
                Guards: [],
                Anchors: []),
        };
}