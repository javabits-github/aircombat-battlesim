using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// G4 - EM-diagram validation. The review's data-calibration ask (item 2) closes with a
/// check that each airframe's <i>sustained</i> and <i>instantaneous</i> turn at the two
/// combat altitudes (5 km / 10 km) stays inside the plausible envelope for its era - so a
/// bad thrust/drag/mass/wing-area number is caught here, at the airframe level, instead of
/// surfacing as a strange kill ratio 100 seeds later.
///
/// <para><b>What "published EM envelope" means here, honestly.</b> A true per-type EM
/// diagram (turn rate vs. velocity at altitude) is published for only a handful of types -
/// a few cold-war US/Soviet fighters from declassified test reports, a couple of modern
/// types from open sources. For the other ~25 airframes in the roster no published envelope
/// exists, and inventing per-type turn references would be exactly the fabricated precision
/// G1 (aspect RCS) and G2 (IRST) refused. So the envelope here is a <i>physics-anchored
/// plausibility band</i> per era: the bounds are argued from the aerodynamics (thrust-
/// limited sustained turn, G-limit-and-wing-loading-limited instantaneous turn, the few
/// historically known extremes) with a documented margin, not read off a per-type table.
/// This is the same "honest band + explicit roster" principle the track has used throughout.</para>
///
/// <para><b>The two measures.</b> <i>Sustained</i> turn rate is the peak of
/// <see cref="Aircraft.SustainedTurnRate"/> over a speed sweep at <b>military power</b>
/// (afterburner off - the strict "sustained" reading: the turn the airframe can hold
/// indefinitely, not the fuel-hungry boost). <i>Instantaneous</i> turn rate is
/// <see cref="Aircraft.InstantaneousTurnRate"/> evaluated <b>at corner speed</b>: there the
/// wing's lift capacity exactly equals the structural G-limit, so the evasion card's
/// 1.8x transient factor (<see cref="AI.DefenderProfile.HardGFactor"/>) is nulled by the
/// lift cap and the property returns the airframe's <i>physical</i> max-G turn - the
/// published-EM-comparable number, not the policy-inflated sweep peak. The third test is
/// the T4.2c physics invariant applied to the whole roster: turn rate falls with altitude.</para>
///
/// <para><b>Acceptance.</b> Every airframe either sits inside its era's envelope or is on
/// the dated <see cref="EmExceptions"/> list. The list is empty today - every airframe is
/// inside its envelope - and it exists so a future data edit that pushes an airframe out
/// lands here with a date and a reason instead of being hidden.</para>
/// </summary>
public class EmEnvelopeTests
{
    private const double Deg = 180.0 / Math.PI;

    /// <summary>The two combat altitudes the plan names (5 km / 10 km).</summary>
    private static readonly int[] Altitudes = [5_000, 10_000];

    /// <summary>The fictional type - no real-world envelope to be held against (exempt).</summary>
    private const string Fictional = "Fencer";

    /// <summary>
    /// The eight early cold-war jets. The WWII props are flagged by
    /// <see cref="AircraftModel.Propeller"/>; everything else that is not the Fencer is a
    /// modern jet. The three eras are the same grouping the <c>AircraftDataTests</c>
    /// reference table uses. K1 adds a fourth class - the support airframes (AWACS, tanker),
    /// told apart by <see cref="AircraftModel.Role"/> - whose transport-category physics
    /// put both turn measures below every fighter band.
    /// </summary>
    private static readonly HashSet<string> ColdWarJets = new()
    {
        "F-86F Sabre", "F-4C Phantom II", "F-5E Tiger II", "F-104S Starfighter",
        "MiG-15bis", "MiG-21bis", "Su-15", "MiG-23ML",
    };

    /// <summary>
    /// Airframes that fall outside their era's envelope but are deliberately so, keyed by
    /// name with a dated rationale. <b>Empty today</b> - every airframe is inside its
    /// envelope at both altitudes. A future data edit that pushes an airframe out belongs
    /// here (date + reason), not hidden by widening the band.
    /// </summary>
    private static readonly Dictionary<string, string> EmExceptions = new();

    /// <summary>
    /// The plausible sustained/instantaneous turn envelope (deg/s) for one era at one
    /// altitude. The bounds are argued in <see cref="Band"/>; the margins are the
    /// documented tolerance.
    /// </summary>
    private sealed record Envelope(double SusMin, double SusMax, double InstMin, double InstMax);

    /// <summary>
    /// The era envelopes. Sustained bounds are thrust-limited (a fighter that cannot hold
    /// a turn is below the floor; nothing fielded sustains more than ~16°/s at military
    /// power, so ~18 is the ceiling). Instantaneous bounds are G-limit-and-wing-loading-
    /// limited (the Zero, the best WWII turner, peaks near 35°/s at corner speed, so a prop
    /// above ~40 has an implausibly low corner speed - a wing area too big for its weight;
    /// below ~20 a plausible-G fighter cannot turn at all). All bounds fall with altitude
    /// (thinner air raises corner speed and bleeds sustained thrust). The K1 support class
    /// (the E-3, the KC-135R) is transport-category physics - a ~2.5 g limit and a
    /// 707/737-class wing loading put both measures well below the fighters' bands (the
    /// argument is in the switch below; the bounds are measured, not guessed).
    /// </summary>
    private static Envelope Band(string era, int alt) => era switch
    {
        "prop" => alt == 5_000
            ? new Envelope(3, 16, 20, 40)
            : new Envelope(2, 12, 14, 32),
        "coldwar" => alt == 5_000
            ? new Envelope(6, 18, 16, 26)
            : new Envelope(3, 12, 12, 20),
        // K1 support airframes: transport-category physics - a ~2.5 g structural limit and
        // 707/737-class wing loading (521-647 kg/m^2). Sustained is thrust-limited at T/W
        // ~0.25 with no reheat (measured: the E-3 4.6/2.4, the KC-135R 4.3/2.3 deg/s at
        // 5/10 km); instantaneous is the G-limited corner turn (measured: 9.6/7.2 and
        // 8.6/6.4 deg/s) - the ceiling sits below the fighters' floor because a turn above
        // ~14 deg/s at 5 km implies a fighter-class wing loading (~315 kg/m^2), not a
        // transport's; the floors catch an airframe that cannot hold a station-keeping turn.
        "support" => alt == 5_000
            ? new Envelope(1.5, 8, 4, 14)
            : new Envelope(1.0, 6, 3, 11),
        _ => alt == 5_000 // modern
            ? new Envelope(5, 18, 18, 30)
            : new Envelope(3, 12, 13, 23),
    };

    private static string EraOf(AircraftModel m) =>
        m.Role != AirframeRole.Fighter ? "support"
        : m.Propeller ? "prop"
        : ColdWarJets.Contains(m.Name) ? "coldwar"
        : "modern";

    /// <summary>A clean, undamaged, full-throttle airframe at altitude/speed.</summary>
    private static Aircraft Build(AircraftModel m, double alt, double speed, bool afterburner) => new(1)
    {
        Callsign = "EM",
        Faction = Faction.Blue,
        Model = m,
        Loadout = new Loadout(),
        Pos = new Vec3(0, 0, alt),
        Speed = speed,
        ClimbRate = 0,
        Heading = 0,
        Bank = 0,
        Throttle = 1.0,
        Afterburner = afterburner,
        Fuel = m.FuelCapacity,
        Integrity = 1.0,
        EngineOn = true,
    };

    /// <summary>
    /// The airframe's sustained (peak over a military-power speed sweep) and instantaneous
    /// (at corner speed) turn rate, both in deg/s, at <paramref name="alt"/>.
    /// </summary>
    private static (double Sustained, double Instantaneous) Measure(AircraftModel m, int alt)
    {
        var bestSus = 0.0;
        for (var v = Math.Max(50.0, m.StallSpeed * 1.05); v <= m.MaxSpeed; v += 2.0)
        {
            var sus = Build(m, alt, v, afterburner: false).SustainedTurnRate * Deg;
            if (sus > bestSus) bestSus = sus;
        }

        // Corner speed does not depend on the current speed, so a seed aircraft at any
        // speed gives it; re-build at the corner speed to read the physical max-G turn.
        var corner = Build(m, alt, 100.0, afterburner: false).CornerSpeed;
        var inst = Build(m, alt, corner, afterburner: false).InstantaneousTurnRate * Deg;
        return (bestSus, inst);
    }

    [Fact]
    public void Sustained_Turn_Is_Within_The_Class_Envelope()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        foreach (var (_, m) in roster)
        {
            if (m.Name == Fictional || EmExceptions.ContainsKey(m.Name)) continue;
            var era = EraOf(m);
            foreach (var alt in Altitudes)
            {
                var (sus, _) = Measure(m, alt);
                var band = Band(era, alt);
                Assert.True(sus >= band.SusMin && sus <= band.SusMax,
                    $"{m.Name}: sustained turn {sus:F1}°/s at {alt / 1000} km is outside the " +
                    $"{era} envelope [{band.SusMin}, {band.SusMax}]°/s — check thrust, drag, mass, " +
                    $"or wing area (or add a dated entry to EmExceptions with a rationale).");
            }
        }
    }

    [Fact]
    public void Instantaneous_Turn_Is_Within_The_Class_Envelope()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        foreach (var (_, m) in roster)
        {
            if (m.Name == Fictional || EmExceptions.ContainsKey(m.Name)) continue;
            var era = EraOf(m);
            foreach (var alt in Altitudes)
            {
                var (_, inst) = Measure(m, alt);
                var band = Band(era, alt);
                Assert.True(inst >= band.InstMin && inst <= band.InstMax,
                    $"{m.Name}: instantaneous turn {inst:F1}°/s at {alt / 1000} km (corner speed) " +
                    $"is outside the {era} envelope [{band.InstMin}, {band.InstMax}]°/s — check the " +
                    $"G-limit and wing loading (or add a dated entry to EmExceptions with a rationale).");
            }
        }
    }

    [Fact]
    public void Turn_Rate_Falls_With_Altitude()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        foreach (var (_, m) in roster)
        {
            if (m.Name == Fictional || EmExceptions.ContainsKey(m.Name)) continue;
            var (susLow, instLow) = Measure(m, 5_000);
            var (susHigh, instHigh) = Measure(m, 10_000);
            Assert.True(susHigh < susLow,
                $"{m.Name}: sustained turn must fall with altitude (T4.2c), but {susLow:F1}°/s at " +
                $"5 km does not exceed {susHigh:F1}°/s at 10 km.");
            Assert.True(instHigh < instLow,
                $"{m.Name}: instantaneous turn must fall with altitude (T4.2c), but {instLow:F1}°/s " +
                $"at 5 km does not exceed {instHigh:F1}°/s at 10 km.");
        }
    }
}