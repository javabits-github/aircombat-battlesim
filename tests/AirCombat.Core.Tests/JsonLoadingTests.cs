using System.Text.Json;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the JSON data loaders (<see cref="AircraftModelLoader"/>,
/// <see cref="MissileTypeLoader"/>, and <see cref="MapLoader"/>). These pin the
/// data-driven contract: new aircraft, missiles, and maps are added as JSON, not code.
/// The tests verify that (a) a JSON string round-trips into a well-formed model/area,
/// and (b) every data file that ships with the repo actually loads and carries plausible
/// values - so a malformed file or a schema drift (a renamed/added field) is caught here
/// rather than surfacing as a silent zero in a full battle.
/// </summary>
public class JsonLoadingTests
{
    // --- AircraftModelLoader: string round-trip ---------------------------------

    [Fact]
    public void LoadJson_Parses_All_Fields()
    {
        const string json = """
        {
          "name": "Fencer", "mass": 9500, "wingArea": 42, "cd0": 0.02, "kInduced": 0.10,
          "maxThrust": 115000, "militaryThrust": 70000, "maxG": 8, "maxSpeed": 590,
          "stallSpeed": 130, "fuelCapacity": 3200, "tsfc": 0.4288, "fuelReserve": 400,
          "maxAltitude": 16000, "radarRange": 45000, "visualRange": 6000, "irstRange": 15000,
          "rcs": 0.05, "jammerRange": 35000, "jammerPower": 3000, "hasDataLink": true, "stealth": true,
          "gunAmmo": 600,
          "missiles": [ { "name": "IR", "count": 4 }, { "name": "SARH", "count": 2 }, { "name": "ARH", "count": 2 } ],
          "flares": 150, "chaff": 150
        }
        """;

        var m = AircraftModelLoader.LoadJson(json);

        Assert.Equal("Fencer", m.Name);
        Assert.Equal(9500, m.Mass, 6);
        Assert.Equal(42, m.WingArea, 6);
        Assert.Equal(0.02, m.Cd0, 9);
        Assert.Equal(0.10, m.KInduced, 9);
        Assert.Equal(115_000, m.MaxThrust, 6);
        Assert.Equal(70_000, m.MilitaryThrust, 6);
        Assert.Equal(8, m.MaxG, 6);
        Assert.Equal(590, m.MaxSpeed, 6);
        Assert.Equal(130, m.StallSpeed, 6);
        Assert.Equal(3200, m.FuelCapacity, 6);
        Assert.Equal(0.4288, m.Tsfc, 9);
        Assert.Equal(400, m.FuelReserve, 6);
        Assert.Equal(16_000, m.MaxAltitude, 6);
        Assert.Equal(45_000, m.RadarRange, 6);
        Assert.Equal(6_000, m.VisualRange, 6);
        Assert.Equal(15_000, m.IrstRange, 6);
        Assert.Equal(0.05, m.Rcs, 9);
        Assert.Equal(35_000, m.JammerRange, 6);
        Assert.Equal(3_000, m.JammerPower, 6);
        Assert.True(m.HasDataLink);
        Assert.True(m.Stealth);
        // Default weapons (the airframe's standard load).
        Assert.Equal(600, m.GunAmmo);
        Assert.Equal(4, m.Missiles.Single(s => s.Name == "IR").Count);
        Assert.Equal(2, m.Missiles.Single(s => s.Name == "SARH").Count);
        Assert.Equal(2, m.Missiles.Single(s => s.Name == "ARH").Count);
        Assert.Equal(150, m.Flares);
        Assert.Equal(150, m.Chaff);
    }

    [Fact]
    public void LoadJson_Applies_Documented_Defaults_For_Omitted_Optional_Fields()
    {
        // rcs defaults to 1.0 (conventional) and jammerRange/hasDataLink to 0/false when
        // omitted - the loader must not leave them at a misleading zero/stealth value.
        const string json = """
        { "name": "Bare", "mass": 10000, "wingArea": 40, "cd0": 0.02, "kInduced": 0.1,
          "maxThrust": 100000, "militaryThrust": 60000, "maxG": 7, "maxSpeed": 500,
          "stallSpeed": 120, "fuelCapacity": 3000, "tsfc": 0.5886, "fuelReserve": 400,
          "maxAltitude": 15000, "radarRange": 40000, "visualRange": 5000,
          "jammerPower": 5000 }
        """;

        var m = AircraftModelLoader.LoadJson(json);
        Assert.Equal(1.0, m.Rcs, 9);       // conventional, not stealth
        Assert.Equal(0, m.JammerRange, 9); // no jammer fitted
        Assert.Equal(0, m.JammerPower, 9); // no jammer -> no power, whatever the field says
        Assert.False(m.HasDataLink);
        Assert.Equal(0, m.IrstRange, 9);   // no IRST fitted (the pre-IRST default)
        Assert.False(m.Stealth);           // emission control is opt-in (the default is on-radar)
        // Omitted weapons default to a weaponless airframe (no missiles); countermeasures
        // default to 200 each, matching Loadout - not a misleading "fully loaded".
        Assert.Equal(0, m.GunAmmo);
        Assert.Empty(m.Missiles);
        Assert.Equal(200, m.Flares);
        Assert.Equal(200, m.Chaff);
    }

    [Fact]
    public void LoadJson_Falls_Back_To_The_Standard_Jammer_When_Power_Is_Omitted()
    {
        // A jammer is declared (jammerRange > 0) but no power: the loader falls back to
        // the standard airborne noise jammer, so pre-T3.2 files keep jamming.
        const string json = """
        { "name": "JammerNoPower", "mass": 10000, "wingArea": 40, "cd0": 0.02, "kInduced": 0.1,
          "maxThrust": 100000, "militaryThrust": 60000, "maxG": 7, "maxSpeed": 500,
          "stallSpeed": 120, "fuelCapacity": 3000, "tsfc": 0.5886, "fuelReserve": 400,
          "maxAltitude": 15000, "radarRange": 40000, "visualRange": 5000,
          "jammerRange": 30000 }
        """;

        var m = AircraftModelLoader.LoadJson(json);
        Assert.Equal(30_000, m.JammerRange, 6);
        Assert.Equal(JammingPhysics.StandardPower, m.JammerPower, 6);
    }

    [Fact]
    public void LoadJson_Parses_Aspect_Rcs_Values_And_Falls_Back_To_The_Scalar()
    {
        const string json = """
        { "name": "Aspect", "mass": 10000, "wingArea": 40, "cd0": 0.02, "kInduced": 0.1,
          "maxThrust": 100000, "militaryThrust": 60000, "maxG": 7, "maxSpeed": 500,
          "stallSpeed": 120, "fuelCapacity": 3000, "tsfc": 0.5886, "fuelReserve": 400,
          "maxAltitude": 15000, "radarRange": 40000, "visualRange": 5000,
          "rcs": 0.03, "rcsFront": 0.0025, "rcsRear": 0.025 }
        """;

        var m = AircraftModelLoader.LoadJson(json);
        Assert.Equal(0.03, m.Rcs, 9);
        Assert.Equal(0.0025, m.RcsFront, 9);
        Assert.Equal(0.025, m.RcsRear, 9);
        // An omitted aspect falls back to the nominal scalar (T2.3): a pre-T2.3 file
        // that only declares "rcs" keeps exactly its old behavior (the same RCS from
        // every aspect).
        Assert.Equal(0.03, m.RcsSide, 9);
    }

    // --- AircraftModelLoader: the gun spec (T4.2b) --------------------------------

    /// <summary>A minimal airframe that carries gun rounds but no gun spec (the generic gun).</summary>
    private const string GunBaseJson = """
        { "name": "GunTest", "mass": 10000, "wingArea": 40, "cd0": 0.02, "kInduced": 0.1,
          "maxThrust": 100000, "militaryThrust": 60000, "maxG": 7, "maxSpeed": 500,
          "stallSpeed": 120, "fuelCapacity": 3000, "tsfc": 0.5886, "fuelReserve": 400,
          "maxAltitude": 15000, "radarRange": 40000, "visualRange": 5000,
          "gunAmmo": 480 }
        """;

    [Fact]
    public void LoadJson_Parses_A_Gun_Spec_And_Derives_Its_Physics()
    {
        // An M61A1 spec (the F-16's gun): 20 mm, 6000 rpm, 1020 m/s, 130 g.
        var json = GunBaseJson.Replace("}",
            ", \"gunCaliber\": 20, \"roundsPerMinute\": 6000, \"muzzleVelocity\": 1020, " +
            "\"burstMass\": 0.13, \"gunMounting\": \"nose\" }");

        var m = AircraftModelLoader.LoadJson(json);

        Assert.True(m.HasGunSpec);
        Assert.Equal(20, m.GunCaliber, 6);
        Assert.Equal(6000, m.RoundsPerMinute, 6);
        Assert.Equal(1020, m.MuzzleVelocity, 6);
        Assert.Equal(0.13, m.BurstMass, 6);
        Assert.Equal(GunMounting.Nose, m.GunMounting);
        // The derived physics: 6000 rpm = 100 rounds/s; the damage is the reference
        // round's 0.02 scaled by the round's energy ratio; the dispersion is the base
        // 0.15 scaled by the round's muzzle velocity (a nose mount: no mounting factor).
        Assert.Equal(100.0, m.GunRatePerSecond, 9);
        Assert.Equal(1020, m.EffectiveMuzzleVelocity, 9);
        Assert.Equal(GunPhysics.RoundDamageFromEnergy(0.5 * 0.13 * 1020 * 1020), m.RoundDamage, 9);
        Assert.Equal(GunPhysics.BaseDispersion * Math.Sqrt(GunPhysics.GenericMuzzleVelocity / 1020), m.DispersionFactor, 9);
    }

    [Fact]
    public void LoadJson_A_Gun_Spec_Without_A_Mounting_Defaults_To_Nose()
    {
        var json = GunBaseJson.Replace("}",
            ", \"gunCaliber\": 20, \"roundsPerMinute\": 6000, \"muzzleVelocity\": 1020, \"burstMass\": 0.13 }");

        var m = AircraftModelLoader.LoadJson(json);

        Assert.True(m.HasGunSpec);
        Assert.Equal(GunMounting.Nose, m.GunMounting);
    }

    [Fact]
    public void LoadJson_Parses_A_Wing_Mounting_Case_Insensitively()
    {
        var json = GunBaseJson.Replace("}",
            ", \"gunCaliber\": 12.7, \"roundsPerMinute\": 7200, \"muzzleVelocity\": 890, " +
            "\"burstMass\": 0.027, \"gunMounting\": \"WING\" }");

        var m = AircraftModelLoader.LoadJson(json);

        Assert.Equal(GunMounting.Wing, m.GunMounting);
        // A wing mount scatters wider: the same round's dispersion is 25% larger.
        var nose = m.DispersionFactor / GunPhysics.WingDispersionFactor;
        Assert.True(m.DispersionFactor > nose, "a wing mount must scatter wider than a nose mount");
    }

    [Fact]
    public void LoadJson_A_Spec_Less_File_Keeps_The_Generic_Gun()
    {
        // No gun fields at all (a pre-T4.2b file): the airframe keeps exactly the legacy
        // gun - 20 rounds/s, 1000 m/s, 0.02 damage, the base dispersion.
        var m = AircraftModelLoader.LoadJson(GunBaseJson);

        Assert.False(m.HasGunSpec);
        Assert.Equal(GunPhysics.GenericRatePerSecond, m.GunRatePerSecond, 9);
        Assert.Equal(GunPhysics.GenericMuzzleVelocity, m.EffectiveMuzzleVelocity, 9);
        Assert.Equal(GunPhysics.GenericDamage, m.RoundDamage, 9);
        Assert.Equal(GunPhysics.BaseDispersion, m.DispersionFactor, 9);
    }

    [Theory]
    [InlineData("gunCaliber", "20")]
    [InlineData("roundsPerMinute", "6000")]
    [InlineData("muzzleVelocity", "1020")]
    [InlineData("burstMass", "0.13")]
    public void LoadJson_Rejects_A_Partial_Gun_Spec(string field, string value)
    {
        // One of the four fields set: the spec is incomplete, and the loader must reject
        // it rather than silently mix one gun's rate with another gun's round.
        var json = GunBaseJson.Replace("}", $", \"{field}\": {value}}}");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Theory]
    [InlineData("gunCaliber", "4")]       // below the 5 mm floor
    [InlineData("gunCaliber", "50")]      // above the 40 mm ceiling
    [InlineData("roundsPerMinute", "50")]     // below 100 rpm
    [InlineData("roundsPerMinute", "20000")]  // above 10,000 rpm
    [InlineData("muzzleVelocity", "300")]     // below 400 m/s
    [InlineData("muzzleVelocity", "2000")]    // above 1500 m/s
    [InlineData("burstMass", "0.001")]        // below 5 g
    [InlineData("burstMass", "1.0")]          // above 0.5 kg
    public void LoadJson_Rejects_Out_Of_Range_Gun_Values(string field, string value)
    {
        var json = GunBaseJson.Replace("}",
            $", \"gunCaliber\": 20, \"roundsPerMinute\": 6000, \"muzzleVelocity\": 1020, " +
            $"\"burstMass\": 0.13, \"{field}\": {value}}}");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Theory]
    [InlineData("gunCaliber", "-20")]
    [InlineData("roundsPerMinute", "-6000")]
    [InlineData("muzzleVelocity", "-1020")]
    [InlineData("burstMass", "-0.13")]
    public void LoadJson_Rejects_A_Negative_Gun_Value(string field, string value)
    {
        var json = GunBaseJson.Replace("}",
            $", \"gunCaliber\": 20, \"roundsPerMinute\": 6000, \"muzzleVelocity\": 1020, " +
            $"\"burstMass\": 0.13, \"{field}\": {value}}}");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Fact]
    public void LoadJson_Rejects_A_Unknown_Gun_Mounting()
    {
        var json = GunBaseJson.Replace("}",
            ", \"gunCaliber\": 20, \"roundsPerMinute\": 6000, \"muzzleVelocity\": 1020, " +
            "\"burstMass\": 0.13, \"gunMounting\": \"tail\" }");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Fact]
    public void LoadJson_Empty_Throws()
    {
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson("null"));
    }

    // --- AircraftModelLoader: the oriented terminal envelope ---------------------

    [Fact]
    public void LoadJson_Parses_The_Aircraft_Envelope_Dimensions()
    {
        var json = GunBaseJson.Replace("}", ", \"length\": 15, \"wingspan\": 11, \"height\": 4 }");
        var m = AircraftModelLoader.LoadJson(json);

        Assert.Equal(15, m.Length, 9);
        Assert.Equal(11, m.Wingspan, 9);
        Assert.Equal(4, m.Height, 9);
        Assert.True(m.HasDimensions);
    }

    [Fact]
    public void LoadJson_Omitted_Envelope_Dimensions_Keep_The_Legacy_Point_Target()
    {
        var m = AircraftModelLoader.LoadJson(GunBaseJson);

        Assert.Equal(0, m.Length, 9);
        Assert.Equal(0, m.Wingspan, 9);
        Assert.Equal(0, m.Height, 9);
        Assert.False(m.HasDimensions);
    }

    [Theory]
    [InlineData("\"length\": 15")]
    [InlineData("\"wingspan\": 11")]
    [InlineData("\"height\": 4")]
    [InlineData("\"length\": 15, \"wingspan\": 11")]
    [InlineData("\"length\": 15, \"height\": 4")]
    [InlineData("\"wingspan\": 11, \"height\": 4")]
    public void LoadJson_Rejects_A_Partial_Aircraft_Envelope(string dimensions)
    {
        var json = GunBaseJson.Replace("}", ", " + dimensions + " }");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    [Theory]
    [InlineData("\"length\": -15, \"wingspan\": 11, \"height\": 4")]
    [InlineData("\"length\": 15, \"wingspan\": -11, \"height\": 4")]
    [InlineData("\"length\": 15, \"wingspan\": 11, \"height\": -4")]
    public void LoadJson_Rejects_A_Negative_Aircraft_Envelope_Dimension(string dimensions)
    {
        var json = GunBaseJson.Replace("}", ", " + dimensions + " }");
        Assert.Throws<InvalidDataException>(() => AircraftModelLoader.LoadJson(json));
    }

    // --- AircraftModelLoader: the shipped data files ----------------------------

    /// <summary>
    /// Range check with a descriptive failure message. (xUnit's <c>Assert.InRange</c>
    /// has no string-message overload, so a failing bound would otherwise be opaque.)
    /// </summary>
    private static void CheckRange(double value, double low, double high, string what)
        => Assert.True(value >= low && value <= high, $"{what} = {value} not in [{low}, {high}]");

    [Fact]
    public void Every_Shipped_Aircraft_File_Loads_With_Plausible_Values()
    {
        var dir = TestData.AircraftDataDir();
        var files = Directory.GetFiles(dir, "*.json");
        // The repo ships thirty-seven aircraft models (nineteen modern + eight WWII props +
        // eight cold-war jets + the two K1 support types); pin the set so a dropped file
        // is caught.
        Assert.True(files.Length == 37, $"Expected the thirty-seven documented aircraft data files, found {files.Length}");

        foreach (var path in files)
        {
            var m = AircraftModelLoader.Load(path);
            var label = Path.GetFileName(path);
            // K1: the support airframes (the E-3 AWACS, the KC-135 tanker) are a different
            // class from the fighters the bands below were derived from - a 147-tonne E-3
            // with 450 km of radar would be rejected as implausible by the fighter bands.
            // The support bands are re-derived from the two shipped types' published figures
            // (USAF fact sheets: ~147 t MTOW, ~90 t of fuel, ~450 km of radar, a ~2.5 g
            // transport-category limit) with the same headroom convention as the fighter
            // bands; the fighter bands themselves are unchanged, so their drift coverage is
            // unchanged.
            var support = m.Role != AirframeRole.Fighter;

            Assert.False(string.IsNullOrWhiteSpace(m.Name), $"{label}: name is empty");
            // The WWII props are the lightest airframes (the A6M5 Zero is ~2.4 t); the
            // lower bounds cover them while still catching a genuinely implausible value.
            // The support upper bounds cover the two K1 types (the E-3/KC-135 at ~147 t,
            // ~226-283 m^2 of wing) with headroom.
            CheckRange(m.Mass, 2_000, support ? 200_000 : 50_000, $"{label} mass (kg)");
            CheckRange(m.WingArea, 10, support ? 400 : 80, $"{label} wing area (m²)");
            // The lower bound covers the F4U-4's laminar-flow wing (cd0 0.0081, derived
            // in T4.2(d)); 0.005 leaves headroom while still catching a data error.
            CheckRange(m.Cd0, 0.005, 0.05, $"{label} Cd0");
            CheckRange(m.KInduced, 0.03, 0.30, $"{label} induced-drag k");
            // Jets have an afterburner (max > military thrust); WWII props have no
            // afterburner, so max thrust equals military thrust (the pilot's AB logic is
            // a no-op for them).
            Assert.True(m.MaxThrust >= m.MilitaryThrust, $"{label}: max thrust must not be below military thrust");
            CheckRange(m.MaxThrust, 3_000, 450_000, $"{label} max thrust (N)");
            // The support types are transport-category airframes: a ~2.5 g published limit
            // (the 707/737-family structure), below the fighters' 4 g floor.
            CheckRange(m.MaxG, support ? 1.5 : 4, 12, $"{label} max G");
            // The MiG-31 is the fastest air-breathing fighter (Mach 2.83 ~ 950 m/s at the
            // sim's sea-level speed of sound); 1000 m/s (Mach ~2.9) leaves headroom for it.
            // The lower bound (100 m/s) sits below the slowest real fighter (the A6M5 Zero,
            // ~157 m/s) while still catching a genuinely implausible speed.
            CheckRange(m.MaxSpeed, 100, 1000, $"{label} max speed (m/s)");
            Assert.True(m.StallSpeed < m.MaxSpeed, $"{label}: stall speed must be below max speed");
            // The lower bound covers the Bf 110's heavy twin-engine stall (~35 m/s =
            // 126 km/h, its published figure); the upper bound sits above the fastest
            // airframe's stall (the MiG-31, ~120+ m/s) while still catching errors.
            CheckRange(m.StallSpeed, 30, 200, $"{label} stall speed (m/s)");
            // The KC-135R's published 200,000 lb (90.7 t) of fuel is the support ceiling's
            // basis; 150 t leaves headroom for a larger tanker.
            CheckRange(m.FuelCapacity, 400, support ? 150_000 : 15_000, $"{label} fuel capacity (kg)");
            Assert.True(m.FuelReserve < m.FuelCapacity, $"{label}: fuel reserve must be below capacity");
            // TSFC (G3): jets burn kg per kgf*h, props kg per kW*h - different unit
            // bases, so the sanity band differs. The derived roster values sit at
            // 0.37-1.94 (jets) and 2.10-4.60 (props); the bands leave headroom
            // either side (published dry jet TSFC is ~0.75-1.2 1/h - the sim's
            // derived figures run below it by design, the pacing-preserving
            // calibration documented on AircraftModel.Tsfc).
            if (m.Propeller)
                CheckRange(m.Tsfc, 0.5, 10.0, $"{label} tsfc (kg per kW·h)");
            else
                CheckRange(m.Tsfc, 0.1, 5.0, $"{label} tsfc (kg per kgf·h)");
            CheckRange(m.MaxAltitude, 8_000, 20_000, $"{label} ceiling (m)");
            // Real-world fighter radars detect a 1 m^2 target from ~70-200 km (the sim's
            // reference target); the fictional Fencer sits below that. 250 km leaves headroom.
            // WWII props have no radar (0) - they fight by visual/IR only. The E-3's AN/APY-2
            // (~450 km against a conventional target) sets the support ceiling; 500 km leaves
            // headroom.
            CheckRange(m.RadarRange, 0, support ? 500_000 : 250_000, $"{label} radar range (m)");
            CheckRange(m.VisualRange, 1_000, 10_000, $"{label} visual range (m)");
            // IRST: 0 = no IRST (the pre-IRST eras); the fitted modern sensors are
            // 10-18 km, so 25 km leaves headroom while still catching a data error.
            CheckRange(m.IrstRange, 0, 25_000, $"{label} IRST range (m)");

            // RCS (T2.3): the loader fills unset aspect values with the nominal scalar,
            // so all three must be positive (a zero would mean a schema drift dropped
            // the fields) and bounded (10x conventional is a data error).
            Assert.True(m.RcsFront > 0 && m.RcsSide > 0 && m.RcsRear > 0,
                $"{label}: aspect RCS values must be positive (the loader falls back to the nominal scalar)");
            CheckRange(m.Rcs, 0, 10, $"{label} nominal RCS");
            CheckRange(m.RcsFront, 0, 10, $"{label} front RCS");
            CheckRange(m.RcsSide, 0, 10, $"{label} side RCS");
            CheckRange(m.RcsRear, 0, 10, $"{label} rear RCS");

            // Every shipped fighter must be able to fight: it carries gun rounds and/or
            // at least one air-to-air missile. The J-20 is the documented exception to
            // the gun - it has no cannon (the only 5th-gen fighter without one) - but it
            // carries IR missiles, so it still fights. A silent zero in *both* (a schema
            // drift dropping the weapon fields) would field a weaponless airframe. (The
            // WWII props are guns-only - no air-to-air missiles existed - so only the
            // guns-OR-missiles rule applies, not a missiles-only one.) The K1 support
            // airframes are the documented exception the other way round: an AWACS or a
            // tanker carries no weapons *by design* (the role model - their pilots take no
            // targets), so a weaponless support airframe is correct data, not a drift.
            Assert.True(m.GunAmmo >= 0, $"{label}: gun rounds must not be negative");
            Assert.True(support || m.GunAmmo > 0 || m.Missiles.Sum(s => s.Count) > 0,
                $"{label}: must carry gun rounds or at least one air-to-air missile");
        }
    }

    [Fact]
    public void LoadDirectory_Loads_Every_Shipped_Aircraft_Keyed_By_Name()
    {
        var dir = TestData.AircraftDataDir();

        var roster = AircraftModelLoader.LoadDirectory(dir);

        // The repo ships thirty-seven aircraft (nineteen modern + eight WWII props + eight
        // cold-war jets + the two K1 support types); pin the exact set (by the name each
        // file declares) so a dropped or renamed file is caught here.
        var expected = new[]
        {
            "Fencer",
            "F-35C Lightning II", "F-35A Lightning II", "F-22 Raptor", "F-15EX Eagle II",
            "F-16 Fighting Falcon", "F/A-18F Super Hornet", "Eurofighter Typhoon",
            "Su-27 Flanker", "Su-35S Flanker-E", "J-20 Mighty Dragon", "Rafale C", "Gripen E",
            "MiG-29 Fulcrum", "J-10C Vigorous Dragon", "Su-30SM Flanker-H", "Su-34 Fullback",
            "MiG-31 Foxhound", "MiG-35 Fulcrum-E",
            // WWII props (guns-only, no radar, no data link, no countermeasures).
            "P-51D Mustang", "Spitfire Mk IX", "F4U-4 Corsair", "Yak-9",
            "Bf 109 G-6", "Fw 190 A-8", "A6M5 Zero", "Bf 110 C-4",
            // Cold-war early jets (radar, no data link, early missiles).
            "F-86F Sabre", "F-4C Phantom II", "F-5E Tiger II", "F-104S Starfighter",
            "MiG-15bis", "MiG-21bis", "Su-15", "MiG-23ML",
            // K1 support airframes (no weapons by design; the AWACS carries the big radar
            // + the data link, the tanker the fuel).
            "E-3 Sentry", "KC-135R Stratotanker",
        };
        Assert.Equal(37, roster.Count);
        foreach (var name in expected)
            Assert.True(roster.ContainsKey(name), $"roster is missing '{name}'");

        // Each entry is a real, non-empty model (not a silent zero from a bad file).
        foreach (var (name, m) in roster)
        {
            Assert.Equal(name, m.Name);
            Assert.True(m.Mass > 0, $"{name}: mass must be positive");
            Assert.True(m.MaxThrust > 0, $"{name}: max thrust must be positive");
            // T3.2(a): a jammer that transmits must radiate (the loader falls back to the
            // standard 3 kW jammer when the power is omitted, so this holds either way).
            if (m.JammerRange > 0)
                Assert.True(m.JammerPower > 0, $"{name}: a jammer must have radiated power");
        }
    }

    // --- MissileTypeLoader -------------------------------------------------------

    [Fact]
    public void MissileTypeLoader_Parses_All_Fields()
    {
        const string json = """
        {
          "name": "IR", "foxNumber": 1, "isRadarGuided": false,
          "speed": 850, "maxRange": 28000, "launchRange": 8000, "lockRange": 4000,
          "maxAspect": 1.2, "maxTurnG": 45, "pk": 0.75, "proximity": 18, "lethalRadius": 12,
          "seekerRange": 4000, "seekerError": 15, "gimbalLimit": 1.4
        }
        """;

        var m = MissileTypeLoader.LoadJson(json);

        Assert.Equal("IR", m.Name);
        Assert.Equal(1, m.FoxNumber);
        Assert.False(m.IsRadarGuided);
        Assert.Equal(850, m.Speed, 6);
        Assert.Equal(28_000, m.MaxRange, 6);
        Assert.Equal(8_000, m.LaunchRange, 6);
        Assert.Equal(4_000, m.LockRange, 6);
        Assert.Equal(1.2, m.MaxAspect, 9);
        Assert.Equal(45, m.MaxTurnG, 6);
        Assert.Equal(0.75, m.Pk, 9);
        Assert.Equal(18, m.Proximity, 6);
        Assert.Equal(12, m.LethalRadius, 6);
        Assert.Equal(12, m.EffectiveLethalRadius, 6); // a declared value is used as-is
        Assert.Equal(4_000, m.SeekerRange, 6);
        Assert.Equal(15, m.SeekerError, 6);
        Assert.Equal(1.4, m.GimbalLimit, 9);
    }

    [Fact]
    public void MissileTypeLoader_ThrustVectoring_Is_Optional()
    {
        Assert.False(MissileTypeLoader.LoadJson(MissileBaseJson).ThrustVectoring);
        Assert.True(MissileTypeLoader.LoadJson(
            WithMissileField("\"thrustVectoring\": true")).ThrustVectoring);
    }

    [Fact]
    public void Only_The_Four_Tvc_Missiles_Declare_ThrustVectoring()
    {
        var flagged = TestData.MissileCatalog().Missiles
            .Where(m => m.ThrustVectoring)
            .Select(m => m.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "AIM-9X", "IRIS-T", "PL-10", "R-73" }, flagged);
    }

    [Fact]
    public void MissileTypeLoader_GimbalLimit_Is_Optional_Zero_Is_Unlimited()
    {
        // F1: the gimbal limit is optional - a file without it keeps the legacy unlimited
        // behavior (0 = the documented sentinel, like the zero ranges). A negative value is
        // garbage and rejected (the T3.4(e) convention).
        const string json = """
        {
          "name": "NoGimbal", "foxNumber": 1, "isRadarGuided": false,
          "speed": 850, "maxRange": 28000, "launchRange": 8000, "lockRange": 4000,
          "maxAspect": 1.2, "maxTurnG": 45, "pk": 0.75, "proximity": 18,
          "seekerRange": 4000, "seekerError": 15
        }
        """;
        Assert.Equal(0.0, MissileTypeLoader.LoadJson(json).GimbalLimit, 9);

        Assert.Throws<InvalidDataException>(() => MissileTypeLoader.LoadJson(
            json.Replace("\"seekerError\": 15", "\"seekerError\": 15, \"gimbalLimit\": -1")));
    }

    [Fact]
    public void MissileTypeLoader_Reads_The_Legacy_TurnRate_Field_As_G()
    {
        // Pre-T1.2 files wrote "turnRate" and documented it as rad/s, but the values
        // (8-28) were load factors in g. A legacy file must therefore load as that many g,
        // not be reinterpreted as a (physically absurd) rad/s rate.
        const string json = """
        {
          "name": "Legacy", "foxNumber": 1, "isRadarGuided": false,
          "speed": 850, "maxRange": 28000, "launchRange": 8000, "lockRange": 4000,
          "maxAspect": 1.2, "turnRate": 22, "pk": 0.75, "proximity": 18,
          "seekerRange": 4000, "seekerError": 15
        }
        """;

        var m = MissileTypeLoader.LoadJson(json);

        Assert.Equal(22, m.MaxTurnG, 6);
    }

    [Fact]
    public void MissileTypeLoader_Rejects_A_Missile_With_No_Guidance_Limit()
    {
        // A missing/zero limit would otherwise produce a missile that cannot turn at all
        // (it would fly straight past every target) - fail loudly instead.
        const string json = """
        { "name": "NoGuidance", "speed": 850, "maxRange": 28000 }
        """;

        Assert.Throws<InvalidDataException>(() => MissileTypeLoader.LoadJson(json));
    }

    // --- MissileTypeLoader: warhead class + fuze arming (F3) ----------------------

    /// <summary>A minimal valid missile file the F3 fields are spliced into.</summary>
    private const string MissileBaseJson = """
    {
      "name": "Test", "foxNumber": 3, "isRadarGuided": true,
      "speed": 1500, "maxRange": 30000, "launchRange": 18000, "lockRange": 18000,
      "maxAspect": 1.0, "maxTurnG": 35, "pk": 0.95, "proximity": 25, "lethalRadius": 15,
      "seekerRange": 40000, "seekerError": 8
    }
    """;

    private static string WithMissileField(string fieldJson) =>
        MissileBaseJson.Replace("\"seekerError\": 8", $"\"seekerError\": 8, {fieldJson}");

    [Fact]
    public void MissileTypeLoader_Parses_The_Warhead_Class_And_Fuze_Arm_Time()
    {
        var m = MissileTypeLoader.LoadJson(WithMissileField(
            "\"warheadClass\": \"continuousRod\", \"fuzeArmTime\": 0.15"));

        Assert.Equal(WarheadClass.ContinuousRod, m.WarheadClass);
        Assert.Equal(0.15, m.FuzeArmTime, 9);
    }

    [Theory]
    [InlineData("fragmentation", WarheadClass.Fragmentation)]
    [InlineData("frag", WarheadClass.Fragmentation)]          // the short alias
    [InlineData("FRAGMENTATION", WarheadClass.Fragmentation)] // case-insensitive
    [InlineData("blast", WarheadClass.Blast)]
    [InlineData(" blast ", WarheadClass.Blast)]               // trimmed
    [InlineData("continuousRod", WarheadClass.ContinuousRod)]
    [InlineData("continuous-rod", WarheadClass.ContinuousRod)] // dash-insensitive
    [InlineData("continuous_rod", WarheadClass.ContinuousRod)] // underscore-insensitive
    [InlineData("rod", WarheadClass.ContinuousRod)]            // the short alias
    public void MissileTypeLoader_Warhead_Class_Accepts_Case_And_Aliases(string declared, WarheadClass expected)
    {
        var m = MissileTypeLoader.LoadJson(WithMissileField($"\"warheadClass\": \"{declared}\""));
        Assert.Equal(expected, m.WarheadClass);
    }

    [Fact]
    public void MissileTypeLoader_Rejects_An_Unknown_Warhead_Class()
    {
        // A silent default would hide a data typo - the class shapes the Pk falloff, so an
        // unrecognised value is rejected with the loader's own error style.
        var ex = Assert.Throws<InvalidDataException>(() => MissileTypeLoader.LoadJson(
            WithMissileField("\"warheadClass\": \"plasma\"")));
        Assert.Contains("unknown warheadClass", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissileTypeLoader_Warhead_Class_Defaults_To_Fragmentation_When_Omitted()
    {
        // Both F3 fields are optional: an omitted warheadClass defaults to fragmentation
        // (the most common class), an omitted fuzeArmTime to 0 (armed at launch - the
        // legacy behaviour). Every shipped file declares the class explicitly (pinned by
        // Every_Shipped_Missile_File_Declares_Its_Warhead_Class_Explicitly).
        var m = MissileTypeLoader.LoadJson(MissileBaseJson);
        Assert.Equal(WarheadClass.Fragmentation, m.WarheadClass);
        Assert.Equal(0.0, m.FuzeArmTime, 9);
    }

    [Fact]
    public void MissileTypeLoader_Rejects_A_Negative_Fuze_Arm_Time()
    {
        Assert.Throws<InvalidDataException>(() => MissileTypeLoader.LoadJson(
            WithMissileField("\"fuzeArmTime\": -0.1")));
    }

    [Fact]
    public void Every_Shipped_Missile_File_Declares_Its_Warhead_Class_Explicitly()
    {
        // F3: the class shapes the terminal-Pk falloff, so a shipped file must not lean on
        // the loader default - the assignment is a deliberate per-type decision. The raw
        // JSON is read because the loader silently defaults an omitted field.
        var dir = TestData.MissilesDataDir();
        var undeclared = new List<string>();
        var counts = new Dictionary<WarheadClass, int>();
        foreach (var path in Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var stem = Path.GetFileNameWithoutExtension(path);
            if (!doc.RootElement.TryGetProperty("warheadClass", out var cls)
                || cls.ValueKind != JsonValueKind.String)
            {
                undeclared.Add(stem);
                continue;
            }
            var declared = MissileTypeLoader.ParseWarheadClass(stem, cls.GetString());
            counts[declared] = counts.GetValueOrDefault(declared) + 1;
        }

        Assert.True(undeclared.Count == 0,
            $"Missile file(s) declare no warheadClass: {string.Join(", ", undeclared)}. " +
            "F3 makes the class a per-type decision — declare it explicitly.");

        // The F3 assignment: one continuous-rod (the AIM-120D - the closed anchor's class,
        // keeping its Pk bit-identical), seven blast (the SAM/ARM/bomb family - the SEAD leg's
        // classes - plus the I2 AGM-84D anti-ship missile, a blast warhead against a hull),
        // the remaining 22 fragmentation (the AAM class whose cubic tail is the
        // F3 lever). Reclassifying a file is a model change: re-run the validation matrix
        // and re-pin (the Track-F rule).
        Assert.Equal(22, counts.GetValueOrDefault(WarheadClass.Fragmentation));
        Assert.Equal(1, counts.GetValueOrDefault(WarheadClass.ContinuousRod));
        Assert.Equal(7, counts.GetValueOrDefault(WarheadClass.Blast));
    }

    [Fact]
    public void MissileTypeLoader_Empty_Throws()
    {
        Assert.Throws<InvalidDataException>(() => MissileTypeLoader.LoadJson("null"));
    }

    [Fact]
    public void Every_Shipped_Missile_File_Loads_With_Plausible_Values()
    {
        var dir = TestData.MissilesDataDir();
        var files = Directory.GetFiles(dir, "*.json");
        // The repo ships 30 missile types (four generic + twenty-six named, incl. five
        // cold-war early missiles, the C5 named ARMs + bombs, and the I2 AGM-84D
        // anti-ship missile); pin the set so a dropped file is caught.
        var catalog = MissileTypeLoader.LoadDirectory(dir);
        Assert.Equal(30, catalog.Missiles.Count);
        Assert.Equal(30, files.Length);
        var names = catalog.Missiles.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var expected = new[]
        {
            "AIM-120D", "AIM-7", "AIM-9X", "ARH", "ASRAAM", "IR", "IRIS-T", "MICA-EM",
            "MICA-IR", "Meteor", "PL-10", "PL-15", "R-27", "R-33", "R-35", "R-73", "R-77",
            "SAM", "SARH",
            // Cold-war early missiles (no re-acquire: 0 = a decoy is permanent).
            "AIM-4C", "AIM-7B", "AIM-9B", "R-3", "R-5",
            // C5: the named anti-radiation missiles (the HARM family + the Kh-31P) and the
            // unguided/cluster bombs (the generic arm.json stand-in is gone).
            "AGM-88C", "AGM-88E", "Kh-31P", "CBU-87", "Mk-82",
            // I2: the anti-ship missile (the naval-strike leg's AShM).
            "AGM-84D",
        }.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, names);

        foreach (var m in catalog.Missiles)
        {
            Assert.False(string.IsNullOrWhiteSpace(m.Name), "missile name is empty");
            if (m.IsBomb)
            {
                // C5: a bomb is a gravity-delivered area weapon - the missile-only fields
                // (speed, the range envelope, the proximity fuse, the guidance limit, the
                // seeker) are absent (the loader exempts them), and what it must declare is
                // its blast radius (lethalRadius) and its area lethality (pk).
                CheckRange(m.Pk, 0.3, 1.0, $"{m.Name} pk (area lethality)");
                CheckRange(m.LethalRadius, 5, 200, $"{m.Name} blast radius (m)");
                Assert.True(m.Speed <= 0 && m.MaxRange <= 0 && m.LaunchRange <= 0 && m.Proximity <= 0,
                    $"{m.Name}: a bomb declares no speed/ranges/proximity fuse (gravity-delivered, impact-fuzed)");
                Assert.True(m.MaxTurnG <= 0, $"{m.Name}: a bomb has no guidance limit (it does not steer)");
                continue;
            }
            CheckRange(m.Speed, 100, 3_000, $"{m.Name} speed (m/s)");
            CheckRange(m.MaxRange, 1_000, 200_000, $"{m.Name} max range (m)");
            // The 160 km upper bound admits the named HARM family (AGM-88C/E, 148 km
            // standoff - the C5 SEAD content); the old arm.json stand-in (150 km) is gone
            // and the named files sit just under this bound.
            CheckRange(m.LaunchRange, 1_000, 160_000, $"{m.Name} launch range (m)");
            Assert.True(m.LaunchRange <= m.MaxRange, $"{m.Name}: launch range must not exceed max range");
            CheckRange(m.LockRange, 100, 100_000, $"{m.Name} lock range (m)");
            CheckRange(m.MaxAspect, 0.1, Math.PI, $"{m.Name} max aspect (rad)");
            CheckRange(m.MaxTurnG, 5, 60, $"{m.Name} max guidance load (g)");
            // T2.2(c): every shipped missile is calibrated to a near-certain kill at a
            // 0 m miss (pk = 0.95). The band catches a file that drifted from the
            // calibration (the old flat 0.5-0.8 values are gone).
            CheckRange(m.Pk, 0.9, 1.0, $"{m.Name} pk");
            CheckRange(m.Proximity, 5, 100, $"{m.Name} proximity fuse (m)");
            // The lethal radius (T2.2) is optional in the loader (0 = a default derived
            // from the proximity fuse), but every shipped missile declares one, and it
            // must fit inside the proximity fuze's detonation radius: the blast cannot be
            // lethal outside the range in which the fuze can even fire.
            Assert.True(m.LethalRadius > 0,
                $"{m.Name}: every shipped missile declares a lethal radius (T2.2(c))");
            Assert.True(m.LethalRadius <= m.Proximity,
                $"{m.Name}: lethal radius ({m.LethalRadius} m) must not exceed the proximity fuse radius ({m.Proximity} m)");
            // The 160 km upper bound matches the launch-range bound: the C5 named ARMs
            // (AGM-88C/E 148 km, Kh-31P 110 km) are emitter-limited passive seekers -
            // their acquisition range is their launch range (the C4 reachability fix).
            CheckRange(m.SeekerRange, 100, 160_000, $"{m.Name} seeker range (m)");
            CheckRange(m.SeekerError, 1, 100, $"{m.Name} seeker error (m)");
            // F1: the seeker gimbal limit - every shipped missile declares one, and it
            // must cover the type's own launch lock aspect (the launch gate permits
            // launching at up to maxAspect, and a missile launched along the launcher's
            // heading starts with the target that far off its axis - a narrower seeker
            // would waste the legal launch). The band is the physical range of a seeker
            // field of regard: 0.5 rad (~29°, the narrowest plausible gimbal) to π.
            CheckRange(m.GimbalLimit, 0.5, Math.PI, $"{m.Name} seeker gimbal limit (rad)");
            Assert.True(m.GimbalLimit >= m.MaxAspect,
                $"{m.Name}: the seeker gimbal limit ({m.GimbalLimit} rad) must cover the launch lock aspect ({m.MaxAspect} rad)");

            // The energy fields (T2.1d): every shipped missile uses the energy model, so
            // validate the calibration. Gated on HasEnergyModel so a legacy file (no energy
            // fields) still loads - the fields stay optional, but when present they must be
            // physically plausible. A regression to a zero/placeholder value is caught here.
            if (MissileKinematics.HasEnergyModel(m))
            {
                CheckRange(m.LaunchMass, 50, 400, $"{m.Name} launch mass (kg)");
                Assert.True(m.PropellantMass > 0 && m.PropellantMass < m.LaunchMass,
                    $"{m.Name}: propellant mass must be a positive fraction of the launch mass");
                CheckRange(m.ReferenceArea, 0.01, 0.1, $"{m.Name} reference area (m2)");
                CheckRange(m.Cd0, 0.05, 0.5, $"{m.Name} zero-lift drag coefficient");
                CheckRange(m.ClMax, 1.0, 8.0, $"{m.Name} max lift coefficient");
                Assert.True(m.BoostThrust > 0, $"{m.Name}: boost thrust must be positive");
            }
        }

        // The catalog must resolve by name (case-insensitive) and find an IR missile.
        Assert.Same(catalog.Missiles[0], catalog.Find(catalog.Missiles[0].Name));
        Assert.NotNull(catalog.FindIr());
    }

    [Fact]
    public void Every_Shipped_Missile_Has_A_Physical_Turn_Rate_At_Its_Design_Speed()
    {
        // The guidance limit is a load factor (g); the *turn rate* it implies at the
        // missile's design speed must be a physical control-surface rate. The old rad/s
        // interpretation of the same numbers (8-28) implied ~700-4 000 g, which made
        // guidance authority effectively infinite and kinematic evasion impossible.
        var catalog = MissileTypeLoader.LoadDirectory(TestData.MissilesDataDir());

        foreach (var m in catalog.Missiles)
        {
            if (m.IsBomb) continue; // C5: a bomb does not steer - no guidance limit, no turn rate
            var omega = m.MaxTurnRate(m.Speed);
            // The implied load factor at design speed is exactly MaxTurnG (the definition).
            Assert.Equal(m.MaxTurnG, omega * m.Speed / 9.81, 6);
            // A real missile turns at a few tens of degrees per second: 0.05-1.2 rad/s
            // covers a slow 11 g early seeker through a 60 g imaging-IR seeker at Mach 3.
            Assert.InRange(omega, 0.05, 1.2);
            Assert.True(m.MaxTurnG <= 60,
                $"{m.Name}: {m.MaxTurnG} g exceeds the structural limit of any air-to-air missile");
        }
    }

    // --- MapLoader: string round-trip -------------------------------------------

    [Fact]
    public void MapLoader_FlatMap_Produces_Area_With_Bases_And_Geo()
    {
        const string json = """
        {
          "name": "Coastal", "era": "Modern", "width": 10000, "depth": 12000,
          "blueBase": [1000, 1000, 0], "redBase": [9000, 11000, 0],
          "originLat": 10.5, "originLon": 20.25, "originAlt": 5,
          "terrain": { "type": "flat" }
        }
        """;

        var area = MapLoader.LoadJson(json);

        Assert.Equal("Coastal", area.Name);
        Assert.Equal(Era.Modern, area.Era);
        Assert.Equal(10_000, area.Width, 6);
        Assert.Equal(12_000, area.Depth, 6);
        Assert.Equal(1_000, area.BlueBase.X, 6);
        Assert.Equal(1_000, area.BlueBase.Y, 6);
        Assert.Equal(9_000, area.RedBase.X, 6);
        Assert.Equal(11_000, area.RedBase.Y, 6);
        Assert.IsType<FlatTerrain>(area.Terrain);
        Assert.Equal(10.5, area.Geo.OriginLat, 9);
        Assert.Equal(20.25, area.Geo.OriginLon, 9);
        Assert.Equal(5, area.Geo.OriginAlt, 9);
    }

    [Fact]
    public void MapLoader_TwoElement_Base_Defaults_Z_To_Zero()
    {
        const string json = """
        { "name": "Flat", "width": 5000, "depth": 5000,
          "blueBase": [500, 500], "redBase": [4500, 4500] }
        """;

        var area = MapLoader.LoadJson(json);
        Assert.Equal(0, area.BlueBase.Z, 9);
        Assert.Equal(0, area.RedBase.Z, 9);
        // No terrain block at all still yields flat ground, not a null.
        Assert.IsType<FlatTerrain>(area.Terrain);
    }

    [Fact]
    public void MapLoader_Heightmap_Builds_A_Sampling_Terrain()
    {
        const string json = """
        {
          "name": "Hill", "width": 10000, "depth": 10000,
          "blueBase": [1000, 1000, 0], "redBase": [9000, 9000, 0],
          "terrain": { "type": "heightmap", "grid": [[0, 100], [200, 300]],
                       "originX": 0, "originY": 0, "cellSize": 5000 }
        }
        """;

        var area = MapLoader.LoadJson(json);
        var terrain = Assert.IsType<HeightmapTerrain>(area.Terrain);

        // Sampling anywhere in the map yields an elevation within the grid's value range.
        for (var x = 0; x <= 10_000; x += 2_500)
            for (var y = 0; y <= 10_000; y += 2_500)
            {
                var h = terrain.HeightAt(x, y);
                CheckRange(h, 0, 300, $"HeightAt({x},{y})");
            }
    }

    [Fact]
    public void MapLoader_Empty_Throws()
    {
        Assert.Throws<InvalidDataException>(() => MapLoader.LoadJson("null"));
    }
}
