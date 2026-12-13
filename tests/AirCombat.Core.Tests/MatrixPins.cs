using System.Globalization;
using AirCombat.Core.Validation;

namespace AirCombat.Core.Tests;

/// <summary>
/// The validation-matrix pins per cadence (J5): the <b>PR subset</b> (20 seeds) and the
/// <b>full baseline</b> (100 seeds). The tests do not hardcode either set — the matrix
/// class asks this table, which is keyed by seed count, and the seed count comes from
/// <c>AIRCOMBAT_MATRIX_SEEDS</c> (default: the full baseline).
///
/// <para><b>Why two sets.</b> The PR gate runs a fixed 20-seed slice of the documented
/// 100-seed baseline (seeds 1000–1019). The slice is deterministic, so its aggregate —
/// and therefore its failing guard/anchor set — is a fixed value; but a 20-battle sample
/// is a coarser instrument than 100, so the two sets are not interchangeable and each is
/// measured and pinned on its own. At 100 seeds the F-16vMiG-29 and F-22vSu35 guards are
/// clean and every 20-seed-only dead-weapon trip is sampling noise from the smaller
/// sample; that is why the subset pins are the wider set and the nightly baseline is the
/// one that gates a merge at the epoch boundary. A set that differs between the two
/// cadences is <i>statistics</i>, not a regression — the nightly run is the authority.</para>
///
/// <para><b>Re-derivation.</b> Both tables are measured at an epoch boundary, exactly like
/// <see cref="ValidationBands"/>: the run prints the found sets in the failure message, so
/// a legitimate model change is re-pinned from the measurement, never edited by hand. The
/// mid-epoch CI policy applies unchanged — the subset job is informational between epochs.
/// </para>
/// </summary>
internal static class MatrixPins
{
    /// <summary>The documented 100-seed baseline (the nightly/pre-release cadence).</summary>
    public const int FullSeeds = ValidationMatrix.DefaultSeeds;

    /// <summary>The fixed 20-seed PR subset (seeds 1000–1019 — the first fifth of the baseline).</summary>
    public const int PrSubsetSeeds = 20;

    /// <summary>The seed count this run's pins were derived at — <c>AIRCOMBAT_MATRIX_SEEDS</c>, default 100.</summary>
    public static int Seeds { get; } = Parse(Environment.GetEnvironmentVariable("AIRCOMBAT_MATRIX_SEEDS"));

    /// <summary>
    /// One cadence's pinned failing set for one engagement: the regression-guard checks
    /// (<see cref="ValidationMatrix.Check"/>) and the external-anchor checks
    /// (<see cref="ValidationMatrix.CheckAnchors"/>). Empty = the cadence is clean.
    /// </summary>
    public sealed record Pin(string[] Guards, string[] Anchors);

    /// <summary>
    /// Parse <c>AIRCOMBAT_MATRIX_SEEDS</c>. Only the two documented cadences have pins —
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
                Guards: [],
                // The four Pk anchors stay below the 0.1 floor (the terminal Pk roll, the
                // plan's F-track): AIM-120D 0.0897, AIM-9X 0.04421, R-73 0.01274, R-27 0
                // (0 kills / 695 shots). The guard is clean at the epoch baseline: the
                // R-27 keeps its two damaging hits (2 of 695 shots, 0 kills), though it
                // is dead again at the 20-seed subset (the dynamics-dependence the
                // C1/C2/C7 chronicle documents).
                Anchors:
                [
                    "Anchor Pk (AIM-120D)",
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            // Spitfire Mk IX vs Bf 109 G-6 (WWII dogfight), guns only.
            [(FullSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                Guards: [],
                // The TTFK 58.5 s stays below the 1-minute floor (pass-geometry limited,
                // not damage limited); the gun Pk anchor is closed (0.00117 — ~857
                // rounds/kill, inside the published spread).
                Anchors: ["Anchor median time-to-first-kill"]),

            // F-22 vs Su-35S (stealth BVR).
            [(FullSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                Guards: [],
                // The four missile Pk anchors stay below the 0.1 floor: AIM-120D 0.09652,
                // AIM-9X 0.05913, R-73 0.00962, R-77 0.02664.
                Anchors:
                [
                    "Anchor Pk (AIM-120D)",
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            // F-15EX strike package vs the SAM network (the C4/C5 SEAD leg).
            [(FullSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                // The guard is clean: every band holds; the AGM-88E's salvo overkill stays
                // exempt (the TargetLost exemption, C5 — and at the epoch baseline one of
                // its 1600 shots kills, which keeps it silent either way).
                Guards: [],
                // The AGM-88C Pk (0.0619) is below the Desert Storm HARM floor (0.2) —
                // the per-shot dilution gap; the SAM anchor is unmeasurable (the
                // stand-off salvo kills the battery before it fires — a documented gap).
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),

            // --- The PR subset (20 seeds: 1000–1019) ---------------------------------
            // These are the same measurement at a fifth of the sample, so the subset is
            // coarser than the nightly baseline: its found sets carry 20-battle sampling
            // scatter around the 100-seed picture — a low-count weapon's Pk swinging past
            // its band on a handful of kills, the R-27's dead-weapon trip (the
            // dynamics-dependence the C1/C2/C7 chronicle documents — it is alive at 100
            // seeds), and the WWII leg's kill-ratio anchor (2.11 at 20 seeds vs 1.75 at
            // 100 — the near-parity edge is sampling-sensitive around the 2.0 ceiling).
            // Pinning them keeps the subset a deterministic exact-set check.
            //
            // Re-derived mid-epoch for F1 (2026-12-12) — a deliberate deviation from G1's
            // "stale by design until the epoch boundary": the plan's organizing principle 2
            // names the merge signal for a mid-epoch behavior-changing commit as the fast
            // suite + golden + canaries, and since J5 the canaries job *is* the 20-seed
            // subset — so the subset pins stay current per behavior-changing unit, or the
            // PR gate stops being a signal. The found sets below are that re-derivation's
            // measurement (never hand-edited). The 100-seed table and the bands stay
            // deferred to the Phase 5 epoch boundary (decision point 1), the nightly
            // included; this entry's 100-seed counterpart is re-measured with them.
            [(PrSubsetSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // F4 (2026-12-12, 20 seeds): countermeasure discrimination replaces the flat
                // burst roll with per-seeker physics — flare seduction (aspect × altitude ×
                // thrust × burst count) for the IR types, the chaff-cloud centroid competition
                // (with the active seeker's ECCM) for the radar types — so every missile's
                // decoy probability moves and the Pk / kill rates re-shape with it. The guard
                // set grows by two: the R-73 (IR) dips under its band floor (0.00966, 2/207)
                // and the Red kill rate climbs over its ceiling (1.15 vs 1.14 — the re-shaped
                // merge favors Red). The Blue kill rate stays over its ceiling (3.85 vs
                // 3.732), the AIM-120D (ARH) stays over its ceiling (0.14211, 27/190), the
                // AIM-9X (IR) stays over its ceiling (0.06081, 9/148), and the R-27 stays dead
                // (145 shots, 0 damaging hits — the C1/C2/C7 dynamics-dependence). The anchor
                // set is unchanged (AIM-9X, R-27, R-73 open — the terminal Pk roll). Re-derived
                // from this run's found set (the F-track mid-epoch convention; the 100-seed
                // table + bands stay deferred to the Phase 5 epoch boundary).
                Guards: ["Blue kill rate", "Dead weapon (R-27)", "Pk (AIM-120D)", "Pk (AIM-9X)", "Pk (R-73)", "Red kill rate"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                Guards: [],
                Anchors: ["Anchor kill ratio", "Anchor median time-to-first-kill"]),

            [(PrSubsetSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // F4 (2026-12-12, 20 seeds): countermeasure discrimination re-shapes this
                // leg's decoy outcomes. The AIM-9X (IR) falls back into its band (0.05381,
                // 12/223) — its guard clears — but drops under the 0.1 anchor floor, so its
                // anchor re-opens (the flare-seduction model moves the IR decoy rate enough
                // to shift the terminal Pk). The AIM-120D (ARH) climbs over its band ceiling
                // (0.14976, 31/207 — the active seeker's ECCM trims its chaff decoy rate),
                // taking the AIM-9X's place in the guard set. The R-77 (0.03636, 10/275) and
                // the R-73 (0.01556, 4/257 — over its ceiling now, not under its floor as at
                // F3) stay over their ceilings; the Red kill rate stays over its ceiling
                // (0.85 vs 0.816 — the first-fifth seed slice is Red-kill-heavy). The anchor
                // set widens to AIM-9X + R-73 + R-77. Re-derived from this run's found set
                // (the F-track mid-epoch convention; the 100-seed table + bands stay deferred
                // to the Phase 5 epoch boundary).
                Guards: ["Pk (AIM-120D)", "Pk (R-73)", "Pk (R-77)", "Red kill rate"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-73)",
                    "Anchor Pk (R-77)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.F15ExvSamNetwork.Name)] = new(
                Guards: [],
                Anchors: ["Anchor Pk (AGM-88C)", "Anchor Pk (SAM)"]),
        };
}
