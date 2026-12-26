using System.Globalization;
using AirCombat.Core;

namespace AirCombat.Terminal;

/// <summary>
/// The end-of-battle weapon summary: what the battle's shot records say about who fired
/// what, at what range, and with what effect. Four sections, each printed only when it
/// has content:
///
/// <list type="bullet">
/// <item><b>Weapon performance</b> - the per-weapon table the validation harness
/// measures from (the <c>Weapons</c> dictionary of
/// <see cref="AirCombat.Core.Validation.EngagementOutcome"/>): shots, kills, damaging
/// hits, and the implied Pk. The overview before the detail.</item>
/// <item><b>Missile shots</b> - one row per missile / bomb resolution, in resolution
/// order: the launcher and target by name, the outcome (Hit = damaged and survived,
/// Kill = destroyed, Miss = the fuze roll failed, and the flyout failures), the launch
/// range (the engagement geometry the shot was fired from), the closest approach, the
/// damage the hit removed (the structural integrity delta, 0..1 - "-" when the shot
/// damaged nothing), and the notes (a decoy, a pitbull guidance loss, the terminal Pk
/// the roll was tested against). Gun rounds are excluded - they dominate the count (a
/// 20k-tick battle runs ~1000 of them) and would bury the table; they get their own
/// aggregate below.</item>
/// <item><b>Gun fire</b> - the gun rounds aggregated per launcher: rounds, hits, kills
/// (a gun's Pk is low; the hits are the honest "is this gun doing anything" signal).</item>
/// <item><b>Kills by launcher</b> - the resolved kill timeline (<see cref="AarReport"/>)
/// grouped per launcher, with the weapon breakdown.</item>
/// </list>
///
/// <para>A <b>pure observer</b> over the sim's diagnostic records: it reads, formats,
/// and prints - it never mutates and never touches the RNG, so it cannot affect the
/// battle (the <see cref="Shot"/> contract). All numbers print in the invariant culture
/// (the terminal runs on machines whose console culture may be comma-decimal); ranges
/// print in metres below 1 km and kilometres above it, the battle-report scale (the
/// cockpit's feet/knots convention lives in <see cref="DisplayUnits"/> and the HUD).</para>
/// </summary>
internal static class BattleSummary
{
    /// <summary>Print the weapon summary of a battle (no-op when it recorded no shots).</summary>
    internal static void Print(BattleSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.ShotRecords.Count == 0) return;

        // The K4 observer: the per-weapon tally (the validation harness's own measurement)
        // and the kill timeline with its participants resolved to names.
        var aar = AarReport.Of(sim, sim.Area.Name);
        PrintWeaponPerformance(aar);
        PrintMissileLog(sim);
        PrintGunFire(sim);
        PrintKillTally(aar);
    }

    // --- weapon performance (the overview) ----------------------------------

    private static void PrintWeaponPerformance(AarReport aar)
    {
        var weapons = aar.Outcome.Weapons;
        if (weapons.Count == 0) return;

        Console.WriteLine();
        Console.WriteLine("Weapon performance:");
        Console.WriteLine($"  {"weapon",-12} {"shots",6} {"kills",6} {"hits",6} {"Pk",7}");
        // Sorted by shots (then name): the dictionary's enumeration order never leaks
        // into the output (the same determinism rule the launch-gate block follows).
        foreach (var (name, w) in weapons.OrderByDescending(kv => kv.Value.Shots).ThenBy(kv => kv.Key))
            Console.WriteLine($"  {name,-12} {w.Shots,6} {w.Kills,6} {w.DamagingHits,6} {Inv(w.Pk, "F3"),7}");
    }

    // --- the per-shot missile log -------------------------------------------

    private static void PrintMissileLog(BattleSimulation sim)
    {
        var shots = sim.ShotRecords.Where(s => s.WeaponName != "gun").ToList();
        if (shots.Count == 0) return; // a guns-only battle (WWII): the gun aggregate speaks

        Console.WriteLine();
        Console.WriteLine($"Missile shots ({shots.Count}):");
        Console.WriteLine($"  {"T+",-9} {"missile",-10} {"launcher",-23} {"target",-23} {"outcome",-13} {"range",9} {"closest",9} {"dmg",6}  notes");
        foreach (var s in shots)
        {
            var target = s.TargetId is { } id ? NameOf(sim, id) : "-";
            var notes = new List<string>();
            if (s.Decoyed) notes.Add("decoy");
            if (s.Endgame is { WentPitbull: true }) notes.Add("pitbull");
            if (s.Endgame?.PkAtFuze is { } pk) notes.Add($"Pk {Inv(pk, "F2")}");

            // The damage column: the structural integrity delta (0..1) the hit removed -
            // "-" when the shot damaged nothing (a miss, a flyout failure, a bomb blast
            // that hurt nobody).
            var dmg = s.Damage is { } d ? Inv(d, "F2") : "-";

            var line =
                $"  {Clock(s.Time),-9} {s.WeaponName,-10} " +
                $"{s.LauncherFaction,-5} {NameOf(sim, s.LauncherId),-17} → " +
                $"{(s.TargetFaction?.ToString() ?? "-"),-5} {target,-17} " +
                $"{s.Outcome,-13} {Dist(s.LaunchRange),9} {Dist(Closest(s)),9} {dmg,6}";
            if (notes.Count > 0) line += $"  {string.Join(" ", notes)}";
            Console.WriteLine(line.TrimEnd());
        }
    }

    /// <summary>
    /// The closest distance the missile got to the target over its whole flight. Real shot
    /// records already combine the terminal fuze/delivery distance with the per-tick
    /// whole-flight tracker (<see cref="Endgame.MinDistance"/>); taking the tighter value
    /// also keeps hand-built/legacy records consistent. Dimensional aircraft use
    /// oriented-surface geometry; synthetic zero-dimension models retain point-to-point
    /// geometry. For a flyout failure the whole-flight minimum is the answer - a terrain
    /// impact or expiry far from the target is not a closest approach. A bomb carries no
    /// endgame model, so it uses the record's delivery measurement. Never fabricates a value
    /// when none was measured.
    /// </summary>
    private static double? Closest(Shot s)
    {
        var gate = s.ClosestApproach;
        var tracked = s.Endgame?.MinDistance;
        if (gate is { } g && tracked is { } t) return Math.Min(g, t);
        return tracked ?? gate;
    }

    // --- the gun aggregate ---------------------------------------------------

    private static void PrintGunFire(BattleSimulation sim)
    {
        var guns = sim.ShotRecords.Where(s => s.WeaponName == "gun").ToList();
        if (guns.Count == 0) return;

        Console.WriteLine();
        Console.WriteLine("Gun fire (by launcher):");
        Console.WriteLine($"  {"launcher",-23} {"rounds",8} {"hits",8} {"kills",8}");
        foreach (var g in guns.GroupBy(s => s.LauncherId)
                              .OrderByDescending(gr => gr.Count())
                              .ThenBy(gr => NameOf(sim, gr.Key)))
        {
            var hits = g.Count(s => s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill);
            var kills = g.Count(s => s.Outcome == ShotOutcome.Kill);
            Console.WriteLine($"  {g.First().LauncherFaction,-5} {NameOf(sim, g.Key),-17} {g.Count(),8} {hits,8} {kills,8}");
        }
    }

    // --- the kill tally ------------------------------------------------------

    private static void PrintKillTally(AarReport aar)
    {
        if (aar.Kills.Count == 0) return;

        Console.WriteLine();
        Console.WriteLine("Kills by launcher:");
        Console.WriteLine($"  {"launcher",-23} {"kills",6}  weapons");
        foreach (var grp in aar.Kills.GroupBy(k => k.LauncherId)
                                     .OrderByDescending(g => g.Count())
                                     .ThenBy(g => g.First().Launcher))
        {
            var first = grp.First();
            // The weapon breakdown: "AIM-120D x2, gun" (a weapon fired once carries no
            // count), most-fired first, then by name - deterministic.
            var breakdown = string.Join(", ", grp.GroupBy(k => k.Weapon)
                                                 .OrderByDescending(w => w.Count())
                                                 .ThenBy(w => w.Key)
                                                 .Select(w => w.Count() > 1 ? $"{w.Key} x{w.Count()}" : w.Key));
            Console.WriteLine($"  {first.LauncherFaction,-5} {first.Launcher,-17} {grp.Count(),6}  {breakdown}");
        }
    }

    // --- formatting helpers ---------------------------------------------------

    /// <summary>
    /// Format a number with the invariant culture (a "." decimal separator) - the same
    /// contract as the CSV writers: the summary prints on machines whose console culture
    /// may be comma-decimal, and the table must not sprout "24,3 km".
    /// </summary>
    private static string Inv(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);

    /// <summary>
    /// The battle clock as <c>T+mm:ss.f</c> (the shot log's time column). The minutes are
    /// the truncated whole minutes and the seconds the remainder - never a rounded pair
    /// (a rounded minute with a truncated second sprouts a minute off near the boundary:
    /// 171.5 s would read "03:51.5" instead of "02:51.5"). The remainder truncates to
    /// tenths, so the column can never read "60.0".
    /// </summary>
    private static string Clock(double seconds)
    {
        var mins = (int)(seconds / 60);
        var secs = Math.Floor((seconds - mins * 60) * 10) / 10;
        return $"T+{Inv(mins, "00")}:{Inv(secs, "00.0")}";
    }

    /// <summary>
    /// A distance at battle-report scale: metres below 1 km ("850 m"), kilometres above
    /// it ("24.3 km"); "-" when the quantity was not recorded (a gun round's launch
    /// range, a shot with no live target's closest approach).
    /// </summary>
    private static string Dist(double? metres) => metres is not { } d
        ? "-"
        : d < 1000 ? $"{Inv(d, "F0")} m"
        : $"{Inv(d / 1000, "F1")} km";

    /// <summary>
    /// Resolve an entity id to its display name - the aircraft's callsign (the radio
    /// identity), a ground unit's or ship's name, or <c>#id</c> when nothing resolves
    /// (defensive; the same resolution the AAR's kill timeline carries).
    /// </summary>
    private static string NameOf(BattleSimulation sim, int id) =>
        sim.GetAircraft(id) is { } a ? a.Callsign
        : sim.GetGroundUnit(id) is { } g ? g.Name
        : sim.GetShip(id) is { } s ? s.Name
        : $"#{id}";
}
