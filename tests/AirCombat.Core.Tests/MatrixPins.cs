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
                // The three Pk anchors stay below the 0.1 floor (decision point 2: known-gap
                // canaries — the expired-short energy budget + the terminal Pk roll are the
                // limiters): AIM-9X 0.05114, R-73 0.01665, R-27 0 (0 kills / 711 shots). The
                // AIM-120D anchor CLOSED at the Phase 5 epoch (0.12897 — the F1–F4 endgame
                // work lifted it over the floor; F3's carry-over resolved). The guard is clean
                // at the epoch baseline (the re-derived bands absorb the improvements): the
                // R-27 keeps its one damaging hit (1 of 711 shots, 0 kills), though it is dead
                // again at the 20-seed subset (the dynamics-dependence the C1/C2/C7 chronicle
                // documents).
                Anchors:
                [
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
                // The three missile Pk anchors stay below the 0.1 floor (decision point 2:
                // known-gap canaries): AIM-9X 0.05802, R-73 0.01586, R-77 0.03815. The
                // AIM-120D anchor CLOSED at the Phase 5 epoch (0.15633 — the F1–F4 endgame
                // work lifted it over the floor). The guard is clean at the epoch baseline
                // (the re-derived bands absorb the improvements: the Red kill rate 1.04 and
                // the AIM-120D/R-77/R-73 Pks all sit inside the new bands).
                Anchors:
                [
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
            // PR gate stops being a signal. The found sets below are the measurement
            // (never hand-edited). The Phase 5 epoch boundary (F5) has since re-measured
            // both cadences and the bands together (decision point 1); the entries below
            // are that boundary's 20-seed re-derivation.
            [(PrSubsetSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // Phase 5 epoch (20 seeds): the sixteenth band re-derivation absorbs the
                // F-track's improvements — the Blue kill rate, the AIM-120D / AIM-9X Pks, and
                // the Red kill rate all sit inside the new bands, so the guard set shrinks to
                // the two genuine 20-seed residuals: the R-73 (IR) Pk dips under its
                // (re-centered) floor (0.00966, 2/207 — a low-count weapon at a fifth of the
                // sample) and the R-27 is a dead weapon again (145 shots, 0 damaging hits —
                // the C1/C2/C7 dynamics-dependence; it is alive at 100 seeds, where its one
                // damaging hit keeps the guard silent). The anchor set is unchanged (AIM-9X,
                // R-27, R-73 open — the terminal Pk roll + the expired-short energy budget;
                // decision point 2 known-gap canaries). Re-derived from this run's found set
                // (the epoch-boundary measurement, never hand-edited).
                Guards: ["Dead weapon (R-27)", "Pk (R-73)"],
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
                // Phase 5 epoch (20 seeds): the sixteenth band re-derivation absorbs the
                // F-track's improvements — the AIM-120D / R-73 / R-77 Pks and the Red kill
                // rate all sit inside the new bands, so the guard set is clean (the 100-seed
                // picture's AIM-120D closure holds at the subset too). The anchor set is
                // unchanged (AIM-9X, R-73, R-77 open — the terminal Pk roll + the expired-short
                // energy budget; decision point 2 known-gap canaries). Re-derived from this
                // run's found set (the epoch-boundary measurement, never hand-edited).
                Guards: [],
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
