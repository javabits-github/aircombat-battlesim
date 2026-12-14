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
/// measured and pinned on its own. Since I1 the R-27 is a dead weapon at <i>both</i>
/// cadences (the Track I epoch's one guard failure - pinned in both tables), and the
/// subset carries the additional sampling residuals a fifth of the sample produces (a
/// kill rate outside a +/-20% band on a seed slice, a low-count weapon's Pk over its
/// ceiling); that is why the subset pins are the wider set and the nightly baseline is
/// the one that gates a merge at the epoch boundary. A set that differs between the two
/// cadences is <i>statistics</i>, not a regression - the nightly run is the authority.</para>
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
                // Track I epoch (100 seeds): the I1 location roll + subsystem damage
                // reshape the endgame - the guard set gains the epoch's one genuine
                // failure, the R-27 dead-weapon trip (785 shots, 0 damaging hits; its one
                // F5 damaging hit did not survive the I1 RNG reshuffle - the C1/C2/C7
                // dynamics-dependence, now at both cadences). Everything else the reshuffle
                // moves is absorbed by the re-derivation: the AIM-120D / AIM-9X / R-73 Pks
                // and the kill rates all sit inside the re-centered bands.
                Guards: ["Dead weapon (R-27)"],
                // The three Pk anchors stay below the 0.1 floor (decision point 2: known-gap
                // canaries - the expired-short energy budget + the terminal Pk roll are the
                // limiters): AIM-9X 0.0653, R-73 0.01005, R-27 0 (0 kills / 785 shots). The
                // AIM-120D anchor stays CLOSED at the epoch baseline, marginally (0.10359 -
                // the I1 reshuffle costs it ~20% from 0.12897, but it stays over the 0.1
                // floor; the band floor sits below the anchor floor now).
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            // Spitfire Mk IX vs Bf 109 G-6 (WWII dogfight), guns only.
            [(FullSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                Guards: [],
                // The TTFK 57.8 s stays below the 1-minute floor (pass-geometry limited,
                // not damage limited); the gun Pk anchor is closed (0.00116 - ~864
                // rounds/kill, inside the published spread). I1 couples to this leg only
                // through the gun (a round now rolls a subsystem location too): the kills
                // move by one (363/208 -> 362/208) and the attrition split shifts
                // systematically (crashes 346/130 -> 320/115, landings 98/233 -> 117/268 -
                // the fuel burn rides the live thrust, so a gun-wounded engine sips less).
                Anchors: ["Anchor median time-to-first-kill"]),

            // F-22 vs Su-35S (stealth BVR).
            [(FullSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                Guards: [],
                // The three missile Pk anchors stay below the 0.1 floor (decision point 2:
                // known-gap canaries): AIM-9X 0.05798, R-73 0.01677, R-77 0.03725. The
                // AIM-120D anchor stays CLOSED at the epoch baseline (0.15324 - the I1
                // reshuffle barely touches it). The guard is clean at the epoch baseline:
                // the I1 reshuffle moves the leg (440/104 -> 464/115, the decisive ends
                // ease 27 -> 19, mission kills appear - crashes 0/0 -> 12/9) but every Pk
                // and kill rate sits inside the re-centered bands.
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            // F-15EX strike package vs the SAM network (the C4/C5 SEAD leg).
            [(FullSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                // The guard is clean: every band holds; the AGM-88E's salvo overkill stays
                // exempt (the TargetLost exemption, C5 - and at the epoch baseline one of
                // its 1600 shots kills, which keeps it silent either way).
                Guards: [],
                // The AGM-88C Pk (0.0619) is below the Desert Storm HARM floor (0.2) -
                // the per-shot dilution gap; the SAM anchor is unmeasurable (the
                // stand-off salvo kills the battery before it fires - a documented gap).
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            // F/A-18F strike package vs surface group (the I2 naval-strike leg).
            [(FullSeeds, CanonicalEngagements.Fa18FvSurfaceGroup.Name)] = new(
                // Track I epoch (100 seeds): the leg's first measurement - the guard is
                // clean. The salvo's economics (exactly one hull per battle, 100/100 -
                // the whole 16-round salvo commits on the nearest hull, the rest dies on
                // the corpse) and the ship-SAM attrition (3.34 jets/battle, 334/6125)
                // both sit inside their first-measurement +/-20% bands, as do the AGM-84D
                // Pk (0.0625 - every damaging hit sinks, Damaging = Kills = 100: the
                // lethal radius equals the 30 m proximity fuze, so no AShM wound class
                // exists; the dilution is the 1 467-shot short-expiry tail) and the
                // ship SAM Pk (0.0545). No dead
                // weapon (both weapons kill). The TTFK band (411.8 s median - the first
                // kill is an aircraft kill: the ship-SAM attrition) holds. Re-derived
                // from this run's found set (never hand-edited).
                Guards: [],
                // The SAM anchor CLOSES at the nightly cadence (0.0545 ∈ [0.009, 0.057] -
                // the ship SAM is the same generic "SAM" catalog type the Vietnam anchor
                // describes, engaging the same target class); the AGM-84D is banded, not
                // anchored (the Falklands n=5 quantity ambiguity - documented qualitatively,
                // not bent into a range). The leg's one anchor holds: the set is empty.
                Anchors: []),

            // --- The PR subset (20 seeds: 1000-1019) ---------------------------------
            // These are the same measurement at a fifth of the sample, so the subset is
            // coarser than the nightly baseline: its found sets carry 20-battle sampling
            // scatter around the 100-seed picture - a low-count weapon's Pk swinging past
            // its band on a handful of kills, a kill rate landing outside a +/-20% band on
            // a Blue-leaning seed slice, the R-27's dead-weapon trip (the
            // dynamics-dependence the C1/C2/C7 chronicle documents - dead at both
            // cadences since I1), and the WWII leg's kill-ratio anchor (sampling-sensitive
            // around the 2.0 ceiling). Pinning them keeps the subset a deterministic
            // exact-set check.
            //
            // Re-derived mid-epoch for F1 (2026-12-12) - a deliberate deviation from G1's
            // "stale by design until the epoch boundary": the plan's organizing principle 2
            // names the merge signal for a mid-epoch behavior-changing commit as the fast
            // suite + golden + canaries, and since J5 the canaries job *is* the 20-seed
            // subset - so the subset pins stay current per behavior-changing unit, or the
            // PR gate stops being a signal. The found sets below are the measurement
            // (never hand-edited). The Track I epoch boundary (I1) has since re-measured
            // both cadences and the bands together (decision point 1); the entries below
            // are that boundary's 20-seed re-derivation.
            [(PrSubsetSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // Track I epoch (20 seeds): the seventeenth band re-derivation absorbs the
                // I1 reshuffle - the guard set is the same two genuine residuals the F5
                // subset carried: the R-73 (IR) Pk dips under its (re-centered) floor
                // (0.00483, 1/207 - a low-count weapon at a fifth of the sample) and the
                // R-27 is a dead weapon (168 shots, 0 damaging hits - dead at both
                // cadences since I1; the C1/C2/C7 dynamics-dependence). The AIM-9X (8/153,
                // 0.05229) sits a hair above its re-centered floor - in band, the guard
                // silent. The anchor set gains one: the AIM-120D anchor RE-OPENS at the
                // subset (0.09744, 19/195 - sampling scatter around the 100-seed
                // authority's 0.10359, which closes the >=0.1 floor; the F3/F4 subset-
                // scatter precedent - the nightly run is the authority) on top of the three
                // unchanged (AIM-9X, R-27, R-73 - the terminal Pk roll + the expired-short
                // energy budget; decision point 2 known-gap canaries). Re-derived from this
                // run's found set (the epoch-boundary measurement, never hand-edited).
                Guards: ["Dead weapon (R-27)", "Pk (R-73)"],
                Anchors:
                [
                    "Anchor Pk (AIM-120D)",
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                // Track I epoch (20 seeds): the guard set gains one sampling residual -
                // the Blue kill rate (4.45) lands over its re-centered ceiling (4.344 -
                // a Blue-leaning seed slice at a fifth of the sample; the 100-seed
                // authority's 3.62 sits inside the band). The anchor set is unchanged (the
                // kill-ratio anchor - sampling-sensitive around the 2.0 ceiling - and the
                // TTFK, the leg's one known-gap anchor under decision point 2). Re-derived
                // from this run's found set (the epoch-boundary measurement, never
                // hand-edited).
                Guards: ["Blue kill rate"],
                Anchors: ["Anchor kill ratio", "Anchor median time-to-first-kill"]),

            [(PrSubsetSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // Track I epoch (20 seeds): the guard set gains two sampling residuals -
                // the Red kill rate (1.4) over its re-centered ceiling (1.38) and the R-73
                // Pk (0.02214, 6/271) over its re-centered ceiling (0.02013) - both a
                // fifth of the sample swinging past the bands the 100-seed authority
                // (464/115, R-73 0.016773) re-centered. The anchor set is unchanged
                // (AIM-9X, R-73, R-77 open - the terminal Pk roll + the expired-short
                // energy budget; decision point 2 known-gap canaries). Re-derived from this
                // run's found set (the epoch-boundary measurement, never hand-edited).
                Guards: ["Red kill rate", "Pk (R-73)"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                Guards: [],
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            [(PrSubsetSeeds, CanonicalEngagements.Fa18FvSurfaceGroup.Name)] = new(
                // Track I epoch (20 seeds): the guard is clean - the same character as the
                // nightly authority (exactly one hull per battle, 20/20; the AGM-84D Pk is
                // identical at 0.0625 - the salvo's geometry is fixed; the Red kill rate
                // 3.55 and the TTFK 433.3 s sit inside their +/-20% bands; the ship SAM Pk
                // 0.0575 - 71/1235 - inside its band too).
                Guards: [],
                // The SAM anchor opens by 0.8% at the subset (0.05749 over the 0.057
                // ceiling - sampling scatter on a fifth of the sample; the nightly
                // authority's 0.0545 closes it; the AIM-120D subset-scatter precedent -
                // the nightly run is the authority). Re-derived from this run's found
                // set (never hand-edited).
                Anchors: ["Anchor Pk (SAM)"]),
        };
}
