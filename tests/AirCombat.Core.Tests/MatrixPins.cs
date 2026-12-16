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
/// where the guard still fires), and the subset carries the additional sampling residuals
/// a fifth of the sample produces (a kill rate outside a +/-20% band on a seed slice, a
/// low-count weapon's Pk past a band edge); that is why the subset pins are measured
/// separately and the nightly baseline is the one that gates a merge at the epoch boundary.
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
                // Pilot-smoothing epoch (100 seeds): the guard set goes EMPTY - the
                // epoch's one genuine residual retires. The R-27 lands its first kill on
                // the smoothed dynamics (1/735 - the C1/C2/C7/I1 dead-weapon run ends at
                // this cadence; it is dead again at the 20-seed subset, where the subset's
                // pins carry the trip). Everything else the reshuffle moves is absorbed by
                // the re-derivation: the leg moves 364/86 -> 333/90 (ratio 4.23 -> 3.7,
                // decisive ends 56 -> 58) and every banded quantity sits inside its
                // re-centered band.
                Guards: [],
                // The three Pk anchors stay below the 0.1 floor (decision point 2:
                // known-gap canaries - the expired-short energy budget + the terminal Pk
                // roll are the limiters): AIM-9X 0.05488 (36/656), R-73 0.01604 (9/561),
                // R-27 0.00136 (1 kill / 735 shots - the anchor still sees a near-dead
                // weapon). The AIM-120D anchor stays CLOSED with more margin than the
                // Track I baseline (0.11371 vs 0.10359 - the smoothed pilots fly cleaner
                // shots). Re-derived from this run's found set (never hand-edited).
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            // Spitfire Mk IX vs Bf 109 G-6 (WWII dogfight), guns only.
            [(FullSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                Guards: [],
                // Pilot-smoothing epoch (100 seeds): the set is unchanged from Track I -
                // the epoch narrows the leg's edge (362/208 -> 322/232, ratio 1.74 ->
                // 1.39, still near-parity) without moving any failing set, and the
                // attrition split reshapes the way it shapes every leg (crashes 321/163,
                // landings 64/278 - the G-moderated flight). The TTFK 54.6 s stays below
                // the 1-minute floor (pass-geometry limited, not damage limited); the gun
                // Pk anchor is closed (0.00141 - ~711 rounds/kill, 554/394032, inside the
                // published spread - the epoch's stable gun platform lifts it from 0.00116
                // without leaving the spread). Re-derived from this run's found set (never
                // hand-edited).
                Anchors: ["Anchor median time-to-first-kill"]),

            // F-22 vs Su-35S (stealth BVR).
            [(FullSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                Guards: [],
                // Pilot-smoothing epoch (100 seeds): the guard stays clean (the leg moves
                // 464/115 -> 441/123, ratio 4.03 -> 3.59; every Pk and kill rate sits
                // inside its re-centered band). The anchor set loses one - the epoch's
                // headline closure: the AIM-9X anchor CLOSES (0.1188, 91/766 - over the
                // 0.1 floor; the first known-gap closure since decision point 2: the
                // smoothed pilots hold the launch envelope long enough for the IR fight to
                // connect). The other two stay below the floor (decision point 2 known-gap
                // canaries): R-73 0.01274 (14/1099 - its largest loss class is the 448
                // decoyed), R-77 0.04127 (61/1478). The AIM-120D anchor stays CLOSED
                // (0.1488, 168/1129). Re-derived from this run's found set (never
                // hand-edited).
                Anchors:
                [
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            // F-15EX strike package vs the SAM network (the C4/C5 SEAD leg).
            [(FullSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                // Pilot-smoothing epoch (100 seeds): the guard stays clean - and the
                // AGM-88E's salvo overkill stays exempt two ways now: the C5 TargetLost
                // exemption (every shot lost its launch designation to a sibling kill) AND
                // the kills themselves (the epoch baseline's E kills three times - 3/1600;
                // the Track I baseline killed once). The leg's character is the matrix's
                // most stable (0 kills, 100 sites destroyed, 0 aircraft lost); what moves
                // is the endgame timing: landings 286 -> 600 (the dry-wing RTB now
                // completes for most jets).
                Guards: [],
                // The AGM-88C Pk (0.06063, 97/1600) is below the Desert Storm HARM floor
                // (0.2) - the per-shot dilution gap; the SAM anchor is unmeasurable (the
                // stand-off salvo kills the battery before it fires - a documented gap).
                // Re-derived from this run's found set (the set is unchanged from Track I -
                // re-measured, not assumed).
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            // F/A-18F strike package vs surface group (the I2 naval-strike leg).
            [(FullSeeds, CanonicalEngagements.Fa18FvSurfaceGroup.Name)] = new(
                // Pilot-smoothing epoch (100 seeds): the leg holds its I2 character -
                // exactly one hull per battle (100/100; the whole 16-round salvo commits
                // on the nearest hull, the rest dies on the corpse: 1 454 of the 1 600
                // gate-predicted shots expire short) - and the guard stays clean. The
                // epoch reshapes the cost side slightly: the ship-SAM attrition eases
                // 3.34 -> 3.22 jets/battle (322/6264) and the endgame timing moves (TTFK
                // 411.8 -> 398.7 s, crashes 12 -> 18, landings 87 -> 95; 0W/94L/6T). The
                // AGM-84D tally is byte-identical to the I1 baseline (100/1600 - every
                // damaging hit sinks, Damaging = Kills = 100: the lethal radius equals the
                // 30 m proximity fuze, so no AShM wound class exists; the dilution is the
                // 1 454-shot short-expiry tail): the salvo's geometry is fixed and the
                // epoch does not move it.
                Guards: [],
                // The SAM anchor CLOSES at the nightly cadence (0.0514 in [0.009, 0.057] -
                // the ship SAM is the same generic "SAM" catalog type the Vietnam anchor
                // describes, engaging the same target class); the AGM-84D is banded, not
                // anchored (the Falklands n=5 quantity ambiguity - documented qualitatively,
                // not bent into a range). The leg's one anchor holds: the set is empty.
                // Re-derived from this run's found set (never hand-edited).
                Anchors: []),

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
            // both cadences and the bands together (decision point 1); the entries below
            // are that boundary's 20-seed re-derivation.
            [(PrSubsetSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // Pilot-smoothing epoch (20 seeds): the guard set keeps the R-27's
                // dead-weapon trip (150 shots, 0 damaging hits - dead at the subset only;
                // the 100-seed authority's first kill, 1/735, silences it at nightly) and
                // the low-count IR residuals - the R-73 (1/99, 0.0101) dips under its
                // re-centered floor (0.01283) exactly as the Track I slice's 1/207 did, a
                // fifth of the sample on a handful of kills - and the AIM-9X (5/138,
                // 0.03623) swings under its re-centered floor (0.0439) where the
                // authority's 0.05488 sits inside (sampling scatter; the nightly run is
                // the authority). The anchor set is unchanged: the AIM-120D anchor remains
                // a subset-scatter re-open (around the authority's 0.11371, which closes
                // the >=0.1 floor; the F3/F4 subset-scatter precedent) on top of the three
                // unchanged known-gap canaries (AIM-9X, R-27, R-73). Re-derived from this
                // run's found set (the epoch-boundary measurement, never hand-edited).
                Guards: ["Dead weapon (R-27)", "Pk (AIM-9X)", "Pk (R-73)"],
                Anchors:
                [
                    "Anchor Pk (AIM-120D)",
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                // Pilot-smoothing epoch (20 seeds): the guard set goes EMPTY - the Track I
                // slice's Blue-kill-rate residual (4.45 over the 4.344 ceiling) retires:
                // the epoch narrows the leg's Blue edge and the re-centered band absorbs
                // the slice. The anchor set loses one too - the kill-ratio anchor CLOSES
                // at the subset (the epoch narrows the ratio toward the authority's 1.39;
                // the I1-era slice had opened it around the 2.0 ceiling - sampling scatter,
                // the nightly run is the authority). What remains is the leg's one known-gap
                // anchor: the TTFK, 50.8 s under the 1-minute floor (pass-geometry limited;
                // decision point 2). Re-derived from this run's found set (the
                // epoch-boundary measurement, never hand-edited).
                Guards: [],
                Anchors: ["Anchor median time-to-first-kill"]),

            [(PrSubsetSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // Pilot-smoothing epoch (20 seeds): the guard set reshuffles - the Track I
                // slice's kill-rate residuals retire (the re-centered bands absorb them)
                // and three low-count Pk swings take their place, a fifth of the sample on
                // a handful of kills: the AIM-120D (41/229, 0.17904) lands 0.3% over its
                // re-centered ceiling (0.17857), the R-73 (4/236, 0.01695) 10.9% over its
                // ceiling (0.01529), and the AIM-9X (16/169, 0.09467) 0.4% under its floor
                // (0.09504) - the authority's 0.1188 closes that band comfortably. The
                // anchor set is unchanged (AIM-9X, R-73, R-77 open): the AIM-9X anchor
                // stays a subset-scatter open (the slice's 0.09467 - 16/169 - under the 0.1
                // floor where the authority's 0.1188 closes it; the F3/F4 subset-scatter
                // precedent - the nightly run is the authority), R-73 and R-77 the unchanged
                // known-gap canaries. Re-derived from this run's found set (the
                // epoch-boundary measurement, never hand-edited).
                Guards: ["Pk (AIM-120D)", "Pk (AIM-9X)", "Pk (R-73)"],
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
                // at the boundary, unchanged.
                Guards: [],
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            [(PrSubsetSeeds, CanonicalEngagements.Fa18FvSurfaceGroup.Name)] = new(
                // Pilot-smoothing epoch (20 seeds): the guard is clean - the same character
                // as the nightly authority (exactly one hull per battle, 20/20; the AGM-84D
                // tally is fixed geometry - the authority's 100/1600 is byte-identical
                // across the epoch and the slice's sits inside the unchanged band; the
                // re-centered bands absorb the slice's attrition and TTFK).
                Guards: [],
                // The SAM anchor CLOSES at the subset too - the epoch's reshuffle pulls the
                // slice inside the Vietnam spread (the I1-era 0.0575 slice-open, 0.8% over
                // the 0.057 ceiling, is gone; the nightly authority's 0.0514 closes it and
                // now the subset follows - both cadences agree, the set is empty). Re-derived
                // from this run's found set (never hand-edited).
                Anchors: []),
        };
}