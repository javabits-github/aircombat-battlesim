using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Validation;

/// <summary>
/// The canonical engagements (T3.5): the defined matchups the validation harness runs,
/// compares against its documented bands, and can export for TacView eyeball checks.
///
/// <list type="bullet">
/// <item><b>F-16 vs MiG-29</b> (BVR) — the matchup T3.4(d1) corrected: the F-16's
/// longer radar (120 vs 70 km), data link, and fire-and-forget active (AIM-120D)
/// against the MiG-29's lock-dependent semi-active R-27. Expectation: a decisive
/// F-16 lethality edge.</item>
/// <item><b>Spitfire Mk IX vs Bf 109 G-6</b> (WWII dogfight) — guns only, no radar,
/// no data link, no countermeasures: the classic near-even air-superiority duel.
/// Expectation: neither side decisive (a balanced dogfight), with low gun Pk.</item>
/// <item><b>F-22 vs Su-35S</b> (stealth BVR) — the stealth asymmetry: the F-22's
/// ~90× smaller RCS (0.01 vs 0.9 m²) gives it a ~3× detection-range advantage
/// (radar range scales with RCS to the ¼ power) plus a fire-and-forget active,
/// against the Su-35's comparable raw performance. Expectation: a decisive F-22 edge.</item>
/// <item><b>F-15EX strike package vs SAM network</b> (SEAD, C4) — the combined-arms
/// leg: the one-sided matchup (Red fields ground units only) that validates the
/// air-vs-ground exchange — ARM employment against radiating emitters, SAM attrition
/// on the penetrating package, and the loss exchange per site destroyed. Expectation:
/// the package suppresses part of the network at a cost, with the placeholder ARM's
/// reachability gap and the IADS's undiminished lethality documented against the
/// published SEAD anchors.</item>
/// </list>
/// </summary>
public static class CanonicalEngagements
{
    /// <summary>F-16 (Blue) vs MiG-29 (Red), 8v8 on the modern 400 km box. The T3.4(d2) canary matchup.</summary>
    public static readonly CanonicalEngagement F16vMig29 = new()
    {
        Name = "F16vMig29",
        DisplayName = "F-16 vs MiG-29 (BVR)",
        Era = Era.Modern,
        BlueModel = "F-16 Fighting Falcon",
        RedModel = "MiG-29 Fulcrum",
        // C1: the extended cap. The 400 km box puts the engagement area ~226 km from
        // either base and the RTB home leg takes ~350–600 s, so the 10k cap timed out
        // battles while jets were still flying home (zero landings at 10k on both jet
        // legs). 25k ticks (2500 s) lets the fuel-bingo / damage / weapons-expended RTBs
        // complete — the measured decisive-end count went 4/100 → ~17/20 (F16vMig29) at
        // this cap. The WWII leg keeps the 10k default (its 20 km box and the props'
        // short endurance resolve every battle inside it).
        MaxTicks = 25_000,
    };

    /// <summary>Spitfire Mk IX (Blue) vs Bf 109 G-6 (Red), 8v8 on the WWII 20 km box, guns only.</summary>
    public static readonly CanonicalEngagement SpitfirevBf109 = new()
    {
        Name = "SpitfirevBf109",
        DisplayName = "Spitfire Mk IX vs Bf 109 G-6 (dogfight)",
        Era = Era.WorldWarTwo,
        BlueModel = "Spitfire Mk IX",
        RedModel = "Bf 109 G-6",
        BaseAltitude = 3_000,
        CenterAltitude = 4_000,
    };

    /// <summary>F-22 (Blue) vs Su-35S (Red), 8v8 on the modern 400 km box, stealth asymmetry.</summary>
    public static readonly CanonicalEngagement F22vSu35 = new()
    {
        Name = "F22vSu35",
        DisplayName = "F-22 vs Su-35S (stealth BVR)",
        Era = Era.Modern,
        BlueModel = "F-22 Raptor",
        RedModel = "Su-35S Flanker-E",
        // C1: the extended cap (see F16vMig29) — the same 400 km geometry and the same
        // RTB-home-leg arithmetic; the F-22/Su-35's 9000 kg fuel makes the fuel-bingo
        // RTBs later still, so the cap matters more on this leg (measured 2/100 → ~9/20
        // at 25k before the weapons-expended RTB landed).
        MaxTicks = 25_000,
    };

    /// <summary>
    /// F-15EX strike package (Blue) vs SAM network (Red ground only) — the C4
    /// combined-arms SEAD leg: 8 F-15EX (the canonical 2×4 deployment from the Blue
    /// corner, engaging the defended area) against the standard Red ground footprint
    /// scaled to the modern 400 km box — the exact target set the golden ModernBattle's
    /// SEAD works against (<c>SeadBattleTests</c>: detect → ARM launch → seek → fuze →
    /// destroy). One-sided: Red fields no aircraft (the plan's "F-15EX vs SAM sites"),
    /// so the battle's only air-side loss mechanism is SAM attrition on the package.
    /// The cap is raised above the modern 25k default: the defended area sits ~390 km
    /// from the package's start, so the ARM launch envelope (~150 km) is not reached
    /// until ~1000 s, and the fuel-bingo RTB home leg then needs the extra time to
    /// complete (the 25k cap left the package loitering at battle end).
    /// </summary>
    public static readonly CanonicalEngagement F15ExvSamNetwork = new()
    {
        Name = "F15ExvSamNetwork",
        DisplayName = "F-15EX strike package vs SAM network (SEAD)",
        Era = Era.Modern,
        BlueModel = "F-15EX Eagle II",
        RedModel = null, // one-sided: the defending side fields ground units only
        // The standard Red ground footprint (Scenarios.StandardGroundUnits) scaled ×10 to
        // the 400 km box: the early-warning radar, the fixed SAM battery, and the mobile
        // SAM truck — the defended area the strike package flies into (its engage point
        // is the deployment's centroid).
        GroundUnits = new List<GroundUnitSpec>
        {
            new() { Name = "Red Early Warning", Faction = Faction.Red, Kind = GroundUnitKind.Radar,
                    Position = new Vec3(360_000, 330_000, 0), RadarRange = 60_000, Height = 100 },
            new() { Name = "Red SAM Battery", Faction = Faction.Red, Kind = GroundUnitKind.SamSite,
                    Position = new Vec3(310_000, 310_000, 0), Missiles = 8 },
            new() { Name = "Red Mobile SAM", Faction = Faction.Red, Kind = GroundUnitKind.SamSite,
                    Position = new Vec3(280_000, 360_000, 0), Missiles = 4, MaxSpeed = 20 },
        },
        MaxTicks = 45_000,
    };

    /// <summary>All canonical engagements, in order.</summary>
    public static IReadOnlyList<CanonicalEngagement> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
        F15ExvSamNetwork,
    };
}
