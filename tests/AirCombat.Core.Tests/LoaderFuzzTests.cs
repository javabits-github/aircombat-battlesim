using System.Text.Json;
using System.Text.Json.Nodes;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.4(e): fuzzes the three JSON loaders (<see cref="AircraftModelLoader"/>,
/// <see cref="MissileTypeLoader"/>, <see cref="MapLoader"/>) with the adversarial
/// categories the roadmap names - missing, negative, and huge fields - plus malformed
/// JSON. The loaders are the gate between untrusted data files and the sim, so every
/// input must be *handled*: a non-physical value is rejected with a descriptive
/// <see cref="InvalidDataException"/> that names the field, a documented sentinel (0 =
/// none / legacy) loads, and a huge-but-finite value loads without crashing. A clear
/// error is a pass; a crash (or a silent zero deep in a battle) is a fail.
/// </summary>
public class LoaderFuzzTests
{
    /// <summary>Set (or, for <c>null</c>, remove) one field of a JSON object and re-serialize.</summary>
    private static string Mutate(string json, string field, JsonNode? value)
    {
        var node = (JsonObject)JsonNode.Parse(json)!;
        if (value is null)
            node.Remove(field); // the indexer would keep an explicit JSON null, which a non-nullable field can't read
        else
            node[field] = value;
        return node.ToJsonString();
    }

    /// <summary>Assert the load throws an <see cref="InvalidDataException"/> naming <paramref name="field"/>.</summary>
    private static void AssertRejection(Action load, string field)
    {
        var ex = Assert.Throws<InvalidDataException>(load);
        Assert.Contains(field, ex.Message);
    }

    // ==========================================================================
    // Aircraft
    // ==========================================================================

    public class AircraftLoader
    {
        private const string Base = """
        {
          "name": "Fuzz Jet", "mass": 10000, "wingArea": 28.0, "cd0": 0.020, "kInduced": 0.11,
          "clAlpha": 6.0, "stallAoA": 0.35,
          "maxThrust": 147000, "militaryThrust": 85000, "maxG": 9.0,
          "maxSpeed": 680, "stallSpeed": 140,
          "fuelCapacity": 3000, "tsfc": 0.3739, "fuelReserve": 400,
          "maxAltitude": 18000, "radarRange": 120000, "visualRange": 6000, "irstRange": 12000,
          "rcs": 0.9, "jammerRange": 25000, "jammerPower": 3000, "hasDataLink": true, "stealth": false,
          "gunAmmo": 480, "flares": 200, "chaff": 200,
          "missiles": [ { "name": "AIM-120D", "count": 4 } ]
        }
        """;

        [Fact]
        public void Base_File_Loads() => Assert.NotNull(AircraftModelLoader.LoadJson(Base));

        [Fact]
        public void Empty_Object_Is_Rejected() =>
            AssertRejection(() => AircraftModelLoader.LoadJson("{}"), "mass");

        [Fact]
        public void Empty_String_Throws() =>
            Assert.Throws<JsonException>(() => AircraftModelLoader.LoadJson(""));

        [Fact]
        public void Null_Literal_Is_Rejected() =>
            AssertRejection(() => AircraftModelLoader.LoadJson("null"), "empty");

        [Fact]
        public void Truncated_Json_Throws() =>
            Assert.Throws<JsonException>(() => AircraftModelLoader.LoadJson(Base[..120]));

        [Fact]
        public void Wrong_Typed_Field_Throws() =>
            Assert.Throws<JsonException>(() => AircraftModelLoader.LoadJson(Mutate(Base, "mass", "ten")));

        [Theory]
        [InlineData("mass", 0)]
        [InlineData("mass", -1)]
        [InlineData("wingArea", 0)]
        [InlineData("maxThrust", 0)]
        [InlineData("maxSpeed", -1)]
        public void NonPositive_Functional_Field_Is_Rejected(string field, double value) =>
            AssertRejection(() => AircraftModelLoader.LoadJson(Mutate(Base, field, value)), field);

        [Theory]
        [InlineData("cd0")]
        [InlineData("kInduced")]
        [InlineData("clAlpha")]
        [InlineData("stallAoA")]
        [InlineData("militaryThrust")]
        [InlineData("maxG")]
        [InlineData("stallSpeed")]
        [InlineData("fuelCapacity")]
        [InlineData("tsfc")]
        [InlineData("fuelReserve")]
        [InlineData("maxAltitude")]
        [InlineData("radarRange")]
        [InlineData("visualRange")]
        [InlineData("irstRange")]
        [InlineData("rcs")]
        [InlineData("rcsFront")]
        [InlineData("rcsSide")]
        [InlineData("rcsRear")]
        [InlineData("jammerRange")]
        [InlineData("jammerPower")]
        [InlineData("gunAmmo")]
        [InlineData("flares")]
        [InlineData("chaff")]
        public void Negative_Field_Is_Rejected(string field) =>
            AssertRejection(() => AircraftModelLoader.LoadJson(Mutate(Base, field, -1)), field);

        [Fact]
        public void Negative_Missile_Count_Is_Rejected()
        {
            var json = Mutate(Base, "missiles", JsonNode.Parse("[ { \"name\": \"AIM-120D\", \"count\": -2 } ]"));
            AssertRejection(() => AircraftModelLoader.LoadJson(json), "count");
        }

        [Fact]
        public void Nameless_Missile_Entry_Is_Rejected()
        {
            var json = Mutate(Base, "missiles", JsonNode.Parse("[ { \"count\": 2 } ]"));
            AssertRejection(() => AircraftModelLoader.LoadJson(json), "name");
        }

        [Theory]
        [InlineData("radarRange")]
        [InlineData("irstRange")]
        [InlineData("jammerRange")]
        [InlineData("gunAmmo")]
        [InlineData("flares")]
        [InlineData("chaff")]
        [InlineData("rcsFront")]
        public void Zero_Keeps_Its_Documented_Meaning(string field) =>
            Assert.NotNull(AircraftModelLoader.LoadJson(Mutate(Base, field, 0)));

        [Fact]
        public void Zero_Aspect_Rcs_Falls_Back_To_The_Scalar()
        {
            var m = AircraftModelLoader.LoadJson(Mutate(Base, "rcsFront", 0));
            Assert.Equal(0.9, m.RcsFront, 9); // the fallback, not 0
        }

        [Theory]
        [InlineData("cd0")]
        [InlineData("radarRange")]
        [InlineData("maxSpeed")]
        [InlineData("fuelCapacity")]
        public void Huge_Double_Fields_Load(string field) =>
            Assert.NotNull(AircraftModelLoader.LoadJson(Mutate(Base, field, 1e300)));

        [Fact]
        public void Huge_Int_Field_Throws_A_Clear_Error() =>
            Assert.Throws<JsonException>(() => AircraftModelLoader.LoadJson(Mutate(Base, "gunAmmo", 1e300)));

        [Fact]
        public void Suspicious_But_Loadable_Values_Warn_Not_Throw()
        {
            var original = AircraftModelLoader.Warning;
            var warnings = new List<string>();
            AircraftModelLoader.Warning = warnings.Add;
            try
            {
                // stallSpeed at maxSpeed and a zero ceiling are data errors, but the airframe
                // still flies - the loader reports them on the Warning hook and loads.
                var json = Mutate(Mutate(Base, "stallSpeed", 680), "maxAltitude", 0);
                Assert.NotNull(AircraftModelLoader.LoadJson(json));
                Assert.Contains(warnings, w => w.Contains("stall speed"));
                Assert.Contains(warnings, w => w.Contains("max altitude"));
            }
            finally
            {
                AircraftModelLoader.Warning = original;
            }
        }
    }

    // ==========================================================================
    // Missile
    // ==========================================================================

    public class MissileLoader
    {
        private const string Base = """
        {
          "name": "Fuzz Missile", "foxNumber": 3, "isRadarGuided": true,
          "speed": 1372, "maxRange": 150000, "launchRange": 90000, "lockRange": 60000,
          "maxAspect": 1.0, "maxTurnG": 40, "pk": 0.95, "proximity": 25, "lethalRadius": 15.2,
          "seekerRange": 40000, "seekerError": 8, "reacquireDelay": 3.0,
          "launchMass": 161, "propellantMass": 55, "boostThrust": 86000, "boostTime": 2.0,
          "sustainThrust": 22000, "sustainTime": 6.0, "referenceArea": 0.032, "cd0": 0.2,
          "clMax": 4.0, "loftAngle": 0.6
        }
        """;

        [Fact]
        public void Base_File_Loads() => Assert.NotNull(MissileTypeLoader.LoadJson(Base));

        [Fact]
        public void Empty_Object_Is_Rejected() =>
            AssertRejection(() => MissileTypeLoader.LoadJson("{}"), "maxTurnG");

        [Fact]
        public void Missing_Guidance_Limit_Is_Rejected()
        {
            var json = Mutate(Mutate(Base, "maxTurnG", null), "turnRate", null);
            AssertRejection(() => MissileTypeLoader.LoadJson(json), "maxTurnG");
        }

        [Fact]
        public void Legacy_TurnRate_Still_Loads()
        {
            var json = Mutate(Mutate(Base, "maxTurnG", null), "turnRate", 20);
            Assert.Equal(20, MissileTypeLoader.LoadJson(json).MaxTurnG, 9);
        }

        [Fact]
        public void Empty_String_Throws() =>
            Assert.Throws<JsonException>(() => MissileTypeLoader.LoadJson(""));

        [Fact]
        public void Null_Literal_Is_Rejected() =>
            AssertRejection(() => MissileTypeLoader.LoadJson("null"), "empty");

        [Fact]
        public void Truncated_Json_Throws() =>
            Assert.Throws<JsonException>(() => MissileTypeLoader.LoadJson(Base[..120]));

        [Fact]
        public void Wrong_Typed_Field_Throws() =>
            Assert.Throws<JsonException>(() => MissileTypeLoader.LoadJson(Mutate(Base, "speed", "fast")));

        [Theory]
        [InlineData("speed", 0)]
        [InlineData("speed", -5)]
        [InlineData("pk", -0.1)]
        [InlineData("pk", 2)]
        [InlineData("maxRange", 0)]
        [InlineData("maxRange", -1)]
        [InlineData("launchRange", 0)]
        [InlineData("launchRange", -1)]
        [InlineData("lockRange", -1)]
        [InlineData("maxAspect", -1)]
        [InlineData("proximity", 0)]
        [InlineData("proximity", -1)]
        [InlineData("lethalRadius", -1)]
        [InlineData("seekerRange", -1)]
        [InlineData("seekerError", -1)]
        [InlineData("gimbalLimit", -1)]
        [InlineData("reacquireDelay", -1)]
        [InlineData("minLaunchRange", -1)]
        [InlineData("loftAngle", -1)]
        [InlineData("launchMass", -1)]
        [InlineData("propellantMass", -1)]
        [InlineData("boostThrust", -1)]
        [InlineData("boostTime", -1)]
        [InlineData("sustainThrust", -1)]
        [InlineData("sustainTime", -1)]
        [InlineData("referenceArea", -1)]
        [InlineData("cd0", -1)]
        [InlineData("clMax", -1)]
        public void NonPhysical_Field_Is_Rejected(string field, double value) =>
            AssertRejection(() => MissileTypeLoader.LoadJson(Mutate(Base, field, value)), field);

        [Theory]
        [InlineData("lockRange")]
        [InlineData("seekerRange")]
        [InlineData("lethalRadius")]
        [InlineData("reacquireDelay")]
        [InlineData("minLaunchRange")]
        [InlineData("loftAngle")]
        [InlineData("launchMass")]
        [InlineData("cd0")]
        public void Zero_Keeps_Its_Documented_Meaning(string field) =>
            Assert.NotNull(MissileTypeLoader.LoadJson(Mutate(Base, field, 0)));

        [Fact]
        public void MinLaunchRange_Is_Optional_And_Defaults_To_Zero()
        {
            // Absent (the Base file declares no minLaunchRange): 0 - the universal 100 m
            // physical floor applies (T4.3(b): the IR missiles declare a representative
            // arming + acquisition distance; radar types leave the field absent).
            Assert.Equal(0.0, MissileTypeLoader.LoadJson(Base).MinLaunchRange, 9);
            // Present: the loader maps it through to the runtime type.
            var json = Mutate(Base, "minLaunchRange", 500);
            Assert.Equal(500.0, MissileTypeLoader.LoadJson(json).MinLaunchRange, 9);
        }

        [Fact]
        public void Zero_Energy_Fields_Mean_The_Legacy_Model()
        {
            var type = MissileTypeLoader.LoadJson(Mutate(Base, "launchMass", 0));
            Assert.False(MissileKinematics.HasEnergyModel(type));
        }

        [Theory]
        [InlineData("speed")]
        [InlineData("maxRange")]
        [InlineData("seekerRange")]
        public void Huge_Fields_Load(string field) =>
            Assert.NotNull(MissileTypeLoader.LoadJson(Mutate(Base, field, 1e300)));
    }

    // ==========================================================================
    // Map
    // ==========================================================================

    public class MapLoaderFuzz
    {
        private const string Base = """
        {
          "name": "Fuzz Map", "era": "Modern", "width": 40000, "depth": 40000,
          "blueBase": [4000, 4000, 0], "redBase": [36000, 36000, 0],
          "originLat": 37.5, "originLon": 26.7, "originAlt": 0,
          "terrain": { "type": "flat" }
        }
        """;

        [Fact]
        public void Base_File_Loads() => Assert.NotNull(MapLoader.LoadJson(Base));

        [Fact]
        public void Empty_String_Throws() =>
            Assert.Throws<JsonException>(() => MapLoader.LoadJson(""));

        [Fact]
        public void Null_Literal_Is_Rejected() =>
            AssertRejection(() => MapLoader.LoadJson("null"), "empty");

        [Fact]
        public void Truncated_Json_Throws() =>
            Assert.Throws<JsonException>(() => MapLoader.LoadJson(Base[..120]));

        [Fact]
        public void Unknown_Era_Throws() =>
            Assert.Throws<JsonException>(() => MapLoader.LoadJson(Mutate(Base, "era", "Steampunk")));

        [Theory]
        [InlineData("width", 0)]
        [InlineData("width", -1)]
        [InlineData("depth", 0)]
        [InlineData("depth", -1)]
        public void NonPositive_Size_Is_Rejected(string field, double value) =>
            AssertRejection(() => MapLoader.LoadJson(Mutate(Base, field, value)), field);

        [Theory]
        [InlineData("originLat", 95)]
        [InlineData("originLat", -95)]
        [InlineData("originLon", 185)]
        public void Out_Of_Range_Geo_Origin_Is_Rejected(string field, double value) =>
            AssertRejection(() => MapLoader.LoadJson(Mutate(Base, field, value)), field);

        [Fact]
        public void Short_Base_Array_Is_Rejected()
        {
            var json = Mutate(Base, "blueBase", JsonNode.Parse("[ 4000 ]"));
            AssertRejection(() => MapLoader.LoadJson(json), "blueBase");
        }

        [Fact]
        public void Zero_CellSize_Is_Rejected()
        {
            var json = Mutate(Base, "terrain", JsonNode.Parse(
                "{ \"type\": \"heightmap\", \"grid\": [[1, 2], [3, 4]], \"cellSize\": 0 }"));
            AssertRejection(() => MapLoader.LoadJson(json), "cellSize");
        }

        [Fact]
        public void Ragged_Heightmap_Grid_Is_Rejected()
        {
            var json = Mutate(Base, "terrain", JsonNode.Parse(
                "{ \"type\": \"heightmap\", \"grid\": [[1, 2], [3]] }"));
            Assert.Throws<InvalidDataException>(() => MapLoader.LoadJson(json));
        }

        [Fact]
        public void Negative_Elevations_Load()
        {
            // Below-sea-level terrain is legitimate (a valley floor), not a data error.
            var json = Mutate(Base, "terrain", JsonNode.Parse(
                "{ \"type\": \"heightmap\", \"grid\": [[-50, -20], [-10, 0]], \"cellSize\": 1000 }"));
            Assert.NotNull(MapLoader.LoadJson(json));
        }

        [Fact]
        public void Huge_Size_Loads() =>
            Assert.NotNull(MapLoader.LoadJson(Mutate(Base, "width", 1e300)));
    }
}
