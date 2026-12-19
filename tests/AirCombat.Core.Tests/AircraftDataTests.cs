using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// The plausibility gate for the shipped aircraft data (T1.3). The range checks in
/// <see cref="JsonLoadingTests"/> only prove a value is *somewhere* in a sane band; this
/// checks it is close to the *real* airframe. Each non-fictional airframe is compared
/// against a table of reference values (top speed, engine figure, wing loading) with
/// tolerance bands (+/-15% speed, +/-20% engine figure, +/-25% wing loading). A data file that
/// drifts outside a band - e.g. a MiG-15 with a 2x thrust or a Zero at 55% too fast -
/// fails here instead of silently inverting an era's balance.
///
/// <para>The engine figure is thrust-to-weight for jets and power-to-weight (W/kg) for
/// propeller aircraft (T4.2a): a piston engine's published rating is its shaft power, not
/// its thrust, so that is what the gate checks for props.</para>
///
/// The fictional <c>Fencer</c> (the skirmish default and physics-test fixture) is exempt:
/// it is deliberately "in the ballpark of modern 4th/5th gen fighters", not a real type,
/// so it has no real-world reference to be checked against.
/// </summary>
public class AircraftDataTests
{
    /// <summary>
    /// A real airframe's reference values: <see cref="TopSpeed"/> (m/s),
    /// <see cref="Tw"/> (thrust-to-weight - jets only; 0 for props),
    /// <see cref="PowW"/> (power-to-weight, W/kg - props only; 0 for jets), and
    /// <see cref="WingLoading"/> (kg/m^2). These are the published figures for the type,
    /// independent of the sim data.
    /// </summary>
    private sealed record Ref(double TopSpeed, double Tw, double WingLoading, double PowW = 0);

    /// <summary>
    /// Reference values for every real (non-fictional) shipped airframe, keyed by the name
    /// each data file declares. The fictional Fencer is deliberately absent (it is exempt).
    /// </summary>
    private static readonly Dictionary<string, Ref> References = new()
    {
        // --- Modern (eighteen) ---
        ["F-35C Lightning II"] = new(540, 0.90, 500),
        ["F-35A Lightning II"] = new(540, 1.00, 500),
        ["F-22 Raptor"]        = new(760, 1.20, 330),
        ["F-15EX Eagle II"]    = new(850, 1.50, 350),
        ["F-16 Fighting Falcon"] = new(680, 1.50, 350),
        ["F/A-18F Super Hornet"] = new(610, 1.50, 360),
        ["Eurofighter Typhoon"] = new(680, 1.40, 380),
        ["Su-35S Flanker-E"]   = new(760, 1.30, 380),
        ["J-20 Mighty Dragon"] = new(680, 1.00, 420),
        ["Rafale C"]           = new(610, 1.90, 300),
        ["Gripen E"]           = new(540, 1.50, 270),
        ["MiG-29 Fulcrum"]     = new(700, 1.50, 360),
        ["J-10C Vigorous Dragon"] = new(620, 1.30, 280),
        ["Su-30SM Flanker-H"]  = new(680, 1.50, 270),
        ["Su-34 Fullback"]     = new(680, 1.10, 350),
        ["MiG-31 Foxhound"]    = new(950, 1.10, 380),
        ["MiG-35 Fulcrum-E"]   = new(680, 2.00, 360),
        // The Su-27: the classic Flanker — 2x AL-31F at the published afterburner figure
        // (2x 12,500 kgf = 245 kN), 2,500 km/h (~700 m/s), ~274 kg/m^2 (17 t over 62 m^2).
        ["Su-27 Flanker"]      = new(700, 1.45, 275),
        // --- Cold-war early jets (eight) ---
        ["F-86F Sabre"]        = new(310, 0.40, 280),
        ["F-4C Phantom II"]    = new(650, 1.40, 440),
        ["F-5E Tiger II"]      = new(545, 0.60, 400),
        ["F-104S Starfighter"] = new(650, 1.10, 320),
        ["MiG-15bis"]          = new(300, 0.42, 280),
        ["MiG-21bis"]          = new(650, 1.00, 480),
        ["Su-15"]              = new(700, 1.50, 270),
        ["MiG-23ML"]           = new(700, 1.30, 390),
        // --- WWII props (eight) ---
        // T4.2a: the engine figure is power-to-weight (W/kg, the published shaft-power
        // rating over the type's weight), not thrust-to-weight. T4.2(d): these published
        // figures are the sea-level calibration targets the flight data is derived from.
        ["P-51D Mustang"]      = new(195.3, 0, 180, 284),
        ["Spitfire Mk IX"]     = new(182.5, 0, 212, 244),
        ["F4U-4 Corsair"]      = new(199.2, 0, 204, 241),
        ["Yak-9"]              = new(182.5, 0, 179, 253),
        ["Bf 109 G-6"]         = new(177.8, 0, 235, 286),
        ["Fw 190 A-8"]         = new(181.1, 0, 344, 226),
        ["A6M5 Zero"]          = new(156.9, 0, 128, 309),
        ["Bf 110 C-4"]         = new(156.4, 0, 111, 296),
        // --- K1 support airframes (two) ---
        // E-3 Sentry (USAF fact sheet): 461 kt (854 km/h = 237 m/s); 4x TF33-PW-100A at
        // 20,500 lbf (91.2 kN) = 364.6 kN over the 325,000 lb (147,418 kg) MTOW -> T/W 0.25;
        // 3,050 sqft (283 m^2) of wing -> 521 kg/m^2.
        ["E-3 Sentry"]         = new(237, 0.25, 521),
        // KC-135R Stratotanker (USAF fact sheet): 504 kt (933 km/h = 259 m/s); 4x F108-CF-100
        // at 21,634 lbf (96.2 kN) = 384.8 kN over the 322,500 lb (146,285 kg) MTOW -> T/W 0.27;
        // 2,433 sqft (226 m^2) of wing -> 647 kg/m^2.
        ["KC-135R Stratotanker"] = new(259, 0.27, 647),
    };

    /// <summary>The fictional types with no real-world reference (exempt from the gate).</summary>
    private static readonly HashSet<string> Exempt = new() { "Fencer" };

    // Tolerance bands (fractions): the sim approximates the real airframe, so small
    // deviations are expected, but a large factor (the bug this gate catches) is not.
    private const double SpeedTol = 0.15;
    private const double TwTol = 0.20;
    private const double WingLoadingTol = 0.25;

    private const double G = 9.81;

    /// <summary>Assert a value is within <paramref name="tol"/> (a fraction) of the reference.</summary>
    private static void Within(double value, double reference, double tol, string what)
    {
        var rel = Math.Abs(value - reference) / reference;
        Assert.True(rel <= tol,
            $"{what}: {value:0.###} is {rel * 100:0}#% from the reference {reference:0.###} (band ±{tol * 100:0}%)");
    }

    [Fact]
    public void Every_Real_Airframe_Matches_Its_Reference_Values()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        // The gate must cover every non-exempt airframe: a new real type added without a
        // reference (or a renamed file) would otherwise slip past the check silently.
        foreach (var name in roster.Keys)
        {
            if (Exempt.Contains(name)) continue;
            Assert.True(References.ContainsKey(name),
                $"no reference values for airframe '{name}' — add them to the table or exempt it");
        }

        foreach (var (name, m) in roster)
        {
            if (Exempt.Contains(name)) continue;
            var r = References[name];

            // Top speed (published maximum). T4.2a: the flight model no longer clamps to
            // it - the top speed emerges from thrust = drag. T4.2(d): the prop data is
            // calibrated so the sea-level equilibrium equals this published figure.
            Within(m.MaxSpeed, r.TopSpeed, SpeedTol, $"{name} top speed");

            // Engine figure: thrust-to-weight for jets, power-to-weight for props (T4.2a:
            // a piston engine's published rating is shaft power, not thrust).
            if (m.Propeller)
            {
                var pw = m.PropPower * 1000.0 / m.Mass; // W/kg
                Within(pw, r.PowW, TwTol, $"{name} power-to-weight");
            }
            else
            {
                var tw = m.MaxThrust / (m.Mass * G);
                Within(tw, r.Tw, TwTol, $"{name} thrust-to-weight");
            }

            // Wing loading: the sim's mass over its wing area.
            var wingLoading = m.Mass / m.WingArea;
            Within(wingLoading, r.WingLoading, WingLoadingTol, $"{name} wing loading");
        }
    }

    [Fact]
    public void The_Era_Is_Not_Inverted()
    {
        // The point of correcting the data: a cold-war jet must not out-accelerate a modern
        // one, and a WWII prop must not out-accelerate a cold-war jet. (Before the fix, the
        // MiG-15's 480 m/s beat the F-16's 680 m/s only because the MiG-15 was 55% too fast
        // and the F-86F's 500 m/s was 55% too fast - both now corrected.)
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        var mig15 = roster["MiG-15bis"].MaxSpeed;
        var f16 = roster["F-16 Fighting Falcon"].MaxSpeed;
        Assert.True(mig15 < f16, $"MiG-15 ({mig15} m/s) must not out-accelerate the F-16 ({f16} m/s)");

        // The fastest WWII prop (the Corsair) must not out-accelerate the slowest jet -
        // since K1 the E-3 (237 m/s, the slowest airframe in the roster but for the props);
        // before K1 it was the MiG-15.
        var fastestProp = roster.Values.Where(m => m.Propeller).Max(m => m.MaxSpeed);
        var slowestJet = roster.Values.Where(m => !m.Propeller && !Exempt.Contains(m.Name)).Min(m => m.MaxSpeed);
        Assert.True(fastestProp < slowestJet,
            $"fastest prop ({fastestProp} m/s) must not out-accelerate the slowest jet ({slowestJet} m/s)");
    }

    [Fact]
    public void The_Propeller_Flag_Marks_The_Wwii_Props_And_Only_Them()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        var props = roster.Values.Where(m => m.Propeller).Select(m => m.Name).OrderBy(n => n).ToArray();
        // Exactly the eight WWII props are propeller-driven; every jet (and the Fencer) is not.
        Assert.Equal(
            new[]
            {
                "A6M5 Zero", "Bf 109 G-6", "Bf 110 C-4", "F4U-4 Corsair",
                "Fw 190 A-8", "P-51D Mustang", "Spitfire Mk IX", "Yak-9",
            },
            props);
    }

    // --- Aspect-dependent RCS (T2.3 + G1) ---------------------------------------------

    /// <summary>
    /// The aspect values the seven shipped stealth / semi-stealth types declare (front,
    /// side, rear - relative, 1.0 = conventional). Pinned here so a data edit that breaks
    /// the aspect set (or drops a field to the scalar fallback) fails the gate.
    /// </summary>
    private static readonly Dictionary<string, (double Front, double Side, double Rear)> AspectData = new()
    {
        // True stealth (published RCS < 0.1 relative): nose-on is an order of magnitude
        // smaller than broadside.
        ["F-22 Raptor"]        = (0.0025, 0.025, 0.02),
        ["F-35C Lightning II"] = (0.0025, 0.075, 0.025),
        ["F-35A Lightning II"] = (0.002, 0.07, 0.02),
        ["J-20 Mighty Dragon"] = (0.005, 0.05, 0.04),
        // Semi-stealth (shaped but not low-observable): the front lobe is smaller, but
        // the contrast is a few times, not an order of magnitude.
        ["Rafale C"]           = (0.05, 0.2, 0.15),
        ["Gripen E"]           = (0.25, 0.6, 0.5),
        ["J-10C Vigorous Dragon"] = (0.25, 0.6, 0.5),
    };

    [Fact]
    public void Stealth_Types_Are_Smaller_Nose_On_Than_Broadside()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        foreach (var (name, (front, side, rear)) in AspectData)
        {
            var m = roster[name];
            // Pin the declared values (a data drift fails here, not in a battle).
            Assert.Equal(front, m.RcsFront, 6);
            Assert.Equal(side, m.RcsSide, 6);
            Assert.Equal(rear, m.RcsRear, 6);

            // The defining signature of stealth shaping: the nose-on lobe is the smallest.
            Assert.True(m.RcsFront < m.RcsSide,
                $"{name}: the front aspect ({m.RcsFront}) must be smaller than the side aspect ({m.RcsSide})");
            // And for the true-stealth quartet it is *much* smaller (>= 5x): the roadmap's
            // "stealth front aspect << side aspect".
            if (m.Rcs < 0.1)
                Assert.True(m.RcsFront <= m.RcsSide / 5,
                    $"{name}: a true-stealth front aspect ({m.RcsFront}) should be at least 5× smaller than its side aspect ({m.RcsSide})");
        }
    }

    /// <summary>
    /// The nineteen conventional jets - the non-stealth, non-semi-stealth types - carry the
    /// documented conventional-jet aspect model (G1): front = 0.5x, side = 1.5x, rear = 0.8x
    /// the nominal scalar. These are standard planform ratios for a conventional fighter (the
    /// nose-on lobe is the smallest, the broadside the largest), recorded as an engineering
    /// estimate: no published aspect-resolved RCS exists for conventional fighters, so the
    /// model adds the aspect structure honestly rather than inventing per-airframe numbers
    /// (docs/adding-content.md, "Aspect-dependent RCS"). Pinned so a data edit that breaks the
    /// model fails the gate.
    /// </summary>
    private static readonly string[] ConventionalJets =
    [
        "F-104S Starfighter", "F-15EX Eagle II", "F-16 Fighting Falcon", "F-4C Phantom II",
        "F-5E Tiger II", "F-86F Sabre", "F/A-18F Super Hornet", "MiG-15bis", "MiG-21bis",
        "MiG-23ML", "MiG-29 Fulcrum", "MiG-31 Foxhound", "MiG-35 Fulcrum-E", "Su-15",
        "Su-27 Flanker", "Su-30SM Flanker-H", "Su-34 Fullback", "Su-35S Flanker-E",
        "Eurofighter Typhoon",
    ];

    [Fact]
    public void Conventional_Jets_Carry_The_Aspect_Model()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        foreach (var name in ConventionalJets)
        {
            var m = roster[name];
            // The model: front 0.5x, side 1.5x, rear 0.8x the nominal scalar.
            Assert.Equal(0.5 * m.Rcs, m.RcsFront, 9);
            Assert.Equal(1.5 * m.Rcs, m.RcsSide, 9);
            Assert.Equal(0.8 * m.Rcs, m.RcsRear, 9);
            // The model's defining ordering: the nose-on lobe is the smallest.
            Assert.True(m.RcsFront < m.RcsSide,
                $"{name}: the front aspect ({m.RcsFront}) must be smaller than the side aspect ({m.RcsSide})");
        }
    }

    /// <summary>
    /// The eleven generic airframes - the eight WWII props, the fictional Fencer, and the
    /// two K1 support types (the E-3, the KC-135R) - keep the scalar from every aspect
    /// (G1's <c>generic: true</c> outcome): no published aspect-resolved RCS exists for them
    /// (and the props' signature is a different physics again), so the scalar is the
    /// documented honest approximation and detection stays aspect-independent.
    /// </summary>
    private static readonly string[] GenericAirframes =
    [
        "A6M5 Zero", "Bf 109 G-6", "Bf 110 C-4", "F4U-4 Corsair", "Fw 190 A-8",
        "P-51D Mustang", "Spitfire Mk IX", "Yak-9", "Fencer",
        "E-3 Sentry", "KC-135R Stratotanker",
    ];

    [Fact]
    public void Generic_Airframes_Keep_The_Scalar_From_Every_Aspect()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        foreach (var name in GenericAirframes)
        {
            var m = roster[name];
            // (xUnit's double Assert.Equal has no string-message overload with a precision,
            // so a failing aspect would otherwise be opaque.)
            Assert.True(Math.Abs(m.RcsFront - m.Rcs) <= 1e-9, $"{m.Name}: front aspect {m.RcsFront} should fall back to the scalar {m.Rcs}");
            Assert.True(Math.Abs(m.RcsSide - m.Rcs) <= 1e-9, $"{m.Name}: side aspect {m.RcsSide} should fall back to the scalar {m.Rcs}");
            Assert.True(Math.Abs(m.RcsRear - m.Rcs) <= 1e-9, $"{m.Name}: rear aspect {m.RcsRear} should fall back to the scalar {m.Rcs}");
        }

        // The three aspect sets partition the roster (7 stealth/semi-stealth + 19 conventional
        // jets + 11 generic = 37) - a typo'd or missing name fails here, not silently.
        var partitioned = new HashSet<string>(AspectData.Keys);
        partitioned.UnionWith(ConventionalJets);
        partitioned.UnionWith(GenericAirframes);
        Assert.Equal(roster.Count, partitioned.Count);
        foreach (var m in roster.Values)
            Assert.True(partitioned.Contains(m.Name), $"{m.Name}: in none of the three aspect sets");
    }

    // --- IRST (T2.4) -----------------------------------------------------------------

    /// <summary>
    /// The IRST range (m) each of the eighteen modern airframes declares. Pinned here so
    /// a data edit that breaks the IRST set (or drops a field to 0) fails the gate. The
    /// pre-IRST eras (WWII props, early cold-war jets) and the fictional Fencer declare
    /// 0 (no IRST fitted) and are checked in the companion test.
    /// </summary>
    private static readonly Dictionary<string, double> IrstData = new()
    {
        ["F-22 Raptor"]        = 18_000,
        ["F-35C Lightning II"] = 15_000,
        ["F-35A Lightning II"] = 15_000,
        ["F-15EX Eagle II"]    = 15_000,
        ["F-16 Fighting Falcon"] = 12_000,
        ["F/A-18F Super Hornet"] = 12_000,
        ["Eurofighter Typhoon"] = 15_000,
        ["Rafale C"]           = 15_000,
        ["Gripen E"]           = 10_000,
        ["Su-35S Flanker-E"]   = 12_000,
        ["Su-30SM Flanker-H"]  = 12_000,
        ["Su-34 Fullback"]     = 15_000,
        ["MiG-29 Fulcrum"]     = 10_000,
        ["MiG-31 Foxhound"]    = 15_000,
        ["MiG-35 Fulcrum-E"]   = 10_000,
        ["Su-27 Flanker"]      = 10_000, // the OLS-27, the same fit the MiG-29 fields
        ["J-20 Mighty Dragon"] = 15_000,
        ["J-10C Vigorous Dragon"] = 12_000,
    };

    [Fact]
    public void Modern_Types_Field_Their_Announced_IRST_Ranges()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        foreach (var (name, range) in IrstData)
        {
            var m = roster[name];
            // Pin the declared value (a data drift fails here, not in a battle).
            Assert.Equal(range, m.IrstRange, 6);
            // Real IRSTs detect fighter-sized targets at roughly 10-20 km (depending on
            // the IR band, the target, and conditions); the shipped values sit in that band.
            Assert.True(m.IrstRange >= 10_000 && m.IrstRange <= 18_000,
                $"{name}: IRST range {m.IrstRange} m is outside the plausible 10–18 km band");
        }
    }

    [Fact]
    public void Pre_IRST_Eras_Have_No_IRST()
    {
        // Every type *without* an IRST entry (the eight WWII props, the eight early
        // cold-war jets, and the fictional Fencer) declares 0 - no IRST fitted, so the
        // sensor is exactly off rather than silently degraded.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        var none = 0;
        foreach (var m in roster.Values)
        {
            if (IrstData.ContainsKey(m.Name)) continue;
            Assert.True(Math.Abs(m.IrstRange) <= 1e-9,
                $"{m.Name}: a pre-IRST airframe must declare 0 (no IRST), got {m.IrstRange}");
            none++;
        }
        // Exactly the eighteen modern types field an IRST; the rest do not (re-derived from
        // the roster, so a new type without an IRST entry is covered automatically).
        Assert.Equal(roster.Count - IrstData.Count, none);
    }

    // --- Emission control (T2.4b) ----------------------------------------------------

    [Fact]
    public void Only_The_True_Stealth_Quartet_Flies_Under_Emission_Control()
    {
        // Exactly the four true-stealth airframes (the T2.3c low-RCS set: F-22, F-35C,
        // F-35A, J-20) declare the emission-control flag; every other type - including
        // the semi-stealth Rafale / Gripen / J-10, which are shaped but not
        // low-observable - does not, so their radar behaviour is exactly the pre-T2.4b
        // one. Pinned here so a data edit that adds (or drops) the flag fails the gate.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        var stealth = roster.Values.Where(m => m.Stealth).Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(
            new[] { "F-22 Raptor", "F-35A Lightning II", "F-35C Lightning II", "J-20 Mighty Dragon" }
                .OrderBy(n => n, StringComparer.Ordinal).ToArray(),
            stealth);
    }

    // --- Gun data (T4.2b) ---------------------------------------------------------

    /// <summary>
    /// The gun spec each of the thirty-two real gun-bearing airframes declares:
    /// (caliber mm, rounds/min, muzzle velocity m/s, representative-round mass kg,
    /// mounting). For a mixed installation the round is a single <i>representative</i>
    /// round - one whose energy reproduces the installation's published per-pass energy -
    /// fired at the installation's total cyclic rate (the loader and
    /// <see cref="AircraftModel"/> document the convention). Pinned here so a data edit
    /// that breaks a published figure fails the gate instead of reshaping an era's balance.
    /// </summary>
    private static readonly Dictionary<string, (double Caliber, double Rpm, double Velocity, double Mass, GunMounting Mounting)> GunData = new()
    {
        // --- WWII props (eight) ---
        ["Spitfire Mk IX"]  = (20,   5900, 870, 0.0378, GunMounting.Wing),  // rep. round of 2xHispano Mk V + 4x.303 (C wing)
        ["Bf 109 G-6"]      = (20,   2020, 820, 0.0631, GunMounting.Nose),  // rep. round of 2xMG131 (13 mm) + MG151/20
        ["P-51D Mustang"]   = (12.7, 4200, 890, 0.0419, GunMounting.Wing),  // 6x.50 Brownings
        ["F4U-4 Corsair"]   = (12.7, 4200, 890, 0.0419, GunMounting.Wing),  // 6x.50 Brownings
        ["Yak-9"]           = (20,   1250, 820, 0.0605, GunMounting.Nose),  // rep. round of ShVAK 20mm + UBS 12.7
        ["Fw 190 A-8"]      = (20,   2740, 820, 0.0733, GunMounting.Wing),  // rep. round of 2xMG151/20 + 2xMG131 (13 mm)
        ["A6M5 Zero"]       = (20,   3200, 780, 0.0462, GunMounting.Wing),  // rep. round of 2x7.7mm Type 97 + 2x20mm Type 99
        ["Bf 110 C-4"]      = (20,   4680, 700, 0.0343, GunMounting.Nose),  // rep. round of 3xMG17 + 2xMG FF/M
        // --- Cold-war early jets (seven with guns; the F-4C has none) ---
        ["F-86F Sabre"]     = (12.7, 7200, 890, 0.027,  GunMounting.Wing),  // 6x.50 Brownings (wing)
        ["F-5E Tiger II"]   = (20,   6000, 1020, 0.13,  GunMounting.Nose),  // M61A1
        ["F-104S Starfighter"] = (20, 6000, 1020, 0.13, GunMounting.Nose),  // M61A1
        ["MiG-15bis"]       = (23,   1800, 897, 0.121,  GunMounting.Nose),  // rep. round of 2xNSU-23 + UBS 12.7
        ["MiG-21bis"]       = (23,   600,  900, 0.16,   GunMounting.Nose),  // GSh-6-23
        ["Su-15"]           = (23,   600,  900, 0.16,   GunMounting.Nose),  // GSh-6-23
        ["MiG-23ML"]        = (23,   600,  900, 0.16,   GunMounting.Nose),  // GSh-6-23
        // --- Modern (seventeen with guns; the J-20 has none) ---
        ["F-16 Fighting Falcon"] = (20, 6000, 1020, 0.13,  GunMounting.Nose), // M61A1
        ["F-22 Raptor"]     = (20,   6000, 1020, 0.13,   GunMounting.Nose),  // M61A1
        ["F-35C Lightning II"] = (25, 3300, 1085, 0.125, GunMounting.Nose),  // GAU-22/A
        ["F-35A Lightning II"] = (25, 3300, 1085, 0.125, GunMounting.Nose),  // GAU-22/A
        ["F-15EX Eagle II"] = (25,   2000, 1040, 0.125,  GunMounting.Nose),  // GAU-12/A
        ["F/A-18F Super Hornet"] = (20, 6000, 1020, 0.13, GunMounting.Nose), // M61A1
        ["Eurofighter Typhoon"] = (27, 1500, 1100, 0.125, GunMounting.Nose), // BK-27
        ["Rafale C"]        = (30,   1500, 1040, 0.25,   GunMounting.Nose),  // M611A
        ["Gripen E"]        = (27,   1500, 1100, 0.125,  GunMounting.Nose),  // BK-27 (GAU-23)
        ["Su-27 Flanker"]    = (30, 1500, 860, 0.25,     GunMounting.Nose),  // GSh-30-1
        ["Su-35S Flanker-E"] = (30, 1500, 860, 0.25,     GunMounting.Nose),  // GSh-30-1
        ["Su-30SM Flanker-H"] = (30, 1500, 860, 0.25,    GunMounting.Nose),  // GSh-30-1
        ["Su-34 Fullback"]  = (23,   600,  900, 0.16,    GunMounting.Nose),  // GSh-6-23
        ["MiG-29 Fulcrum"]  = (30,   1500, 860, 0.25,    GunMounting.Nose),  // GSh-30-1
        ["MiG-31 Foxhound"] = (23,   600,  900, 0.16,    GunMounting.Nose),  // GSh-6-23
        ["MiG-35 Fulcrum-E"] = (30, 1500, 860, 0.25,     GunMounting.Nose),  // GSh-30-1
        ["J-10C Vigorous Dragon"] = (23, 600, 900, 0.16, GunMounting.Nose),  // GSh-6-23
    };

    [Fact]
    public void Every_Gun_Bearing_Airframe_Matches_Its_Pinned_Gun_Spec()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        // The gate must cover every gun-bearing airframe: a new type added without a spec
        // (or a renamed file) would otherwise fight with the generic gun silently. The
        // fictional Fencer is exempt (like every other gate here): it is a development
        // airframe, not a real type, so it keeps the generic gun on purpose.
        foreach (var (name, m) in roster)
        {
            if (m.GunAmmo <= 0) continue; // no gun at all (the F-4C, the J-20)
            if (Exempt.Contains(name)) continue; // the fictional Fencer (generic gun)
            Assert.True(GunData.ContainsKey(name),
                $"gun-bearing airframe '{name}' has no pinned gun spec — add it to the table");
        }

        foreach (var (name, (caliber, rpm, velocity, mass, mounting)) in GunData)
        {
            var m = roster[name];
            Assert.True(m.HasGunSpec, $"{name}: a gun-bearing airframe must declare a gun spec");
            Assert.Equal(caliber, m.GunCaliber, 6);
            Assert.Equal(rpm, m.RoundsPerMinute, 6);
            Assert.Equal(velocity, m.MuzzleVelocity, 6);
            Assert.Equal(mass, m.BurstMass, 6);
            Assert.Equal(mounting, m.GunMounting);
        }
    }

    [Fact]
    public void Gunless_Airframes_And_The_Fencer_Declare_No_Gun_Spec()
    {
        // The F-4C and the J-20 carry no cannon (gunAmmo 0); the fictional Fencer keeps
        // the generic gun (no spec) - it is a development airframe, not a real type.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());

        var specless = 0;
        foreach (var m in roster.Values)
        {
            if (GunData.ContainsKey(m.Name)) continue;
            Assert.False(m.HasGunSpec,
                $"{m.Name}: expected no gun spec (the generic gun), got {m.RoundsPerMinute} rpm");
            Assert.True(m.GunAmmo == 0 || m.Name == "Fencer",
                $"{m.Name}: a gun-bearing airframe without a spec must be the Fencer");
            specless++;
        }
        // Roster - pinned = spec-less (F-4C, J-20, the Fencer, and the two K1 support
        // airframes - re-derived from the roster, so a new gunless type is covered
        // automatically).
        Assert.Equal(roster.Count - GunData.Count, specless);
    }

    [Fact]
    public void The_Spitfire_And_Bf109_Differ_In_Firepower_As_Well_As_Ammo()
    {
        // The T4.2(b) acceptance (re-derived in T4.2(d)): the WWII airframes differ
        // both in magazine size (the Spitfire's 1640 vs the Bf 109's 750) and in
        // per-round firepower (burst mass, and the damage it implies) - the Bf 109's
        // rep. round (2xMG131 13 mm + MG151/20, the 13 mm barrels pulling the
        // rate-weighted average down) is ~1.5x more energetic than the Spitfire's
        // rate-weighted average round (2xHispano + 4x.303).
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var spit = roster["Spitfire Mk IX"];
        var bf = roster["Bf 109 G-6"];

        // Ammo still differs (the Spitfire's 1640 vs the Bf 109's 750) ...
        Assert.NotEqual(spit.GunAmmo, bf.GunAmmo);
        // ... but so does the firepower: different burst mass ...
        Assert.NotEqual(spit.BurstMass, bf.BurstMass, 6);
        // ... and different per-round damage (the Bf 109's average round is ~1.5x more
        // energetic, so it does ~1.5x the damage per hit).
        Assert.True(bf.RoundDamage > spit.RoundDamage * 1.4,
            $"the Bf 109's round ({bf.RoundDamage:0.###}) should be at least 1.4x the Spitfire's ({spit.RoundDamage:0.###}) in damage");
    }

    [Fact]
    public void A_Modern_20mm_Round_Is_Far_More_Lethal_Than_A_Wwii_Round()
    {
        // The energy scaling across eras: the F-16's M61 20 mm round (~68 kJ) carries
        // ~4.7x the energy of the Spitfire's rate-weighted average round (~14 kJ - its
        // slow-firing Hispanos are outweighed by the fast-firing .303s), so it does
        // ~4.7x the damage per hit - a modern cannon kills in a few hits where the
        // Spitfire's average round needs many more.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var f16 = roster["F-16 Fighting Falcon"];
        var spit = roster["Spitfire Mk IX"];

        Assert.True(f16.RoundDamage > spit.RoundDamage * 4,
            $"the F-16's 20 mm round ({f16.RoundDamage:0.###}) should do at least 4x the Spitfire's average round ({spit.RoundDamage:0.###}) in damage");

        // And every shipped gun stays within the integrity scale: a single round wounds
        // (0 < damage) but no round one-shots an undamaged aircraft (damage < 1.0).
        foreach (var (name, m) in roster)
        {
            if (!m.HasGunSpec) continue;
            Assert.True(m.RoundDamage >= 0.01 && m.RoundDamage <= 1.0,
                $"{name}: per-round damage {m.RoundDamage:0.###} is outside [0.01, 1.0]");
        }
    }

    // --- Loader sanity checks ------------------------------------------------------

    /// <summary>A minimal, fully-specified airframe JSON (the Fencer's shape) for the sanity checks.</summary>
    private const string ValidJson = """
        { "name": "Test", "mass": 10000, "wingArea": 40, "cd0": 0.02, "kInduced": 0.1,
          "maxThrust": 100000, "militaryThrust": 60000, "maxG": 7, "maxSpeed": 500,
          "stallSpeed": 120, "fuelCapacity": 3000, "tsfc": 0.5886, "fuelReserve": 400,
          "maxAltitude": 15000, "radarRange": 40000, "visualRange": 5000 }
        """;

    [Theory]
    [InlineData("mass", "10000")]
    [InlineData("wingArea", "40")]
    [InlineData("maxThrust", "100000")]
    [InlineData("maxSpeed", "500")]
    public void The_Loader_Rejects_Non_Positive_Mass_Area_Thrust_Or_Speed(string field, string originalValue)
    {
        // Zero the field (using its exact original value so the replace is unambiguous -
        // e.g. 10000 is a prefix of 100000, so a loose pattern would corrupt the JSON).
        var json = ValidJson.Replace($"\"{field}\": {originalValue}", $"\"{field}\": 0");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Fact]
    public void The_Loader_Warns_When_The_Stall_Speed_Is_Not_Below_The_Max_Speed()
    {
        var warnings = new List<string>();
        var original = AircraftModelLoader.Warning;
        AircraftModelLoader.Warning = warnings.Add;
        try
        {
            // stallSpeed (120) >= maxSpeed (100): suspicious, but loadable.
            var json = ValidJson.Replace("\"maxSpeed\": 500", "\"maxSpeed\": 100");
            var m = AircraftModelLoader.LoadJson(json);
            Assert.Equal(100, m.MaxSpeed, 6); // it still loads
            Assert.Contains(warnings, w => w.Contains("stall speed"));
        }
        finally
        {
            AircraftModelLoader.Warning = original;
        }
    }

    [Fact]
    public void The_Loader_Warns_On_A_Non_Positive_Ceiling()
    {
        var warnings = new List<string>();
        var original = AircraftModelLoader.Warning;
        AircraftModelLoader.Warning = warnings.Add;
        try
        {
            var json = ValidJson.Replace("\"maxAltitude\": 15000", "\"maxAltitude\": 0");
            var m = AircraftModelLoader.LoadJson(json);
            Assert.Equal(0, m.MaxAltitude, 6); // it still loads
            Assert.Contains(warnings, w => w.Contains("max altitude"));
        }
        finally
        {
            AircraftModelLoader.Warning = original;
        }
    }

    [Fact]
    public void The_Loader_Is_Silent_On_A_Well_Formed_Airframe()
    {
        var warnings = new List<string>();
        var original = AircraftModelLoader.Warning;
        AircraftModelLoader.Warning = warnings.Add;
        try
        {
            AircraftModelLoader.LoadJson(ValidJson);
            Assert.Empty(warnings);
        }
        finally
        {
            AircraftModelLoader.Warning = original;
        }
    }

    // --- Propeller / wave-drag data (T4.2a) ----------------------------------------

    [Fact]
    public void The_Loader_Rejects_A_Propeller_Without_A_Power_Figure()
    {
        // A propeller without propPower would get a zero-thrust flight model (T = P*η/v
        // with P = 0): an airframe that can never fly. Reject, like a zero mass.
        var json = ValidJson.Replace("\"maxSpeed\": 500", "\"maxSpeed\": 500, \"propeller\": true");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Fact]
    public void The_Loader_Rejects_A_Nonsense_Critical_Mach()
    {
        var json = ValidJson.Replace("\"maxSpeed\": 500", "\"maxSpeed\": 500, \"criticalMach\": 2.5");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Fact]
    public void The_Loader_Warns_When_A_Jet_Declares_Prop_Power()
    {
        var warnings = new List<string>();
        var original = AircraftModelLoader.Warning;
        AircraftModelLoader.Warning = warnings.Add;
        try
        {
            var json = ValidJson.Replace("\"maxSpeed\": 500", "\"maxSpeed\": 500, \"propPower\": 100");
            AircraftModelLoader.LoadJson(json);
            Assert.Contains(warnings, w => w.Contains("propPower"));
        }
        finally
        {
            AircraftModelLoader.Warning = original;
        }
    }

    [Fact]
    public void The_Loader_Warns_When_The_Prop_Peak_Thrust_Disagrees_With_The_Power()
    {
        var warnings = new List<string>();
        var original = AircraftModelLoader.Warning;
        AircraftModelLoader.Warning = warnings.Add;
        try
        {
            // P*η/design speed = 1,000,000 W * 0.85 / 500 m/s = 1,700 N, but the file
            // declares 100,000 N: the cap and the power figure disagree by a wide margin,
            // which silently reshapes the whole speed envelope.
            var json = ValidJson.Replace("\"maxSpeed\": 500",
                "\"maxSpeed\": 500, \"propeller\": true, \"propPower\": 1000");
            AircraftModelLoader.LoadJson(json);
            Assert.Contains(warnings, w => w.Contains("maxThrust"));
        }
        finally
        {
            AircraftModelLoader.Warning = original;
        }
    }

    [Fact]
    public void The_Loader_Is_Silent_On_A_Well_Formed_Propeller()
    {
        var warnings = new List<string>();
        var original = AircraftModelLoader.Warning;
        AircraftModelLoader.Warning = warnings.Add;
        try
        {
            // maxThrust = P*η/design speed exactly (1,000,000 * 0.85 / 500 = 1,700 N),
            // so the constant-power cap and the power figure agree.
            var json = ValidJson
                .Replace("\"maxThrust\": 100000, \"militaryThrust\": 60000",
                    "\"maxThrust\": 1700, \"militaryThrust\": 1700")
                .Replace("\"maxSpeed\": 500", "\"maxSpeed\": 500, \"propeller\": true, \"propPower\": 1000");
            AircraftModelLoader.LoadJson(json);
            Assert.Empty(warnings);
        }
        finally
        {
            AircraftModelLoader.Warning = original;
        }
    }
}
