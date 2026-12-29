using System.Globalization;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.ManeuverDemo;

/// <summary>
/// The console gallery: a header block (the airframe, the harness contract, the stage),
/// one block per maneuver (entry, the commands the law emitted, how it was flown, the
/// heading/altitude/speed/bank/G deltas, the classified exit), and a summary table.
/// Every number is invariant-culture - the report is grep-friendly and reproducible.
/// </summary>
internal static class GalleryReport
{
    private const int Width = 100;

    /// <summary>The header: the airframe + the harness contract (what the demo is, what
    /// it bypasses, what the reference proxy is, the stage constants).</summary>
    public static void PrintHeader(AircraftModel model, CliOptions opts, int count)
    {
        var line = new string('═', Width);
        Console.WriteLine(line);
        Console.WriteLine($" AIRCOMBAT · MANEUVER GALLERY — {count} combat maneuvers · one airframe · pure BFM harness");
        Console.WriteLine(line);
        Console.WriteLine($" Airframe    {model.Name} (data/aircraft/{opts.Airframe}.json)");
        Console.WriteLine($"              MaxSpeed {model.MaxSpeed:F0} m/s · StallSpeed {model.StallSpeed:F0} m/s · MaxG {model.MaxG:F0}");
        Console.WriteLine(" Harness     BfmController.Commands → FlightModel.Step @ 0.1 s — the laws command raw");
        Console.WriteLine("              (the Pilot's G-cap shaper is bypassed); the flight model resolves them");
        Console.WriteLine("              against the airframe's limits. No AI state machine, no sensors, no weapons.");
        Console.WriteLine(" Exit rules  Durations min 1.0 s + safety cap; ShouldExit on the pre-step state —");
        Console.WriteLine("              the pilot's StepManeuver ordering, mirrored exactly.");
        Console.WriteLine(" Reference   Fixed-velocity proxy bandit (no law flies it): the frozen tail chase /");
        Console.WriteLine("              closing guns target each family's laws read their geometry against.");
        Console.WriteLine(" Element     The six element tactics fly as two ships: the leader (Demo) and a wingman");
        Console.WriteLine("              (Wing) join in formation at the segment's entry, each flying its own");
        Console.WriteLine("              side's law against the same bandit until both have exited.");
        Console.WriteLine(" Reset       Per segment: wings level, designed entry speed, full tank, pristine;");
        Console.WriteLine("              position + heading carry — one continuous flight.");
        Console.WriteLine($" Spacing     {DemoDefaults.GapSeconds:F0} s straight-and-level between maneuvers (the pilot's neutral,");
        Console.WriteLine("              speed held by thrust = drag) — clean ground-track separation in Tacview;");
        Console.WriteLine("              no gap after the last maneuver.");
        Console.WriteLine($" Stage       Clear weather · ground 0 m · {DemoDefaults.EntryAltitude:F0} m entry · geo anchor {DemoDefaults.OriginLat}°N {DemoDefaults.OriginLon}°E");
        Console.WriteLine(new string('─', Width));
        Console.WriteLine();
    }

    /// <summary>One maneuver's block: entry / commands / flown / deltas / profile.</summary>
    public static void PrintManeuver(ManeuverResult r, int index, int total)
    {
        var min = BfmController.Durations(r.Kind).MinDuration;
        var max = BfmController.CommitBackstop(r.Kind);
        var scope = Maneuvers.Scope(r.Kind);
        var scopeLabel = scope == ManeuverScope.Element
            ? "element tactic (two ships: leader + wing)"
            : "solo";
        var purpose = Maneuvers.Purpose(r.Kind).ToString().ToLowerInvariant();

        var title = $" {index:00}/{total:00} · {ManeuverCatalog.Name(r.Kind).ToUpperInvariant()} ";
        var rule = new string('─', Math.Max(4, Width - title.Length - purpose.Length - 4));
        Console.WriteLine($"{title}{rule}  {purpose} · {scopeLabel}");

        // Entry: the designed state the law was given.
        var entryHeading = Wrap360(Deg(r.EntryHeading));
        Console.WriteLine($"   entry     {r.EntrySpeed:F0} m/s · {r.EntryAltitude:F0} m · wings level · hdg {entryHeading:F0}° · ref {ManeuverCatalog.DescribeReference(r.Entry)}{(r.Entry.RefSpeedDelta != 0 ? $" ({-r.Entry.RefSpeedDelta:F0} m/s slower)" : " (co-moving)")}");

        // Commands: what the law emitted at the entry tick (the design intent) + the
        // per-tick aggregates (the closed loop varies them with the fight).
        var c0 = r.Samples[0].Commands;
        var turnLabel = F(c0.Turn, "F2");
        var sat = Math.Abs(c0.Turn) >= BfmController.MaxTurn - 1e-9 ? " — saturated" : "";
        Console.WriteLine($"   commands  turn {turnLabel} rad/s ({Deg(c0.Turn):F0}°/s{sat}) · climb {F(c0.Climb, "F0")} m/s · roll {F(c0.Roll, "F2")} rad/s · throttle {F(c0.Throttle, "F2")} · AB {(c0.Afterburner ? "on" : "off")}");

        // Flown: the duration, the clock bounds, and the classified exit.
        Console.WriteLine($"   flown     {F(r.Duration, "F1")} s (min {F(min, "F1")} · cap {F(max, "F1")}) · exit: {r.ExitReason}");

        // Deltas: the gallery's headline numbers (heading/altitude/speed/bank/G).
        var exitBank = Deg(MathUtil.WrapAngle(r.Samples[^1].Bank));
        Console.WriteLine($"   deltas    Δhdg {Signed(r.DeltaHeadingDeg, "F0")}° · Δalt {Signed(r.DeltaAltitude, "F0")} m · {r.EntrySpeed:F0} → {r.ExitSpeed:F0} m/s ({Signed(r.DeltaSpeed, "F0")}) · bank {exitBank:F0}° (peak {r.PeakBankDeg:F0}°) · peak G {F(r.PeakG, "F1")}");

        // Profile: the shape's other signatures (path, roll, AB, the command means).
        // The climb pair is the energy family's lesson: what the law commanded vs what
        // the flight model's excess-power gate let fly (at supersonic part power the
        // commanded climb resolves to ~0 - the airframe is already below thrust=drag).
        Console.WriteLine($"   profile   path {r.PathLength / 1000.0:F2} km · roll extent {r.RollExtentDeg:F0}° · AB {F(r.AbSeconds, "F1")} s · mean |turn| {F(r.MeanTurn, "F2")} rad/s · climb cmd {F(r.MeanClimb, "F0")} / flown {Signed(r.FlownClimb, "F0")} m/s · mean throttle {F(r.MeanThrottle, "F2")}");

        // The element's wingman: where it joined (the formation offset + the role its
        // complementary side gives it), then its own flown/exit/delta line - the tactic's
        // two halves, each jet's record in the leader's terms.
        if (r.Wingman is { } w && ManeuverCatalog.Wingman(r.Kind) is { } place)
        {
            var lateral = place.Lateral != 0
                ? $" · {Math.Abs(place.Lateral):F0} m {(place.Lateral > 0 ? "right" : "left")}"
                : "";
            Console.WriteLine($"   wingman   joins {place.Back:F0} m astern{lateral} · side {-r.Entry.Side:+0;-0;0} · role \"{place.Role}\"");
            var tailNote = w.Tail is { Count: > 0 }
                ? $" · flies neutral {F(w.Tail.Count * ManeuverFlight.Dt, "F1")} s to the segment's end"
                : "";
            Console.WriteLine($"   wingman   {F(w.Duration, "F1")} s (min {F(min, "F1")} · cap {F(max, "F1")}) · exit: {w.ExitReason} · Δhdg {Signed(w.DeltaHeadingDeg, "F0")}° · Δalt {Signed(w.DeltaAltitude, "F0")} m · {w.EntrySpeed:F0} → {w.ExitSpeed:F0} m/s ({Signed(w.DeltaSpeed, "F0")}) · peak G {F(w.PeakG, "F1")}{tailNote}");
        }

        Console.WriteLine();
    }

    /// <summary>The summary table + the totals line.</summary>
    public static void PrintSummary(IReadOnlyList<ManeuverResult> results, double totalTime, CliOptions opts)
    {
        Console.WriteLine($" SUMMARY ────────────────────────────────────────────────────────────────────────────────────────────────");
        Console.WriteLine($"  #  {"MANEUVER",-24} {"PURPOSE",-14} {"SCOPE",-9} {"DUR(s)",7}  {"END",-5} {"ΔHDG",6} {"ΔALT(m)",8} {"ΔV(m/s)",8} {"PK BANK",8} {"PK G",5}");
        for (var i = 0; i < results.Count; i++)
        {
            var r = results[i];
            var scope = Maneuvers.Scope(r.Kind) == ManeuverScope.Element ? "element" : "solo";
            var end = r.ExitedByCondition ? "cond" : "cap";
            Console.WriteLine(
                $"  {i + 1:00}  {Trunc(ManeuverCatalog.Name(r.Kind), 24),-24} {Maneuvers.Purpose(r.Kind).ToString().ToLowerInvariant(),-14} {scope,-9} {F(r.SegmentSeconds, "F1"),7}  {end,-5} {Signed(r.DeltaHeadingDeg, "F0") + "°",6} {F(r.DeltaAltitude, "F0"),8} {Signed(r.DeltaSpeed, "F0"),8} {r.PeakBankDeg.ToString("F0", CultureInfo.InvariantCulture) + "°",8} {F(r.PeakG, "F1"),5}");
        }

        Console.WriteLine($"  {'─',-24} {'─',-14} {'─',-9} {'─',7}  {'─',-5} {'─',6} {'─',8} {'─',8} {'─',8} {'─',5}");
        var last = results[^1];
        var first = results[0];
        var maneuverTime = results.Sum(r => r.SegmentSeconds);
        var gapTime = totalTime - maneuverTime;
        Console.WriteLine($"  {results.Count} maneuvers · {F(totalTime, "F1")} s total ({F(maneuverTime, "F1")} s maneuvering + {F(gapTime, "F1")} s spacing at {DemoDefaults.GapSeconds:F0} s between each) · altitude {first.EntryAltitude:F0} → {last.ExitAltitude:F0} m (one continuous flight - it wanders between segments; every segment re-enters at its designed speed)");
        if (opts.NoAcmi)
            Console.WriteLine("  ACMI: skipped (--no-acmi)");
        else
            Console.WriteLine($"  ACMI: {opts.AcmiPath} (TacView: open it — the event log narrates each segment)");
        Console.WriteLine("  Deterministic: no RNG — the same airframe + catalog reproduce this gallery byte-for-byte.");
        Console.WriteLine("  element tactics fly as two ships (leader + wingman on complementary sides): the row is the");
        Console.WriteLine("  leader's, DUR is the segment (the longer jet); each block carries the wingman's own record.");
    }

    // --- formatting helpers ---------------------------------------------------------------

    private static double Deg(double rad) => rad * 180.0 / Math.PI;

    private static double Wrap360(double deg)
    {
        var d = deg % 360.0;
        return d < 0 ? d + 360.0 : d;
    }

    private static string F(double v, string fmt) => v.ToString(fmt, CultureInfo.InvariantCulture);

    private static string Signed(double v, string fmt) => (v >= 0 ? "+" : "") + v.ToString(fmt, CultureInfo.InvariantCulture);

    private static string Trunc(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}