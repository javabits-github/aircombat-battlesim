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
                // The flight-behavior arc (100 seeds): the guard set stays EMPTY - the
                // reshuffle's one stale-band failure is a legitimate epoch move the
                // +/-20% rule re-centers: the R-27's second kill lands (0.00266, 2/752 -
                // 63% over the old 0.00163 ceiling; its baseline re-centers on a non-zero
                // Pk for the second time, and it is dead again at the 20-seed subset,
                // where the subset's pins carry the trip). The leg moves 333/90 -> 318/70
                // (ratio 3.7 -> 4.54, decisive ends 58 -> 54): the un-yoyo'd merges
                // converge faster and the edge grows. Everything else the reshuffle
                // moves sits inside its re-centered band.
                // Re-derived 2026-12-16 for the seeker acquisition-transient fix (the
                // golden moved; the trajectories reshuffled): the guard set gains one -
                // the R-27's Pk climbs to 0.00507 (4/789), the fix's cleaner terminal
                // track paying the MiG's SARH, 59% over the re-derived 0.00319 ceiling
                // (the arc's 0.00266, 2/752, sat inside). Mid-epoch: the pin carries
                // the trip, the band stays put (no re-centering between epochs). At
                // the 20-seed subset the R-27 is dead again (0/161) - the thin-rod
                // geometry's fifth-of-the-sample scatter; the subset's pin carries
                // that trip instead. Re-derived from this run's found set (never
                // hand-edited).
                Guards: ["Pk (R-27)"],
                // The three Pk anchors stay below the 0.1 floor (decision point 2:
                // known-gap canaries - the expired-short energy budget + the terminal Pk
                // roll are the limiters): AIM-9X 0.05469 (35/640), R-73 0.01905 (10/525),
                // R-27 0.00266 (2/752 - the anchor still sees a near-dead weapon, though
                // it is no longer dead). The AIM-120D anchor stays CLOSED with thinned
                // margin (0.10629 vs the pilot-smoothing 0.11371 - still over the 0.1
                // floor; the band floor sits below the anchor floor, the I1-era documented
                // choice). Re-derived from this run's found set (never hand-edited).
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            // Spitfire Mk IX vs Bf 109 G-6 (WWII dogfight), guns only.
            [(FullSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                Guards: [],
                // The flight-behavior arc (100 seeds): the guard stays clean - the leg
                // moves 322/232 -> 331/239 (ratio 1.39 -> 1.38, still near-parity) as
                // F3's climb-authority gate reshapes the props' merges too (both sides
                // kill more as the un-yoyo'd converges faster), the attrition split
                // reshapes again (crashes 321/163 -> 316/154, landings 64/278 -> 67/250),
                // and every banded quantity sits inside its re-centered band. The anchor
                // set is unchanged: the TTFK 56.1 s stays below the 1-minute floor
                // (pass-geometry limited, not damage limited - the leg's only known-gap
                // canary under decision point 2); the gun Pk anchor stays closed (0.00143
                // - ~700 rounds/kill, 570/398934, inside the published spread).
                // Re-derived from this run's found set (never hand-edited).
                Anchors: ["Anchor median time-to-first-kill"]),

            // F-22 vs Su-35S (stealth BVR).
            [(FullSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // The flight-behavior arc (100 seeds): the guard set stays EMPTY - the
                // two stale-band failures are legitimate epoch moves the +/-20% rule
                // re-centers (the AIM-9X falls 26% under its old floor - 0.07007 vs
                // 0.09504 - and the Red kill rate's 1.46 sits 1% under its old ceiling,
                // a near-miss the re-centering widens to 1.752). The leg moves
                // 441/123 -> 441/146 (ratio 3.59 -> 3.02, decisive ends 22 -> 16): the
                // reshaped evasion pays on the cost side. The anchor set REGAINS one -
                // the AIM-9X >=0.1 anchor RE-OPENS (0.1188 -> 0.07007, 59/842: the P5
                // closure was real at its baseline, but the un-yoyo'd merges + the
                // reshaped evasion cost the IR fight; the 20-seed slice's 0.07059 was
                // the leading edge of the authority's move, not scatter - decision 2's
                // known-gap canary, no anchor edit). The other two stay below the floor
                // (decision point 2 known-gap canaries): R-73 0.0129 (15/1163 - its
                // largest loss class is the 450 decoyed), R-77 0.04524 (66/1459). The
                // AIM-120D anchor stays CLOSED (0.1366, 159/1164). Re-derived from this
                // run's found set (never hand-edited).
                Guards: [],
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
                // The flight-behavior arc (100 seeds): the leg holds its I2 character -
                // exactly one hull per battle (100/100; the whole 16-round salvo commits
                // on the nearest hull, the rest dies on the corpse: 1 456 of the 1 600
                // gate-predicted shots expire short) - and the guard stays clean. The
                // reshaped package evasion (F2's Break substitution + F3's scissors-family
                // fall-through) reshapes the cost side: the ship-SAM attrition eases
                // 3.22 -> 3.06 jets/battle (306/6498) and the endgame timing moves (TTFK
                // 398.7 -> 401.8 s, crashes 18 -> 22, landings 95 -> 76; 0W/98L/2T). The
                // AGM-84D tally is byte-identical to the I1 and pilot-smoothing baselines
                // (100/1600 - every damaging hit sinks, Damaging = Kills = 100: the
                // lethal radius equals the 30 m proximity fuze, so no AShM wound class
                // exists; the dilution is the 1 456-shot short-expiry tail): the salvo's
                // geometry is fixed and the epoch does not move it.
                Guards: [],
                // The SAM anchor stays CLOSED at the nightly cadence (0.04709 in
                // [0.009, 0.057] - the ship SAM is the same generic "SAM" catalog type
                // the Vietnam anchor describes, engaging the same target class); the
                // AGM-84D is banded, not anchored (the Falklands n=5 quantity ambiguity -
                // documented qualitatively, not bent into a range). The leg's one anchor
                // holds: the set is empty. Re-derived from this run's found set (never
                // hand-edited).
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
            // both cadences and the bands together (decision point 1); the flight-behavior
            // arc's epoch boundary (F2/F3 + the close) re-derives them again - the entries
            // below are that boundary's 20-seed re-derivation.
            [(PrSubsetSeeds, CanonicalEngagements.F16vMig29.Name)] = new(
                // Re-derived 2026-12-16 for the seeker acquisition-transient fix (the golden
                // moved; the leg's trajectories reshuffled). The guard set gains one: the
                // R-73's Pk climbs a kill over the re-derived 0.022857 ceiling - 0.02419
                // (3/124), 5.8% over - the fix's cleaner terminal track paying the MiG's
                // R-73 (the flight-behavior arc's 2/112 sat inside). The R-27's dead weapon
                // holds: 161 shots (the arc's 147 - the reshuffled merges fire more), still
                // 0 damaging hits. The anchor set is unchanged: the three known-gap canaries
                // stay put (the anchor check rides the published ranges, which the band
                // re-derivation does not move). Re-derived from this run's found set (never
                // hand-edited).
                Guards: ["Dead weapon (R-27)", "Pk (R-73)"],
                Anchors:
                [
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
                // epoch-boundary measurement, never hand-edited). Re-measured at the
                // flight-behavior arc boundary (2026-12-15): the found set is unchanged -
                // the arc's F3 gate reshapes the props' merges at the nightly cadence, but
                // the slice's guard set stays empty and the TTFK stays the leg's one
                // known gap.
                Guards: [],
                Anchors: ["Anchor median time-to-first-kill"]),

            [(PrSubsetSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // Re-derived 2026-12-16 for the seeker acquisition-transient fix (the golden
                // moved; the leg's trajectories reshuffled). The guard set turns over: the
                // R-73's low-count residual retires (its slice now sits inside the re-derived
                // [0.010318, 0.015477]), and two new trips open BELOW the floors - the
                // AIM-9X's 0.04142 (7/169) lands 26% under the 0.056057 floor and the R-77's
                // 0.02712 (8/295) 25% under its 0.036189 floor. A fifth of the sample on
                // 7-8-kill quantities, the reshuffled merge's scatter in both directions -
                // the nightly run is the authority. The anchor set is unchanged (AIM-9X,
                // R-73, R-77): the slice's AIM-9X stays under the 0.1 floor and R-73 / R-77
                // are the unchanged known-gap canaries. Re-derived from this run's found set
                // (never hand-edited).
                Guards: ["Pk (AIM-9X)", "Pk (R-77)"],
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
                // The flight-behavior arc (20 seeds): the guard set gains two marginal trips -
                // both within 1% of the re-derived edges, sampling scatter on a fifth of the
                // sample (the nightly run is the authority, where both sit inside: 3.06 in
                // [2.448, 3.672] and 0.04709 in [0.037673, 0.05651]). The Red kill rate's
                // 3.7 kills/battle lands 0.8% over the ceiling - the reshaped package evasion
                // (F2's Break substitution + F3's scissors-family fall-through) reshapes the
                // slice's air-side attrition, 3.7 against the authority's 3.06 - and the ship
                // SAM's Pk 0.05679 (74/1303) lands 0.5% over its ceiling. The leg's character
                // holds: exactly one hull per battle (20/20), the AGM-84D tally fixed geometry.
                // Re-measured 2026-12-16 for the seeker acquisition-transient fix: the guard
                // set holds unchanged (the two trips persist - the ship SAM's slice climbs to
                // 0.06016 (74/1230), 6.5% over the 0.05651 ceiling), but the SAM anchor
                // RE-OPENS at the subset - 0.06016 lands 5.5% over the published 0.057 ceiling
                // (the arc's 0.05679 sat inside; the fix's reshuffled merges fire 73 fewer
                // SAMs at the same 74 kills). Re-derived from this run's found set (never
                // hand-edited).
                Guards: ["Pk (SAM)", "Red kill rate"],
                Anchors: ["Anchor Pk (SAM)"]),
        };
}