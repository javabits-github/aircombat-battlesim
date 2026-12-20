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
                // Re-derived 2026-12-17 for the wag fix + the damage-agility fix (the golden
                // moved; the trajectories reshuffle). The guard set grows THREE -> FIVE: the
                // Blue kill rate opens under its floor (2.13 in [2.544, 3.816] - the reshuffle's
                // net effect, the damage fix's eroded evasion and the wag fix's smoother
                // intercepts reshaping who dies when and which kills are credited), and the
                // R-27's Pk opens over its dead-weapon ceiling - the leg's headline transition:
                // the wag fix's smoother intercepts hold the launch geometry longer and the
                // damage fix's eroded evasion lets the SARH fly its full envelope, giving the
                // R-27 its first 100-seed kills (0.01176, 9/765, over the [0, 0.00319] ceiling
                // the accounting fix had left it at Pk 0) - the dead-weapon guard's duty is
                // "fired, never damaged," and nine kills silence it, its zero-floor band now the
                // trip. The three standing trips hold below their floors: the AIM-9X's 0.03083
                // (16/519), the gun's 0.00184 (131/71149 - the accounting fix's
                // reclassification), and the R-73's 0.01338 (7/523). The bands predate these
                // corrections, so mid-epoch the pins carry the trips and the bands stay put
                // (re-centering on the honest Pk is the epoch boundary's job). Re-derived from
                // this run's found set (never hand-edited).
                Guards: ["Blue kill rate", "Pk (AIM-9X)", "Pk (R-27)", "Pk (R-73)", "Pk (gun)"],
                // The anchor set shrinks 5 -> 3: the AIM-120D anchor RE-CLOSES (0.1069, 96/898 -
                // the reshuffle lifts its Pk ~20% off the 0.08863 the accounting fix had dropped
                // it to, back over the 0.1 floor it re-opened under) and the convergence-bound
                // TTFK anchor RE-CLOSES (449.8 s in [400, 1200] - the reshuffle stretches the
                // first exchange off the 394.4 s the G-capped merges had pulled it to, back over
                // the ~280 km closing-speed floor). The AIM-9X (0.03083), R-27 (0.01176), and
                // R-73 (0.01338) anchors stay below the 0.1 floor (decision point 2's known-gap
                // canaries - the expired-short energy budget + the terminal Pk roll are the
                // limiters). Re-derived from this run's found set (never hand-edited).
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            // Spitfire Mk IX vs Bf 109 G-6 (WWII dogfight), guns only.
            [(FullSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                // Re-derived 2026-12-17 for the wag fix + the damage-agility fix (the golden
                // moved; the leg's trajectories reshuffle). The guard set opens ONE trip - the
                // Red kill rate's 3.02 kills/battle lands over its [1.912, 2.868] ceiling (the
                // smoother flying - the wag fix's straighter approaches, the damage fix's eroded
                // evasion - reshapes the props' dogfight's energy trades and the tally climbs;
                // the band predates this correction, so mid-epoch the pin carries the trip and
                // the band stays put - re-centering is the epoch boundary's job). Re-derived from
                // this run's found set (never hand-edited).
                Guards: ["Red kill rate"],
                // The anchor set is UNCHANGED at this re-derivation (re-measured, not assumed).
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
                // Re-derived 2026-12-17 for the wag fix + the damage-agility fix (the golden
                // moved; the trajectories reshuffle). The guard set narrows FIVE -> THREE: the
                // AIM-9X and R-77 guards RETIRE - their Pks (0.03877 and 0.02973 under their
                // floors at the 2026-12-16 re-derivation) land back inside their bands at this
                // cadence, the reshuffle's net effect (the damage fix's eroded evasion and the
                // wag fix's longer launch geometry both lift a missile's odds once it is away,
                // reversing the accounting fix's drop). Three trips remain: the Blue kill rate's
                // 2.92 kills/battle still under its [3.528, 5.292] floor (up from 2.83 - the
                // damage fix's more-lethal damaged Su-35s land on Blue's side of the ledger too
                // - but still under), the gun's 0.0017 (113/66342) still under its floor (the
                // accounting fix's reclassification, as before), and the R-73's 0.00822 (6/730)
                // now under its [0.01032, 0.01548] floor - it flipped from over-ceiling (0.0179)
                // at the 2026-12-16 re-derivation, a low-count quantity the reshuffle moves down.
                // The bands predate these corrections, so mid-epoch the pins carry the trips and
                // the bands stay put (re-centering on the honest Pk is the epoch boundary's job).
                // Re-derived again 2026-12-17 for the no-escape scan fix (the BVR envelope fix
                // restores long-range shots; the trajectories reshuffle): the AIM-9X opens
                // below its floor (0.04527, 34/751) alongside the standing Blue kill rate /
                // R-73 / gun trips. The anchor set is unchanged (AIM-9X, R-73, R-77).
                // Re-derived from this run's found set (never hand-edited).
                Guards: ["Blue kill rate", "Pk (AIM-9X)", "Pk (R-73)", "Pk (gun)"],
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
                // Re-derived 2026-12-17 for the wag fix + the damage-agility fix (the golden
                // moved; the leg's trajectories reshuffle). The guard set turns over on four of
                // five entries: the <b>R-27's dead-weapon guard retires</b> - the reshuffled
                // battle (the wag fix's smoother intercepts hold the launch geometry longer,
                // the damage fix's eroded evasion lets the SARH fly its full envelope) gives
                // the R-27 its first subset kills, 2/156 = 0.01282 - but that Pk now sits over
                // its [0, 0.00319] ceiling, so the leg trades the guard for a band trip (the
                // dead-weapon guard's duty is "fired, never damaged"; two kills silence it, the
                // band's zero floor - the dead-weapon guard's own duty made a band - now fails).
                // The <b>Blue kill rate trips under its floor</b> (2.05 in [2.544, 3.816] - the
                // reshuffle's net effect: the damage fix's more-lethal damaged jets land on both
                // sides, and the slice's 20-battle scatter moves the tally). The <b>AIM-9X opens
                // below its floor</b> (0.01163, 1/86 in [0.04375, 0.06563] - a low-count
                // quantity the reshuffled merge's scatter drops). The <b>R-73 falls to zero</b>
                // (0/118 in [0.01524, 0.02286] - the slice fires 61 more R-73s than the prior
                // re-derivation's 57 and none kills; the prior 0.03509's two kills were the
                // scatter). The <b>gun's trip holds</b> (0.00212, 27/12755 in [0.00245,
                // 0.00367] - the accounting fix's mission-kill reclassification, as before). The
                // anchor set is unchanged: the three known-gap canaries stay put (the anchor
                // check rides the published ranges, which the band re-derivation does not move).
                // Mid-epoch: the pins carry the trips, the bands stay put. Re-derived from this
                // run's found set (never hand-edited).
                // Re-derived 2026-12-17 for the no-escape scan fix (the BVR envelope fix
                // restores long-range shots; the trajectories reshuffle): the guard set turns
                // over - the AIM-120D opens over its ceiling (0.13904, 26/187), the R-73
                // falls to zero (0/141) and adds its dead-weapon guard, the R-27's dead-weapon
                // guard returns (0/166), and the gun trip holds (0.00209, 26/12467); the Blue
                // kill rate retires. The anchor set is unchanged. Measured from this run's
                // found set (never hand-edited).
                // Re-derived 2026-12-18 for the FL400 G-moderation extension (the CapOverrideTurn
                // saturation caps + the CapOutputTurn chokepoint): the G cap now reaches the
                // saturated overrides and the stale-command holds, and the leg's BVR reshuffles
                // - the attribution run (chokepoint disabled) already moves the leg out on
                // CapOverrideTurn alone (the AIM-120D over its ceiling, the R-73 dead, the gun
                // low), and the chokepoint's stale-command corrections complete the reshuffle:
                // the <b>R-27 comes alive</b> (3/174 = 0.01724, over its [0, 0.00319] zero-floor
                // ceiling - the dead-weapon guard retires and the zero floor, the guard's own
                // duty made a band, trips in its place, the dead-weapon trip's third
                // coming-and-going after the wag fix's kills and the no-escape fix's return to
                // dead), the <b>R-73 follows</b> (3/119 = 0.02521, 10% over its ceiling - its
                // dead-weapon guard retires with it), and the <b>gun trip holds</b> (0.00198,
                // 30/15184 under its floor). The AIM-120D closes back inside its band (the
                // attribution run's 0.13904 over-ceiling was the cap's reshuffle, not the
                // slice's scatter). The anchor set is unchanged. Mid-epoch: the pins carry the
                // trips, the bands stay put. Re-derived from this run's found set (never
                // hand-edited).
                // Re-derived 2026-12-18 for N5 (the imperfect defender: the seeker-active
                // MAW gate + the break scatter — the golden moved; the leg's trajectories
                // reshuffle). The scatter draws consume the battle RNG at every cued
                // defender's cue time (the stream moves), the gate re-times the merge/SAM
                // cues (the warning now starts at seeker activation, not at launch), and
                // the two-phase break reshapes the defenders' energy profiles. The guard
                // set turns over on two of five entries: the <b>Blue kill rate trips under
                // its floor again</b> (2.1 in [2.544, 3.816] — it retired at the no-escape
                // fix's re-derivation; the reshuffle's reshaped battles land fewer kills —
                // 42 vs 51 Blue), and the <b>AIM-9X opens below its floor</b> (0.02752,
                // 3/109 in [0.04375, 0.06563] — a low-count quantity the reshuffled merge's
                // scatter drops). The <b>R-27 holds over its zero-floor ceiling</b> (4/168
                // = 0.02381, the FL400 era's 3/174 — the reshuffle's net effect), the
                // <b>R-73 falls to zero again</b> (0/128 in [0.01524, 0.02286] — the FL400
                // era's 3/119 kills were the scatter), and the <b>gun trip holds</b>
                // (0.00206, 28/13590 in [0.00245, 0.00367]). The <b>AIM-120D closes back
                // inside its band</b> (0.11798, 21/178 in [0.085033, 0.127549] — thin at
                // 92.5% of the ceiling; the anchor holds at 0.11798 ≥ 0.1 — the flat
                // headline: the terminal mechanism moves — the gate-vs-live cross-check's
                // two AIM-120D head-on rows flip Miss -> Hit / Kill at the merge geometries
                // — but the 20-seed aggregate is reshuffle-dominated, the unit's honest
                // read). The anchor set is unchanged: the three known-gap canaries stay
                // put. Mid-epoch: the pins carry the trips, the bands stay put. Re-derived
                // from this run's found set (never hand-edited).
                // Re-derived 2026-12-19 for lever 3 (the seeker-lock model: the radar
                // seeker's hard Doppler notch + the IR seeker's notch-resistant floor
                // replace the uniform BeamAuthorityFloor residual — the golden moved; the
                // leg's radar fly-outs move on every notched aspect). The lock model
                // consumes no RNG, so every move is pure guidance: a perfectly-notched
                // radar missile's command starves (the notch defeats it — the right outcome,
                // the right mechanism), a scattered notch (N5's ±15° reference error, ≈250
                // m/s residual closing, over the 120 m/s notch scale) holds lock and
                // converts as before — the aggregate's honest read is the reshuffle, not a
                // Pk shift. The guard set holds on all five entries: the <b>Blue kill rate
                // trips under its floor</b> (2.3 in [2.544, 3.816] — 46 Blue kills, the N5
                // era's 42), the <b>AIM-9X opens below its floor</b> (0.01681, 2/119 in
                // [0.04375, 0.06563]), the <b>R-27 holds over its zero-floor ceiling</b>
                // (0.01198, 2/167 in [0, 0.00319]), the <b>R-73 stays under its floor</b>
                // (0.00694, 1/144 in [0.01524, 0.02286] — one kill lands, still under the
                // floor), and the <b>gun trip holds</b> (0.00235, 34/14492 in [0.00245,
                // 0.00367]). The <b>AIM-120D closes back inside its band</b> (0.12281,
                // 21/171 in [0.085033, 0.127549] — 96.3% of the ceiling, thinner than the
                // N5 era's 92.5%: the same 21 kills on 7 fewer shots; the anchor holds at
                // 0.12281 ≥ 0.1). The <b>anchor set grows three -> four</b>: the
                // convergence-bound TTFK anchor opens (375.4 s in [400, 1200] — the
                // reshuffle's reshaped BVR exchange lands the first kill under the floor's
                // ~280 km closing bound; a slice-level residual — the subset is a coarser
                // instrument than the nightly, which is the authority and whose pin waits
                // for the epoch boundary) — the three known-gap Pk canaries stay put
                // (AIM-9X 0.01681, R-27 0.01198, R-73 0.00694 against the 0.1 floor).
                // Mid-epoch: the pins carry the trips, the bands stay put. Re-derived from
                // this run's found set (never hand-edited).
                // Re-derived 2026-12-20 for the loft-consistency fix (decision 10 (c): the
                // no-escape gate's two-body check now models the loft climb the fly-out
                // actually flies instead of the direct lead-point flight — the gate and the
                // fly-out agree on the profile, the loft-and-miss false positive retires, and
                // the gate refuses some long shots the direct model blessed; the A/B probe
                // through the real gate shows the loft-aware envelope is neutral against the
                // evading geometries and shorter against a near-stationary one, so this is a
                // consistency fix, not an envelope extension; the leg's BVR reshuffles). The
                // guard set holds on all five entries: the <b>Blue kill rate trips under its
                // floor</b> (2.15 in [2.544, 3.816] — 43 Blue kills, the lever 3 era's 46),
                // the <b>AIM-9X stays under its floor</b> (0.01587, 2/126 in [0.04375,
                // 0.06563]), the <b>R-27 holds over its zero-floor ceiling</b> (0.01258,
                // 2/159 in [0, 0.00319]), the <b>R-73 stays under its floor</b> (0.00806,
                // 1/124 in [0.01524, 0.02286]), and the <b>gun trip holds</b> (0.00214,
                // 31/14481 in [0.00245, 0.00367]). The AIM-120D holds inside its band (0.1092,
                // 19/174 in [0.08503, 0.12755]; the anchor holds at 0.1092 ≥ 0.1). The
                // <b>anchor set shrinks four -> three</b>: the convergence-bound TTFK anchor
                // <b>re-closes</b> (432.1 s in [400, 1200] — the lever 3 era's 375.4 s
                // under-floor was the reshuffle's; the loft-consistent gate's refused long
                // shots stretch the first exchange back over the ~280 km closing bound) —
                // the three known-gap Pk canaries stay put (AIM-9X 0.01587, R-27 0.01258,
                // R-73 0.00806 against the 0.1 floor). A fifth of the sample — the nightly
                // run is the authority. Mid-epoch: the pins carry the trips, the bands stay
                // put. Re-derived from this run's found set (never hand-edited).
                Guards: ["Blue kill rate", "Pk (AIM-9X)", "Pk (R-27)", "Pk (R-73)", "Pk (gun)"],
                Anchors:
                [
                    "Anchor Pk (AIM-9X)",
                    "Anchor Pk (R-27)",
                    "Anchor Pk (R-73)",
                ]),

            [(PrSubsetSeeds, CanonicalEngagements.SpitfirevBf109.Name)] = new(
                // Re-derived 2026-12-17 for the wag fix + the damage-agility fix: the guard set
                // trades - the <b>TTFK guard retires</b> (the median time-to-first-kill climbs
                // back inside its [44.88, 67.32] band: the wag fix's continuous deadband stops
                // the props' first exchanges from cycling the command rails, so the first
                // credited kill lands on a later, calmer round than the prior re-derivation's
                // 44.1 s), and the <b>Red kill rate opens over its ceiling</b> (3.1 in
                // [1.912, 2.868] - the smoother flying reshapes the dogfight's energy trades:
                // the Bf 109's guns get cleaner firing passes on the wag fix's straighter
                // Spitfire approaches, and the slice's 20-battle scatter moves the tally up).
                // The anchor set is unchanged - the TTFK known-gap canary (decision point 2)
                // rides the published 1-minute floor, which the band re-derivation does not
                // move. Mid-epoch: the pin carries the trip. Re-derived from this run's found
                // set (never hand-edited). (Prior: 2026-12-16 - the TTFK guard's 44.1 s trip;
                // pilot-smoothing epoch - the guard set EMPTY.)
                // Re-derived 2026-12-18 for the FL400 G-moderation extension (the CapOverrideTurn
                // saturation caps + the CapOutputTurn chokepoint): the G cap reaches the 20 km
                // box's map-boundary turns, and the props' dogfight reshapes - <b>both kill
                // rates open over their ceilings</b> (Blue 4.6 in [2.648, 3.972], Red 2.95 in
                // [1.912, 2.868]: the G-managed flying gives both sides cleaner, longer gun
                // passes and the tally climbs - the smoother-flying direction the 2026-12-16
                // nightly re-derivation documented), the <b>gun Pk anchor opens</b> (0.0017,
                // 151/88601, grazing the 0.00167 published ceiling by ~2% - the 100-seed pin's
                // ~589-rounds/kill graze recurring at the subset, a known-gap canary), and the
                // <b>TTFK anchor's 58.3 s stays under its 60 s floor</b> (the leg's standing
                // known gap, decision point 2). The attribution run (chokepoint disabled) moves
                // the leg out on CapOverrideTurn alone (Blue 4.45 / Red 3.15 / gun 0.00174);
                // the chokepoint's stale-command corrections nudge the tallies (the Red rate
                // back under 3, the gun Pk back under its band ceiling). Mid-epoch: the pins
                // carry the trips. Re-derived from this run's found set (never hand-edited).
                // Re-measured at N5 (2026-12-18), unchanged: the leg is gun-only - no
                // missiles fly, so the seeker-active MAW gate and the break scatter have
                // nothing to re-time or scatter (the found set is byte-identical).
                Guards: ["Blue kill rate", "Red kill rate"],
                Anchors: ["Anchor Pk (gun)", "Anchor median time-to-first-kill"]),

            [(PrSubsetSeeds, CanonicalEngagements.F22vSu35.Name)] = new(
                // Re-derived 2026-12-17 for the wag fix + the damage-agility fix (the golden
                // moved; the leg's trajectories reshuffle). The guard set turns over on three of
                // six entries: the <b>R-73's trip retires</b> (its slice climbs back inside its
                // band - the prior 0.02069's over-ceiling was the scatter), the <b>TTFK opens
                // over its ceiling</b> (516.3 s in [327.36, 491.04] - the reshuffled merge's
                // first kill lands later: the wag fix's smoother intercepts and the damage
                // fix's eroded evasion stretch the first exchange), the <b>R-77 opens below its
                // floor</b> (0.02469, 6/243 in [0.03619, 0.05428] - the prior re-derivation's
                // retired residual returns on the reshuffled slice). The three standing trips
                // hold: the <b>Blue kill rate</b> under its floor (2.75 in [3.528, 5.292] -
                // deeper than the prior 3.3: the damage fix's more-lethal damaged Su-35s land
                // on Blue's side of the ledger too, and the slice's tally drops further), the
                // <b>AIM-9X</b> under its floor (0.02581, 4/155 in [0.05606, 0.08409]), the
                // <b>gun</b> under its floor (0.00223, 26/11665 in [0.00227, 0.00341] - the
                // accounting fix's reclassification, now within 2% of the edge). A fifth of the
                // sample on 4-6-kill quantities, the scatter in both directions - the nightly run
                // is the authority. The anchor set is unchanged (AIM-9X, R-73, R-77): the slice's
                // AIM-9X stays under the 0.1 floor and R-73 / R-77 are the unchanged known-gap
                // canaries. Re-derived from this run's found set (never hand-edited).
                // Re-derived 2026-12-17 for the no-escape scan fix (the BVR envelope fix
                // restores long-range shots; the trajectories reshuffle): the TTFK trip
                // retires, the R-73 opens below its floor (0.00526, 1/190), and the standing
                // Blue kill rate / AIM-9X / R-77 / gun trips hold. The anchor set is unchanged.
                // Measured from this run's found set (never hand-edited).
                // Re-derived 2026-12-18 for the FL400 G-moderation extension (the CapOverrideTurn
                // saturation caps + the CapOutputTurn chokepoint): the guard set turns FULLY DIRTY
                // (six of six). The <b>Blue kill rate</b> holds under its floor (3 in
                // [3.528, 5.292] - the prior 2.75's trip, now closer to the edge but still
                // under), the <b>AIM-120D opens over its ceiling</b> (0.16818, 37/220, 2.6%
                // over - the G-managed merges hold the long-shot geometry just long enough),
                // and the <b>R-77 (0.02113, 6/284), R-73 (0.00467, 1/214), AIM-9X (0.03261,
                // 6/184), and gun (0.00137, 21/15384)</b> all fall under their floors - the
                // reshaped merges spend less time inside the short-range envelope, so the
                // endgame weapons' odds drop. The attribution run (chokepoint disabled) recovers
                // this leg in band - the chokepoint's stale-command corrections are this leg's
                // whole shift. The anchor set is unchanged (AIM-9X, R-73, R-77 - the slice's
                // AIM-9X stays under the 0.1 floor, R-73 / R-77 the unchanged known-gap
                // canaries). A fifth of the sample on 1-6-kill quantities, the scatter in both
                // directions - the nightly run is the authority. Mid-epoch: the pins carry the
                // trips, the bands stay put. Re-derived from this run's found set (never
                // hand-edited).
                // Re-derived 2026-12-18 for N5 (the imperfect defender: the seeker-active
                // MAW gate + the break scatter — the golden moved; the leg's trajectories
                // reshuffle). The guard set turns over on two of six entries and gains a
                // seventh: the <b>TTFK trip returns</b> (523.9 s in [327.36, 491.04] — it
                // retired at the no-escape fix's re-derivation; the reshuffled first exchange
                // lands later), and the <b>AIM-120D flips from over-ceiling to under-floor</b>
                // (0.09722, 21/216 in [0.109278, 0.163918] — the FL400 era's 0.16818 was the
                // over-side; the reshuffle's stream shift + the two-phase break's commit-phase
                // fallback pushing the defenders' peak G up — mean peak G 6.8 -> 7.1, the
                // effort term's input — + the low-count scatter on a fifth of the sample).
                // Its <b>anchor opens with it</b> (0.09722 under the 0.1 floor by 2.8% — the
                // known-gap canary mechanism, decision point 2). The <b>Blue kill rate holds
                // under its floor</b> (2 in [3.528, 5.292] — deeper: the reshuffled battles
                // land 40 Blue / 6 Red kills vs 60 / 11), and the <b>R-77 (0.0177, 4/226),
                // R-73 (0.00543, 1/184), AIM-9X (0.04317, 6/139), and gun (0.00118,
                // 14/11827)</b> trips hold under their floors. A fifth of the sample on
                // 1-6-kill quantities, the scatter in both directions — the nightly run is
                // the authority. Mid-epoch: the pins carry the trips, the bands stay put.
                // Re-derived from this run's found set (never hand-edited).
                // Re-derived 2026-12-20 for the loft-consistency fix (decision 10 (c): the
                // no-escape gate's two-body check now models the loft climb the fly-out
                // actually flies — a shot beyond 0.25 × MaxRange climbs at LoftAngle through
                // the burn, coasts in thin air, then dives — instead of the direct lead-point
                // flight). The gate and the fly-out now agree on the profile, and the
                // loft-and-miss false positive retires: the gate no longer blesses a loft
                // shot whose lofted fly-out overshoots. The A/B probe through the real
                // memoized gate (bvr-launch-profile-analysis §8) refutes the reach premise —
                // the loft-aware envelope is neutral against the evading geometries (head-on
                // 22.3 = 22.3 km, tail-chase 18.9 = 18.9, crossing 0.7 = 0.7) and shorter
                // against a near-stationary one (88.9 → 70.7, -18.2 km): the gate's
                // representative defender evades, where the loft's reach gain exists only
                // against a never-reacting target. So the gate refuses some long shots the
                // direct model blessed and the leg's BVR reshuffles. The guard set turns over
                // on two of seven entries — both re-closings: the <b>AIM-120D guard and
                // anchor re-close</b> (0.13876, 29/209, back inside [0.10928, 0.16392] and
                // over the 0.1 floor — the N5 era's 0.09722 under-floor was the reshuffle;
                // refusing the loft shots whose fly-out overshoots lifts the survivors' Pk)
                // and the <b>R-77 guard re-closes</b> (0.0515, 12/233, inside [0.03619,
                // 0.05428] — its anchor stays under the 0.1 floor, the known-gap canary).
                // The five standing trips hold: the <b>Blue kill rate</b> under its floor
                // (2.6 in [3.528, 5.292] — the reshuffled battles land 52 Blue / 13 Red
                // kills), the <b>TTFK</b> over its ceiling (529 s in [327.36, 491.04]), the
                // <b>R-73 falls to zero</b> (0/153 in [0.01032, 0.01548]), the <b>AIM-9X</b>
                // under its floor (0.05036, 7/139 in [0.05606, 0.08409]), and the <b>gun</b>
                // under its floor (0.0013, 17/13103 in [0.00227, 0.00341]). The anchor set
                // shrinks four -> three (the AIM-120D re-closing; the AIM-9X / R-73 / R-77
                // anchors stay under the 0.1 floor). A fifth of the sample on 0-7-kill
                // quantities, the scatter in both directions — the nightly run is the
                // authority. Mid-epoch: the pins carry the trips, the bands stay put.
                // Re-derived from this run's found set (never hand-edited).
                Guards:
                [
                    "Blue kill rate",
                    "Median time-to-first-kill",
                    "Pk (R-73)",
                    "Pk (AIM-9X)",
                    "Pk (gun)",
                ],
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
                // evasion layer), so the slice has nothing to move. Re-measured at N5
                // (2026-12-18), unchanged: the seeker-active MAW gate's cue re-timing and
                // the break scatter move the leg's found set not at all (the salvo
                // economics are fixed geometry).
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
                // Re-derived 2026-12-18 for the FL400 G-moderation extension (the CapOverrideTurn
                // saturation caps + the CapOutputTurn chokepoint): the fully-clean run does not
                // survive the chokepoint - the stale-command corrections it enforces (the frozen
                // hard turns from the no-write transitions, now decaying with the tolerance
                // instead of riding their old, higher ceiling) reshape the slice's air-side
                // attrition: the package's evasion turns ease, the SAMs' work lands more often.
                // The <b>Red kill rate opens over its ceiling</b> (4.05 in [2.448, 3.672]), and
                // the <b>ship SAM's Pk opens over its ceiling and its anchor</b> (0.0658,
                // 81/1231 - 16% over the [0.03767, 0.05651] band and 15% over the published
                // 0.057 Vietnam ceiling, the SA-2/SA-3 spread's top end: the same mechanism the
                // 2026-12-16 nightly re-derivation documented at 0.05873, now deeper - the
                // known-gap canary's duty). The attribution run (chokepoint disabled) recovers
                // this leg in band - the chokepoint is this leg's whole shift. Mid-epoch: the
                // pins carry the trips, the bands stay put. Re-derived from this run's found
                // set (never hand-edited).
                // Re-measured at N5 (2026-12-18), unchanged as a set: the seeker-active MAW
                // gate's cue re-timing and the break scatter leave the leg's found set
                // exactly where the FL400 re-derivation pinned it — the ship SAM's Pk over
                // its ceiling and anchor (0.06698, 85/1269 — the FL400 era's 0.0658; the
                // published 0.057 Vietnam ceiling's known-gap canary stands) and the Red
                // kill rate (4.25) hold, the values' drift being the reshuffle's, not a
                // check's flip.
                Guards: ["Red kill rate", "Pk (SAM)"],
                Anchors: ["Anchor Pk (SAM)"]),
        };
}