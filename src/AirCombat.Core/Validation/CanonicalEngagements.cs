using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Validation;

/// <summary>
/// The canonical engagements (T3.5): the defined matchups the validation harness runs,
/// compares against its documented bands, and can export for TacView eyeball checks.
///
/// <list type="bullet">
/// <item><b>F-16 vs MiG-29</b> (BVR) - the matchup T3.4(d1) corrected: the F-16's
/// longer radar (120 vs 70 km), data link, and fire-and-forget active (AIM-120D)
/// against the MiG-29's lock-dependent semi-active R-27. Expectation: a decisive
/// F-16 lethality edge.</item>
/// <item><b>Spitfire Mk IX vs Bf 109 G-6</b> (WWII dogfight) - guns only, no radar,
/// no data link, no countermeasures: the classic near-even air-superiority duel.
/// Expectation: neither side decisive (a balanced dogfight), with low gun Pk.</item>
/// <item><b>F-22 vs Su-35S</b> (stealth BVR) - the stealth asymmetry: the F-22's
/// ~90x smaller RCS (0.01 vs 0.9 m^2) gives it a ~3x detection-range advantage
/// (radar range scales with RCS to the 1/4 power) plus a fire-and-forget active,
/// against the Su-35's comparable raw performance. Expectation: a decisive F-22 edge.</item>
/// <item><b>F-15EX strike package vs SAM network</b> (SEAD, C4) - the combined-arms
/// leg: the one-sided matchup (Red fields ground units only) that validates the
/// air-vs-ground exchange - ARM employment against radiating emitters, SAM attrition
/// on the penetrating package, and the loss exchange per site destroyed. Expectation:
/// the package suppresses part of the network at a cost, with the placeholder ARM's
/// reachability gap and the IADS's undiminished lethality documented against the
/// published SEAD anchors.</item>
/// <item><b>F/A-18F strike package vs surface group</b> (naval strike, I2) - the
/// naval-strike half of C4: the one-sided matchup (Red fields armed ships only) that
/// validates the air-vs-surface exchange - AShM employment against a defended sea
/// area, ship area-defence attrition on the penetrating package, and the ships-sunk
/// mission metric on the english-channel maritime map. Expectation: the package
/// sinks the surface group from stand-off at the cost of the ships' SAMs, measured
/// against the published Falklands Exocet record.</item>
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
        // either base and the RTB home leg takes ~350-600 s, so the 10k cap timed out
        // battles while jets were still flying home (zero landings at 10k on both jet
        // legs). 25k ticks (2500 s) lets the fuel-bingo / damage / weapons-expended RTBs
        // complete - the measured decisive-end count went 4/100 -> ~17/20 (F16vMig29) at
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
        // C1: the extended cap (see F16vMig29) - the same 400 km geometry and the same
        // RTB-home-leg arithmetic; the F-22/Su-35's 9000 kg fuel makes the fuel-bingo
        // RTBs later still, so the cap matters more on this leg (measured 2/100 -> ~9/20
        // at 25k before the weapons-expended RTB landed).
        MaxTicks = 25_000,
    };

    /// <summary>
    /// F-15EX strike package (Blue) vs SAM network (Red ground only) - the C4
    /// combined-arms SEAD leg: 8 F-15EX (the canonical 2x4 deployment from the Blue
    /// corner, engaging the defended area) against the standard Red ground footprint
    /// scaled to the modern 400 km box - the exact target set the golden ModernBattle's
    /// SEAD works against (<c>SeadBattleTests</c>: detect -> ARM launch -> seek -> fuze ->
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
        // The standard Red ground footprint (Scenarios.StandardGroundUnits) scaled x10 to
        // the 400 km box: the early-warning radar, the fixed SAM battery, and the mobile
        // SAM truck - the defended area the strike package flies into (its engage point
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

    /// <summary>
    /// F/A-18F strike package (Blue) vs surface group (Red ships only) - the naval-strike
    /// half of C4 (I2): the one-sided matchup that validates the air-vs-surface exchange -
    /// AShM employment against a defended sea area, ship area-defence attrition on the
    /// penetrating package, and the ships-sunk mission metric. The package is 8 F/A-18F
    /// (the canonical 2x4 deployment from the Blue corner) carrying the explicit AShM strike
    /// load (2x AGM-84D Harpoon per jet - the engagement's <see cref="CanonicalEngagement.Loadout"/>,
    /// resolved against the catalog at build time; the airframe data files and the
    /// ModernBattle golden stay untouched). The defending side fields three armed ships
    /// (frigate/corvette/destroyer, 8/4/8 area-defence SAMs) on the english-channel
    /// maritime map - the sea cells are verified water (the group's northward steaming
    /// path stays clear for the whole battle), and the group's centroid is the package's
    /// engage point (the defended sea area). The stand-off dynamics: the AShM launches at
    /// up to 120 km (the package launches from stand-off), the ships' SAMs (25 km envelope)
    /// reach the package only as it penetrates - the real exchange exists on both sides.
    /// The cap matches the SEAD leg (45k): the ~233 km transit + the AShM fly-out + the
    /// fuel-bingo RTB home leg need the time (the 25k default would time out the battle
    /// with the package still transiting).
    /// </summary>
    public static readonly CanonicalEngagement Fa18FvSurfaceGroup = new()
    {
        Name = "Fa18FvSurfaceGroup",
        DisplayName = "F/A-18F strike package vs surface group (naval strike)",
        Era = Era.Modern,
        BlueModel = "F/A-18F Super Hornet",
        RedModel = null, // one-sided: the defending side fields armed ships only
        // The Red surface group on verified english-channel water cells (the sea cells:
        // (42,42), (43,40), (44,44) - cell + 4 neighbours <= 0, bilinear 0.00 at centre;
        // the northward steaming path is water for the whole 45 000-tick battle at the
        // 15 m/s default). All three armed (the area defence is the exchange's Red half):
        // a frigate, a corvette, a destroyer - 8/4/8 area-defence SAMs.
        Ships = new List<ShipSpec>
        {
            new() { Name = "Red Frigate", Faction = Faction.Red,
                    Position = new Vec3(212_500, 212_500, 0), Heading = 0, MaxSpeed = 15,
                    Missiles = 8, RadarRange = 70_000 },
            new() { Name = "Red Corvette", Faction = Faction.Red,
                    Position = new Vec3(217_500, 202_500, 0), Heading = 0, MaxSpeed = 15,
                    Missiles = 4, RadarRange = 70_000 },
            new() { Name = "Red Destroyer", Faction = Faction.Red,
                    Position = new Vec3(222_500, 222_500, 0), Heading = 0, MaxSpeed = 15,
                    Missiles = 8, RadarRange = 70_000 },
        },
        // The strike load (I2): 2x AGM-84D Harpoon per jet - the explicit loadout the
        // engagement composes (the airframe's default AIM-9X/AIM-120D load is replaced:
        // the package is a strike platform, its defence is chaff + the ships it sinks).
        Loadout = new List<MissileLoadSpec>
        {
            new() { Name = "AGM-84D", Count = 2 },
        },
        Map = "english-channel",
        MaxTicks = 45_000,
    };

    /// <summary>All canonical engagements, in order.</summary>
    public static IReadOnlyList<CanonicalEngagement> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
        F15ExvSamNetwork,
        Fa18FvSurfaceGroup,
    };
}
