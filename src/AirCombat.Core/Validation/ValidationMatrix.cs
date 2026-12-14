using System.Globalization;
using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Validation;

/// <summary>
/// The aggregate outcome of one canonical engagement over N seeds (T3.5): the outcome
/// distribution (kill rates, exchange ratio, time-to-kill, per-weapon Pk, final states)
/// that the validation bands compare against. Each seed's battle is deterministic, so for
/// a fixed seed set the aggregate is a *fixed* number - the bands are regression headroom
/// around it, not statistical tolerances.
/// </summary>
public sealed record EngagementAggregate
{
    /// <summary>The engagement name.</summary>
    public required string Engagement { get; init; }

    /// <summary>The number of seeds run.</summary>
    public required int Seeds { get; init; }

    /// <summary>Red aircraft destroyed by Blue weapons, across all seeds.</summary>
    public required int BlueKills { get; init; }

    /// <summary>Blue aircraft destroyed by Red weapons, across all seeds.</summary>
    public required int RedKills { get; init; }

    /// <summary>Blue kills per battle.</summary>
    public double BlueKillRate => BlueKills / (double)Seeds;

    /// <summary>Red kills per battle.</summary>
    public double RedKillRate => RedKills / (double)Seeds;

    /// <summary>
    /// The aggregate kill ratio (Blue kills / Red kills), with the d2 convention: 1.0
    /// when neither side killed, +∞ when Blue killed and Red did not.
    /// </summary>
    public double KillRatio =>
        RedKills == 0 ? (BlueKills > 0 ? double.PositiveInfinity : 1.0) : (double)BlueKills / RedKills;

    /// <summary>Battles in which Blue destroyed more than Red.</summary>
    public required int BlueWins { get; init; }

    /// <summary>Battles in which Red destroyed more than Blue.</summary>
    public required int RedWins { get; init; }

    /// <summary>Battles in which both sides destroyed the same number (incl. 0-0).</summary>
    public int Ties => Seeds - BlueWins - RedWins;

    /// <summary>Battles that ended early (one side wiped out) rather than at the tick cap.</summary>
    public required int DecisiveEnds { get; init; }

    /// <summary>Battles in which at least one kill was scored (the time-to-kill denominator).</summary>
    public required int BattlesWithKills { get; init; }

    /// <summary>Total battle time across all seeds (seconds).</summary>
    public required double TotalDuration { get; init; }

    /// <summary>Average battle time (seconds).</summary>
    public double AvgDuration => TotalDuration / Seeds;

    /// <summary>The median time-to-first-kill (seconds, over the battles that had kills), or null if none did.</summary>
    public double? MedianTimeToFirstKill { get; init; }

    /// <summary>Blue aircraft still alive at battle end (flying + landed), across all seeds.</summary>
    public required int BlueSurvivors { get; init; }

    /// <summary>Red aircraft still alive at battle end (flying + landed), across all seeds.</summary>
    public required int RedSurvivors { get; init; }

    /// <summary>Blue aircraft lost to crashes (terrain), across all seeds.</summary>
    public required int BlueCrashes { get; init; }

    /// <summary>Red aircraft lost to crashes (terrain), across all seeds.</summary>
    public required int RedCrashes { get; init; }

    /// <summary>Blue aircraft that landed at base, across all seeds.</summary>
    public required int BlueLanded { get; init; }

    /// <summary>Red aircraft that landed at base, across all seeds.</summary>
    public required int RedLanded { get; init; }

    /// <summary>Red ground units destroyed by Blue weapons, across all seeds (C4
    /// combined-arms: the SEAD mission metric). Optional (default 0) so the hand-built
    /// aggregates that predate the field stay source-compatible.</summary>
    public int BlueGroundKills { get; init; }

    /// <summary>Blue ground units destroyed by Red weapons, across all seeds.</summary>
    public int RedGroundKills { get; init; }

    /// <summary>Ground units (SAM sites) destroyed per battle.</summary>
    public double BlueGroundKillRate => BlueGroundKills / (double)Seeds;

    /// <summary>Red ships sunk by Blue weapons, across all seeds (I2 naval strike: the
    /// mission metric). Optional (default 0) so the hand-built aggregates that predate
    /// the field stay source-compatible.</summary>
    public int BlueShipsSunk { get; init; }

    /// <summary>Blue ships sunk by Red weapons, across all seeds.</summary>
    public int RedShipsSunk { get; init; }

    /// <summary>Ships (sunk) per battle - the naval-strike mission metric (I2).</summary>
    public double BlueShipKillRate => BlueShipsSunk / (double)Seeds;

    /// <summary>
    /// The combined-arms loss-exchange (C4): attacker aircraft lost per defender ground
    /// unit destroyed (<c>RedKills / BlueGroundKills</c>) - the SEAD anchor quantity.
    /// +∞ when no ground unit was destroyed (every loss bought nothing - the worst
    /// exchange, which a positive-ceiling anchor fails).
    /// </summary>
    public double LossPerGroundKill =>
        BlueGroundKills == 0 ? double.PositiveInfinity : (double)RedKills / BlueGroundKills;

    /// <summary>Per-weapon performance aggregated across all seeds (by weapon name).</summary>
    public required IReadOnlyDictionary<string, WeaponOutcome> Weapons { get; init; }

    /// <summary>
    /// The battles' shot records, pooled across all seeds (F0): the raw evidence the
    /// endgame report (<see cref="EndgameReport"/>) is computed from - the per-shot
    /// endgame instrumentation lives on the records, and the medians need the pooled
    /// samples. Empty for the hand-built aggregates that predate the field.
    /// </summary>
    public IReadOnlyList<Shot> ShotRecords { get; init; } = [];
}

/// <summary>The result of comparing one aggregate quantity against its band.</summary>
public sealed record BandCheck(string Check, bool Pass, string Detail)
{
    /// <summary>Invariant-culture one-line rendering (for the <c>--validate</c> report).</summary>
    public string Describe() =>
        $"{(Pass ? "PASS" : "FAIL")}  {Check}: {Detail}";
}

/// <summary>
/// The validation matrix runner (T3.5): runs a canonical engagement over N seeds,
/// aggregates the outcomes, and compares them against the engagement's documented bands
/// (<see cref="ValidationBands"/>). The Core runner is data-agnostic - the roster and
/// missile catalog are parameters (Core does not resolve <c>data/</c> directories) - so
/// the same code drives the Slow tests and the terminal's <c>--validate</c> mode.
/// </summary>
public static class ValidationMatrix
{
    /// <summary>The default seed count (the documented 100-seed baseline).</summary>
    public const int DefaultSeeds = 100;

    /// <summary>The sim's fixed timestep (s) - the battle clock advances by this per tick.</summary>
    public const double Tick = 0.1;

    /// <summary>
    /// Run <paramref name="engagement"/> over the seeds <c>seedBase</c> ...
    /// <c>seedBase + seeds - 1</c> (each capped at the engagement's <see cref="CanonicalEngagement.MaxTicks"/>)
    /// and aggregate the outcomes. <paramref name="mapLoader"/> resolves the engagement's
    /// <see cref="CanonicalEngagement.Map"/> when it names one (I2: the naval leg runs on
    /// the english-channel map; the caller supplies the resolver - Core is location-agnostic);
    /// null for the era-default legs.
    /// </summary>
    public static EngagementAggregate Run(
        CanonicalEngagement engagement,
        IReadOnlyDictionary<string, AircraftModel> roster,
        MissileCatalog catalog,
        int seeds = DefaultSeeds,
        int seedBase = 1000,
        Func<string, BattleArea>? mapLoader = null)
    {
        int blueKills = 0, redKills = 0;
        int blueGroundKills = 0, redGroundKills = 0;
        int blueShipsSunk = 0, redShipsSunk = 0;
        int blueWins = 0, redWins = 0;
        var decisiveEnds = 0;
        var totalDuration = 0.0;
        int blueSurvivors = 0, redSurvivors = 0;
        int blueCrashes = 0, redCrashes = 0;
        int blueLanded = 0, redLanded = 0;
        var firstKills = new List<double>(seeds);
        var weapons = new Dictionary<string, (int Shots, int Kills, int Damaging, int GatePredicted, int GateReached, int TargetLost)>();
        // F0: the shot records, pooled across seeds - the endgame report's raw evidence.
        var allShots = new List<Shot>();

        for (var seed = 0; seed < seeds; seed++)
        {
            var sim = engagement.CreateScenario(roster, catalog, seedBase + seed, mapLoader).Build();
            for (var i = 0; i < engagement.MaxTicks && !sim.BattleOver; i++)
                sim.Tick(Tick);

            var o = EngagementOutcome.FromSimulation(engagement.Name, seedBase + seed, sim);
            allShots.AddRange(sim.ShotRecords); // F0: pool the shot records for the endgame report

            blueKills += o.BlueKills;
            redKills += o.RedKills;
            blueGroundKills += o.BlueGroundKills;
            redGroundKills += o.RedGroundKills;
            blueShipsSunk += o.BlueShipsSunk;
            redShipsSunk += o.RedShipsSunk;
            if (o.BlueKills > o.RedKills) blueWins++;
            else if (o.RedKills > o.BlueKills) redWins++;
            if (o.DecisiveEnd) decisiveEnds++;
            totalDuration += o.Duration;
            blueSurvivors += o.BlueFlying + o.BlueLanded;
            redSurvivors += o.RedFlying + o.RedLanded;
            blueCrashes += o.BlueCrashes;
            redCrashes += o.RedCrashes;
            blueLanded += o.BlueLanded;
            redLanded += o.RedLanded;
            if (o.TimeToFirstKill is { } t) firstKills.Add(t); // one entry per battle with kills

            foreach (var (name, w) in o.Weapons)
            {
                // Tuples are value types: read the running tally, add, write it back -
                // otherwise the dictionary entry would keep the stale value.
                var acc = weapons.TryGetValue(name, out var existing)
                    ? existing
                    : (Shots: 0, Kills: 0, Damaging: 0, GatePredicted: 0, GateReached: 0, TargetLost: 0);
                acc.Shots += w.Shots;
                acc.Kills += w.Kills;
                acc.Damaging += w.DamagingHits;
                acc.GatePredicted += w.GatePredicted;
                acc.GateReached += w.GateReached;
                acc.TargetLost += w.TargetLost;
                weapons[name] = acc;
            }
        }

        firstKills.Sort();
        double? median = null;
        if (firstKills.Count > 0)
        {
            var mid = firstKills.Count / 2;
            median = firstKills.Count % 2 == 1
                ? firstKills[mid]
                : (firstKills[mid - 1] + firstKills[mid]) / 2.0;
        }

        var weaponOutcomes = new Dictionary<string, WeaponOutcome>(weapons.Count);
        foreach (var (name, (shots, kills, damaging, gatePredicted, gateReached, targetLost)) in weapons)
            weaponOutcomes[name] = new WeaponOutcome(shots, kills, damaging, gatePredicted, gateReached, targetLost);

        return new EngagementAggregate
        {
            Engagement = engagement.Name,
            Seeds = seeds,
            BlueKills = blueKills,
            RedKills = redKills,
            BlueWins = blueWins,
            RedWins = redWins,
            DecisiveEnds = decisiveEnds,
            BattlesWithKills = firstKills.Count,
            TotalDuration = totalDuration,
            MedianTimeToFirstKill = median,
            BlueSurvivors = blueSurvivors,
            RedSurvivors = redSurvivors,
            BlueCrashes = blueCrashes,
            RedCrashes = redCrashes,
            BlueLanded = blueLanded,
            RedLanded = redLanded,
            BlueGroundKills = blueGroundKills,
            RedGroundKills = redGroundKills,
            BlueShipsSunk = blueShipsSunk,
            RedShipsSunk = redShipsSunk,
            Weapons = weaponOutcomes,
            ShotRecords = allShots, // F0: the pooled shot records for the endgame report
        };
    }

    /// <summary>
    /// Compare the aggregate against its bands (the engagement's documented bands by
    /// default; an explicit <paramref name="bands"/> for tests): one check per banded
    /// quantity (kill rates, the decisiveness threshold, the direction pin, the
    /// time-to-kill band, the C4 ground-kill rate, the I2 ship-kill rate, and each banded
    /// weapon's Pk), plus the
    /// dead-weapon guard
    /// (T4.1d): a catalog weapon that fired but never *damaged* a target fails, banded or
    /// not. An
    /// unbanded quantity produces no check.
    /// </summary>
    public static IReadOnlyList<BandCheck> Check(EngagementAggregate a, EngagementBands? bands = null)
    {
        bands ??= ValidationBands.For(a.Engagement);
        var inv = CultureInfo.InvariantCulture;
        var checks = new List<BandCheck>
        {
            new("Blue kill rate", bands.BlueKillRate.Contains(a.BlueKillRate),
                $"{a.BlueKillRate.ToString("0.###", inv)} kills/battle in {bands.BlueKillRate.Describe()}"),
            new("Red kill rate", bands.RedKillRate.Contains(a.RedKillRate),
                $"{a.RedKillRate.ToString("0.###", inv)} kills/battle in {bands.RedKillRate.Describe()}"),
        };

        if (bands.MinKillRatio > 1.0)
        {
            checks.Add(new("Kill ratio", a.KillRatio >= bands.MinKillRatio,
                $"{a.KillRatio.ToString("0.##", inv)} >= {bands.MinKillRatio.ToString("0.##", inv)} (Blue {a.BlueKills} / Red {a.RedKills})"));
        }

        if (bands.BlueMustNotLose)
        {
            checks.Add(new("Direction", a.BlueKills >= a.RedKills,
                $"Blue {a.BlueKills} vs Red {a.RedKills} kills ({a.BlueWins}W/{a.RedWins}L/{a.Ties}T battles)"));
        }

        if (bands.TimeToFirstKill is { } ttf)
        {
            var pass = a.MedianTimeToFirstKill is { } m && ttf.Contains(m);
            checks.Add(new("Median time-to-first-kill", pass,
                a.MedianTimeToFirstKill is { } m2
                    ? $"{m2.ToString("0.#", inv)} s in {ttf.Describe()}"
                    : "no kills in any battle (unmeasurable)"));
        }

        // C4 combined-arms: the ground-kill rate (SAM sites destroyed per battle) - the
        // SEAD mission metric. Optional: the pure-air engagements leave it unbanded (no
        // check), the one-sided ground-defense engagement bands it.
        if (bands.GroundKillRate is { } gk)
        {
            checks.Add(new("Ground kill rate", gk.Contains(a.BlueGroundKillRate),
                $"{a.BlueGroundKillRate.ToString("0.###", inv)} sites/battle in {gk.Describe()} " +
                $"(Blue destroyed {a.BlueGroundKills} ground units)"));
        }

        // I2 naval strike: the ship-kill rate (ships sunk per battle) - the naval mission
        // metric. Optional: the non-naval engagements leave it unbanded (no check), the
        // naval-strike engagement bands it.
        if (bands.ShipKillRate is { } sk)
        {
            checks.Add(new("Ship kill rate", sk.Contains(a.BlueShipKillRate),
                $"{a.BlueShipKillRate.ToString("0.###", inv)} ships/battle in {sk.Describe()} " +
                $"(Blue sank {a.BlueShipsSunk} ships)"));
        }

        foreach (var (weapon, range) in bands.WeaponPk)
        {
            if (a.Weapons.TryGetValue(weapon, out var w))
            {
                checks.Add(new($"Pk ({weapon})", range.Contains(w.Pk),
                    $"{w.Pk.ToString("0.#####", inv)} kills/shot in {range.Describe()} ({w.Kills}/{w.Shots})"));
            }
            else
            {
                // A banded weapon that never fired is a regression even when the band's
                // floor is 0: the band says "if it fires, its Pk is in range", and the
                // baseline says it does fire - a weapon that stops firing altogether
                // (e.g. its radar range goes to zero) must fail the check.
                checks.Add(new($"Pk ({weapon})", false,
                    $"never fired (band {range.Describe()})"));
            }
        }

        // T4.1(d): the dead-weapon guard. A catalog weapon (a missile) that fired but
        // never *damaged* anything is a regression even when it is unbanded, or banded
        // with a 0 floor (Pk = 0 would pass [0, X]): its flyout cannot reach its targets.
        // "Damaged" (Kill or Hit), not "killed": one hit deals 0.5-0.9 of a target's 1.0
        // integrity, so a weapon that repeatedly wounds but never lands the finishing blow
        // is live, not dead - the kill attribution would otherwise mislabel it (T4.1b).
        // This is the aggregate-side half of the unit; the scripted must-hit canaries
        // (WeaponCanaryTests) pin the positive side. "gun" is exempt: it is a fallback,
        // not a catalog entry, and a gun that fires without killing is a balance issue
        // (the kill-rate bands catch it), not a dead weapon.
        //
        // C5 exemption - overkill is not a dead flyout: a shot whose *launch* designation
        // was destroyed by a different shot before it resolved (WeaponOutcome.TargetLost)
        // never faced its target; the salvo killed it first. A weapon with zero damaging
        // hits is exempted only when *every* shot lost its designation this way (C5:
        // AGM-88E - the battery died to an AGM-88C first, so the E's zero damage is salvo
        // economics). Any shot that faced a surviving target still trips the guard, and a
        // genuinely dead weapon (its flyout cannot reach a live target - the T4.1d
        // premise, e.g. a zeroed motor) stays detectable: its shots never diverge from
        // their launch designation, so TargetLost stays 0.
        foreach (var (weapon, w) in a.Weapons)
        {
            // A kill is itself a damaging hit (DamagingHits counts Kill + Hit); the
            // explicit Kills check keeps hand-built aggregates that predate the field
            // honest without forcing every caller to populate it.
            if (weapon == "gun" || w.Shots == 0 || w.Kills > 0 || w.DamagingHits > 0) continue;
            if (w.TargetLost >= w.Shots) continue; // every shot was overkill - not a dead flyout (C5)
            checks.Add(new($"Dead weapon ({weapon})", false,
                $"{w.Shots} shots, 0 damaging hits — the weapon fired but never damaged a target"));
        }

        return checks;
    }

    /// <summary>Whether the aggregate is inside every one of its bands.</summary>
    public static bool AllPass(EngagementAggregate a, EngagementBands? bands = null) =>
        Check(a, bands).All(c => c.Pass);

    /// <summary>
    /// Compare the aggregate against its external anchors (T4.1e; the engagement's
    /// documented anchors by default, an explicit <paramref name="anchors"/> for tests):
    /// one check per anchored quantity - each anchored weapon's Pk (a weapon that never
    /// fired fails a positive-floor anchor and passes a 0-floor one), the historical
    /// exchange ratio, the C4 combined-arms loss-exchange (aircraft lost per ground unit
    /// destroyed), and the expected time-to-first-kill. The anchors are the
    /// *primary* reference (published/historical, <see cref="ExternalAnchorCatalog"/>);
    /// <see cref="Check"/> is the secondary regression guard (measured baseline). A
    /// failing anchor names a model gap to close (the Tier 4 exit criterion), not a
    /// regression - the guard is what gates a merge.
    /// </summary>
    public static IReadOnlyList<BandCheck> CheckAnchors(EngagementAggregate a, ExternalAnchors? anchors = null)
    {
        anchors ??= ExternalAnchorCatalog.For(a.Engagement);
        var inv = CultureInfo.InvariantCulture;
        var checks = new List<BandCheck>();

        foreach (var (weapon, anchor) in anchors.WeaponPk)
        {
            if (a.Weapons.TryGetValue(weapon, out var w) && w.Shots > 0)
            {
                checks.Add(new($"Anchor Pk ({weapon})", anchor.Contains(w.Pk),
                    $"{w.Pk.ToString("0.#####", inv)} kills/shot in {anchor.Range.Describe()} ({w.Kills}/{w.Shots}) — {anchor.Source}"));
            }
            else
            {
                // A weapon that never fired: the published reference says it should kill,
                // so a positive floor fails; a 0 floor is an at-most bound and holds.
                var pass = anchor.Range.Min <= 0;
                checks.Add(new($"Anchor Pk ({weapon})", pass,
                    $"never fired (anchor {anchor.Range.Describe()}) — {anchor.Source}"));
            }
        }

        if (anchors.KillRatio is { } ratio)
        {
            checks.Add(new("Anchor kill ratio", ratio.Contains(a.KillRatio),
                $"{a.KillRatio.ToString("0.##", inv)} (Blue {a.BlueKills} / Red {a.RedKills}) in {ratio.Range.Describe()} — {ratio.Source}"));
        }

        // C4 combined-arms: the loss-exchange anchor - attacker aircraft lost per defender
        // ground unit destroyed (the SEAD published-reference quantity). Optional: only
        // the one-sided ground-defense engagement anchors it.
        if (anchors.LossPerGroundKill is { } lex)
        {
            checks.Add(new("Anchor loss per ground kill", lex.Contains(a.LossPerGroundKill),
                $"{a.LossPerGroundKill.ToString("0.###", inv)} aircraft lost per site destroyed (Blue {a.RedKills} lost / {a.BlueGroundKills} sites killed) in {lex.Range.Describe()} — {lex.Source}"));
        }

        if (anchors.TimeToFirstKill is { } ttf)
        {
            var pass = a.MedianTimeToFirstKill is { } m && ttf.Contains(m);
            checks.Add(new("Anchor median time-to-first-kill", pass,
                a.MedianTimeToFirstKill is { } m2
                    ? $"{m2.ToString("0.#", inv)} s in {ttf.Range.Describe()} — {ttf.Source}"
                    : $"no kills in any battle (anchor {ttf.Range.Describe()}) — {ttf.Source}"));
        }

        return checks;
    }

    /// <summary>Whether the aggregate is inside every one of its external anchors.</summary>
    public static bool AllPassAnchors(EngagementAggregate a, ExternalAnchors? anchors = null) =>
        CheckAnchors(a, anchors).All(c => c.Pass);
}
