using System.Globalization;

namespace AirCombat.Core.Validation;

/// <summary>
/// One weapon's endgame aggregate (F0, Track F): how its guided-missile shots ended and
/// the geometry behind the endings - the evidence for <i>why</i> shots miss. The review's
/// claim about the missile-Pk residual is that it is <b>kinematics, not guidance</b>; this
/// aggregate is the measurement that proves or disproves it, per weapon:
///
/// <list type="bullet">
/// <item><b>The loss classes</b> - a shot that closed to the proximity fuze gate
/// (<see cref="Kills"/> + <see cref="Wounds"/> + <see cref="PkFailures"/>) versus one that
/// never got there (<see cref="Expired"/>, <see cref="LeftArea"/>, <see cref="TerrainImpacts"/>),
/// with the cross-cutting <see cref="Decoyed"/> / <see cref="Pitbull"/> flags. A weapon whose
/// misses are mostly "expired short" is losing on energy/range (kinematics); a weapon whose
/// misses are mostly "fuze fired, Pk roll failed" is losing at the gate (the Pk model's
/// geometry / defensive terms, or the guidance that put it there).</item>
/// <item><b>The fuze-class geometry</b> - the median miss distance and Pk of the shots that
/// closed to the gate, the mean target peak G, and the aspect split (head-on / beam /
/// tail): <i>where</i> the rolls failed. A failure at a tight miss with a healthy Pk is the
/// roll's own probability (the terminal-Pk residual); a failure at a wide miss with a low Pk
/// is the geometry the guidance could not close.</item>
/// <item><b>The expired-class geometry</b> - the median closest approach of the shots that
/// expired short: how close the missile ever got before it died.</item>
/// </list>
///
/// <para><b>Scope.</b> Guided missiles only: gun rounds and bombs carry no endgame model
/// (their <see cref="Shot"/> records have no <see cref="Endgame"/>), so they are out of this
/// report's scope - the Pk table and the gate agreement line remain their reading surface.
/// <b>Purity.</b> A pure function of the shot records: deterministic, never inside the sim
/// loop, never touching the RNG - the same contract as the shot records themselves.</para>
/// </summary>
public sealed record WeaponEndgame
{
    /// <summary>The weapon's name (the missile type's name, e.g. "AIM-120D").</summary>
    public required string Weapon { get; init; }

    /// <summary>Missile shots resolved (the report's denominator).</summary>
    public int Shots { get; init; }

    // --- the loss classes (every resolved shot is exactly one) ----------------

    /// <summary>Shots that closed to the gate and killed (the <see cref="ShotOutcome.Kill"/> roll landed inside the lethal radius).</summary>
    public int Kills { get; init; }

    /// <summary>Shots that closed to the gate, the roll landed, but the target survived (a wound).</summary>
    public int Wounds { get; init; }

    /// <summary>Shots that closed to the gate but the terminal Pk roll failed (the <see cref="ShotOutcome.Miss"/>).</summary>
    public int PkFailures { get; init; }

    /// <summary>Shots that never reached the gate - the range budget expired or the energy ran out.</summary>
    public int Expired { get; init; }

    /// <summary>Shots that left the battle area.</summary>
    public int LeftArea { get; init; }

    /// <summary>Shots that struck the ground.</summary>
    public int TerrainImpacts { get; init; }

    // --- the cross-cutting flags (orthogonal to the loss classes) --------------

    /// <summary>Shots decoyed at resolution (a countermeasure had the seeker).</summary>
    public int Decoyed { get; init; }

    /// <summary>Shots whose guidance had gone inertial (pitbull) at resolution.</summary>
    public int Pitbull { get; init; }

    // --- the fuze-class geometry (the shots that closed to the gate) -----------

    /// <summary>Median miss distance (m, the swept closest approach) over the fuze-class shots.</summary>
    public double? MedianMissAtFuze { get; init; }

    /// <summary>Median terminal Pk (the roll's own probability) over the fuze-class shots.</summary>
    public double? MedianPkAtFuze { get; init; }

    /// <summary>Mean target peak G (the defensive effort) over the fuze-class shots.</summary>
    public double? MeanPeakG { get; init; }

    /// <summary>Fuze-class shots in the head-on aspect band (&lt; 45°).</summary>
    public int HeadOnAspect { get; init; }

    /// <summary>Fuze-class shots in the beam aspect band (45°-135°).</summary>
    public int BeamAspect { get; init; }

    /// <summary>Fuze-class shots in the tail-chase aspect band (&gt; 135°).</summary>
    public int TailAspect { get; init; }

    // --- the expired-class geometry --------------------------------------------

    /// <summary>Median closest approach (m, the per-tick swept/point minimum) over the expired-class shots: how close they ever got.</summary>
    public double? MedianClosestApproach { get; init; }
}

/// <summary>
/// The endgame report for a set of battles (F0): the per-weapon <see cref="WeaponEndgame"/>
/// aggregates plus the battle-wide totals. Built from the shot records
/// (<see cref="EndgameReport.From"/>), pooled across seeds by the validation matrix.
/// </summary>
public sealed record EndgameAggregate
{
    /// <summary>Per-weapon aggregates, ordered by weapon name (a stable reading order).</summary>
    public required IReadOnlyList<WeaponEndgame> Weapons { get; init; }

    /// <summary>Missile shots resolved across the set.</summary>
    public int TotalShots { get; init; }

    /// <summary>Kills across the set.</summary>
    public int TotalKills { get; init; }

    /// <summary>Wounds across the set.</summary>
    public int TotalWounds { get; init; }

    /// <summary>Pk-roll failures across the set.</summary>
    public int TotalPkFailures { get; init; }

    /// <summary>Shots that expired short across the set.</summary>
    public int TotalExpired { get; init; }

    /// <summary>Decoyed shots across the set.</summary>
    public int TotalDecoyed { get; init; }
}

/// <summary>
/// The endgame report (F0, Track F): the deterministic aggregate of the per-shot
/// <see cref="Endgame"/> instrumentation and its rendering for the <c>--validate</c> report.
/// The acceptance artifact of F0: a report that explains, per weapon, <i>why</i> shots miss
/// - the measurement F1-F4's abort/escalate clauses are keyed to (the plan's Track F rule:
/// measurement-first). Pure: a function of the shot records, never inside the sim loop.
/// </summary>
public static class EndgameReport
{
    /// <summary>
    /// Build the endgame aggregate from shot records. Records without endgame data (gun
    /// rounds, bombs - no seeker, no endgame model) are out of scope; every guided-missile
    /// record contributes its loss class and, when measurable, its geometry.
    /// </summary>
    public static EndgameAggregate From(IEnumerable<Shot> shots)
    {
        // Per-weapon running tallies (value-type tuples: read, mutate the copy, write back -
        // the same pattern the engagement outcome uses).
        var counts = new Dictionary<string, (int Shots, int Kills, int Wounds, int PkFailures, int Expired,
            int LeftArea, int Terrain, int Decoyed, int Pitbull, int HeadOn, int Beam, int Tail)>();
        // The fuze-class geometry samples (the shots that closed to the gate) and the
        // expired-class closest approaches - pooled per weapon for the medians.
        var fuzeMiss = new Dictionary<string, List<double>>();
        var fuzePk = new Dictionary<string, List<double>>();
        var fuzeG = new Dictionary<string, List<double>>();
        var expiredClosest = new Dictionary<string, List<double>>();

        foreach (var s in shots)
        {
            if (s.Endgame is not { } e) continue; // a gun round or a bomb: no endgame model

            var c = counts.TryGetValue(s.WeaponName, out var existing) ? existing : default;
            c.Shots++;
            if (s.Decoyed) c.Decoyed++;
            if (e.WentPitbull) c.Pitbull++;
            switch (s.Outcome)
            {
                case ShotOutcome.Kill: c.Kills++; break;
                case ShotOutcome.Hit: c.Wounds++; break;
                case ShotOutcome.Miss: c.PkFailures++; break;
                case ShotOutcome.Expired:
                case ShotOutcome.OutOfEnergy: c.Expired++; break;
                case ShotOutcome.LeftArea: c.LeftArea++; break;
                case ShotOutcome.TerrainImpact: c.Terrain++; break;
            }

            var fuzeClass = s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss;
            if (fuzeClass)
            {
                // The geometry behind the rolls: where the missile closed to, what Pk it
                // was rolled against, what G the defender was pulling, and from what aspect.
                // The miss distance is the synchronized swept fuze gate distance (the Pk
                // roll's geometry), stored separately from the whole-flight minimum. The fallback
                // keeps hand-built/legacy records readable; real fuze records set it.
                var missDist = e.MissDistanceAtFuze ?? s.ClosestApproach ?? e.MinDistance;
                if (missDist is { } ca) Add(fuzeMiss, s.WeaponName, ca);
                if (e.PkAtFuze is { } pk) Add(fuzePk, s.WeaponName, pk);
                Add(fuzeG, s.WeaponName, e.TargetPeakG);
                if (e.Aspect is { } asp)
                {
                    if (asp < Math.PI / 4) c.HeadOn++;
                    else if (asp <= 3 * Math.PI / 4) c.Beam++;
                    else c.Tail++;
                }
            }
            else if (s.Outcome is ShotOutcome.Expired or ShotOutcome.OutOfEnergy)
            {
                // How close the missile ever got before it died - the kinematics evidence.
                // Prefer the per-tick whole-flight minimum (swept surface geometry for a
                // dimensional aircraft, point geometry for a synthetic one); fall back to
                // the recorded closest approach for records that predate the tracker.
                var md = e.MinDistance ?? s.ClosestApproach;
                if (md is { } closest) Add(expiredClosest, s.WeaponName, closest);
            }

            counts[s.WeaponName] = c;
        }

        var weapons = new List<WeaponEndgame>(counts.Count);
        foreach (var (name, c) in counts)
        {
            weapons.Add(new WeaponEndgame
            {
                Weapon = name,
                Shots = c.Shots,
                Kills = c.Kills,
                Wounds = c.Wounds,
                PkFailures = c.PkFailures,
                Expired = c.Expired,
                LeftArea = c.LeftArea,
                TerrainImpacts = c.Terrain,
                Decoyed = c.Decoyed,
                Pitbull = c.Pitbull,
                MedianMissAtFuze = Median(fuzeMiss.GetValueOrDefault(name)),
                MedianPkAtFuze = Median(fuzePk.GetValueOrDefault(name)),
                MeanPeakG = Mean(fuzeG.GetValueOrDefault(name)),
                HeadOnAspect = c.HeadOn,
                BeamAspect = c.Beam,
                TailAspect = c.Tail,
                MedianClosestApproach = Median(expiredClosest.GetValueOrDefault(name)),
            });
        }
        weapons.Sort((a, b) => string.CompareOrdinal(a.Weapon, b.Weapon)); // a stable reading order

        return new EndgameAggregate
        {
            Weapons = weapons,
            TotalShots = counts.Values.Sum(c => c.Shots),
            TotalKills = counts.Values.Sum(c => c.Kills),
            TotalWounds = counts.Values.Sum(c => c.Wounds),
            TotalPkFailures = counts.Values.Sum(c => c.PkFailures),
            TotalExpired = counts.Values.Sum(c => c.Expired),
            TotalDecoyed = counts.Values.Sum(c => c.Decoyed),
        };
    }

    /// <summary>
    /// Render the aggregate as invariant-culture report lines: one loss-class line per
    /// weapon, the fuze-class geometry detail (when the weapon closed to the gate), the
    /// expired-class detail (when it expired short), and the battle-wide total. An aggregate
    /// with no missile shots renders a single explanatory line (the WWII leg is guns only -
    /// there is nothing to report there, and saying so is the honest output).
    /// </summary>
    public static IReadOnlyList<string> Render(EndgameAggregate a)
    {
        var lines = new List<string>();
        if (a.Weapons.Count == 0)
        {
            lines.Add("no guided-missile shots (guns and bombs carry no endgame model)");
            return lines;
        }

        foreach (var w in a.Weapons)
        {
            lines.Add($"{w.Weapon}: {w.Shots} {(w.Shots == 1 ? "shot" : "shots")} — {w.Kills} kill, {w.Wounds} wound, {w.PkFailures} Pk-failed, " +
                      $"{w.Expired} expired, {w.LeftArea} left-area, {w.TerrainImpacts} terrain, " +
                      $"{w.Decoyed} decoyed, {w.Pitbull} pitbull");

            var fuzeClass = w.Kills + w.Wounds + w.PkFailures;
            if (fuzeClass > 0)
                lines.Add($"    fuze outcomes ({fuzeClass}): median miss {Fmt(w.MedianMissAtFuze, "0.#")} m, " +
                          $"median Pk {Fmt(w.MedianPkAtFuze, "0.###")}, mean peak G {Fmt(w.MeanPeakG, "0.#")} — " +
                          $"aspect {w.HeadOnAspect} head-on / {w.BeamAspect} beam / {w.TailAspect} tail");
            if (w.Expired > 0)
                lines.Add($"    expired short ({w.Expired}): median closest approach {Fmt(w.MedianClosestApproach, "0")} m");
        }

        lines.Add($"Total: {a.TotalShots} {(a.TotalShots == 1 ? "shot" : "shots")} — {a.TotalKills} kill, {a.TotalWounds} wound, " +
                  $"{a.TotalPkFailures} Pk-failed, {a.TotalExpired} expired, {a.TotalDecoyed} decoyed");
        return lines;
    }

    private static void Add(Dictionary<string, List<double>> dict, string key, double value)
    {
        if (!dict.TryGetValue(key, out var list))
            dict[key] = list = new List<double>();
        list.Add(value);
    }

    private static double? Median(List<double>? values)
    {
        if (values is not { Count: > 0 }) return null;
        values.Sort();
        var mid = values.Count / 2;
        return values.Count % 2 == 1
            ? values[mid]
            : (values[mid - 1] + values[mid]) / 2.0;
    }

    private static double? Mean(List<double>? values) => values is { Count: > 0 } ? values.Average() : null;

    private static string Fmt(double? v, string fmt) =>
        v is { } x ? x.ToString(fmt, CultureInfo.InvariantCulture) : "n/a";
}
