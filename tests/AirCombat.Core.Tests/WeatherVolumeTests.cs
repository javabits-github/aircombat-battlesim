using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// The H2 acceptance suite: weather as volumes, not just a scalar field. Three mechanisms,
/// one contract - every one of them <b>inert under clear weather</b>, so the canonical
/// battles (all <see cref="Weather.Clear"/>) stay bit-for-bit the pre-H2 simulation:
/// <list type="bullet">
/// <item><b>Cloud cells</b> (<see cref="CloudCell"/>): discrete cloud volumes that occlude
/// the optical/IR sensors - a visual/IR-lock/IRST ray through a cell yields no contact,
/// while radar is all-weather and passes through.</item>
/// <item><b>Turbulence</b>: the wind drives a deterministic gust (a pure function of
/// position and time, no RNG) that rides the flight model's air-mass drift - it perturbs
/// the flight path, and twin runs stay identical.</item>
/// <item><b>Icing</b>: cold, moist air costs thrust (<see cref="Weather.IcingFactor"/>).</item>
/// </list>
/// The geometry pins are pure (no sim), the sensor pins use the standard fixture battle,
/// and the battle-level pins mirror <c>SpatialWeatherSimTests</c>' twin-run pattern.
/// </summary>
public class WeatherVolumeTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    /// <summary>A cloud cell straddling the east-west line at y = 0, z = 8 000 m.</summary>
    private static CloudCell MidCell() => new(2_000, 0, 3_000, 7_000, 9_000);

    /// <summary>Clear weather carrying one cloud cell (the scalar conditions stay clear).</summary>
    private static Weather WithCell(CloudCell? cell = null)
    {
        var w = Weather.Clear();
        w.CloudCells.Add(cell ?? MidCell());
        return w;
    }

    // --- The occlusion geometry (pure) ------------------------------------------------

    [Fact]
    public void A_Piercing_Ray_Is_Blocked()
    {
        // The core predicate: a ray whose segment pierces the cell - horizontally through
        // its middle, or vertically up through the column - is blocked.
        var w = WithCell();
        Assert.True(w.OpticallyBlocked(new Vec3(0, 0, 8_000), new Vec3(4_000, 0, 8_000)),
            "a horizontal ray through the cell's middle must be blocked");
        Assert.True(w.OpticallyBlocked(new Vec3(2_000, 0, 1_000), new Vec3(2_000, 0, 12_000)),
            "a vertical ray straight up through the column must be blocked");
        Assert.True(w.OpticallyBlocked(new Vec3(2_000, 0, 8_000), new Vec3(5_050, 0, 8_000)),
            "a ray that exits through the cell wall is still blocked (binary occlusion)");
    }

    [Fact]
    public void ARay_Missing_The_Cell_Passes()
    {
        // The negative geometry: below the base, above the top, beside the column, or past
        // its far side - and an empty cell list - all pass.
        var w = WithCell();
        Assert.False(w.OpticallyBlocked(new Vec3(0, 0, 5_000), new Vec3(4_000, 0, 5_000)),
            "a ray below the cloud base must pass");
        Assert.False(w.OpticallyBlocked(new Vec3(0, 0, 9_500), new Vec3(4_000, 0, 9_500)),
            "a ray above the cloud top must pass");
        Assert.False(w.OpticallyBlocked(new Vec3(2_000, 5_000, 8_000), new Vec3(2_000, 9_000, 8_000)),
            "a ray passing beside the column (XY miss) must pass");
        Assert.False(WithCell(new CloudCell(20_000, 0, 3_000, 7_000, 9_000))
            .OpticallyBlocked(new Vec3(0, 0, 8_000), new Vec3(4_000, 0, 8_000)),
            "a cell far beyond the segment must not block");
        Assert.False(Weather.Clear().OpticallyBlocked(new Vec3(0, 0, 8_000), new Vec3(4_000, 0, 8_000)),
            "no cells: nothing is occluded (the pre-H2 picture)");
    }

    [Fact]
    public void An_Endpoint_Inside_A_Cell_Is_Blocked()
    {
        // A jet *in* the cloud cannot see out (the ray starts inside the cell), and a jet
        // flying into the cloud is occluded (the ray ends inside).
        var w = WithCell();
        Assert.True(w.OpticallyBlocked(new Vec3(2_000, 0, 8_000), new Vec3(40_000, 0, 8_000)),
            "a ray starting inside the cell must be blocked");
        Assert.True(w.OpticallyBlocked(new Vec3(0, 0, 8_000), new Vec3(2_000, 0, 8_000)),
            "a ray ending at the cell's center must be blocked");
    }

    // --- The sensor gates ---------------------------------------------------------------

    [Fact]
    public void A_Cloud_Cell_Blocks_Visual_Acquisition()
    {
        // The acceptance criterion, at the sensor level: a target 4.5 km away - outside
        // the 4 km IR lock and a dialed-down radar (3 km), so only the 6 km visual can
        // reach it - is a sharp visual contact in clear air; put a cloud cell on the ray
        // and the fix is gone. (The radar side of the same coin - it holds through the
        // cell - is pinned by Radar_Passes_Through_Clouds below.)
        var model = ConvModel(radarRange: 3_000);

        var clear = NewSim();
        var o1 = NewAircraft(clear, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t1 = NewAircraft(clear, Faction.Red, new Vec3(4_500, 0, 8_000), heading: Math.PI / 2);
        clear.Aircraft.Add(o1); clear.Aircraft.Add(t1);
        clear.Sensors.UpdateContacts();
        var clearContact = Assert.Single(o1.OwnContacts, c => c.TargetId == t1.Id);
        Assert.True(clearContact.Source == SensorType.Visual, "clear air: the eye sees the target");

        var cloudy = NewSim(weather: WithCell());
        var o2 = NewAircraft(cloudy, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t2 = NewAircraft(cloudy, Faction.Red, new Vec3(4_500, 0, 8_000), heading: Math.PI / 2);
        cloudy.Aircraft.Add(o2); cloudy.Aircraft.Add(t2);
        cloudy.Sensors.UpdateContacts();
        Assert.True(o2.OwnContacts.Count == 0,
            "through the cell the visual fix is lost — no contact at all");
    }

    [Fact]
    public void A_Cloud_Cell_Blocks_IRST()
    {
        // The passive infrared search is blocked too: at 12 km only the IRST reaches (the
        // visual is 6 km, the IR lock 4 km, the radar dialed down), so a cell on the ray
        // erases the only contact.
        var model = ConvModel(radarRange: 1, irstRange: 18_000);

        var clear = NewSim();
        var o1 = NewAircraft(clear, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t1 = NewAircraft(clear, Faction.Red, new Vec3(12_000, 0, 8_000), heading: Math.PI / 2);
        clear.Aircraft.Add(o1); clear.Aircraft.Add(t1);
        clear.Sensors.UpdateContacts();
        var clearContact = Assert.Single(o1.OwnContacts, c => c.TargetId == t1.Id);
        Assert.Equal(SensorType.InfraredSearch, clearContact.Source);

        var cloudy = NewSim(weather: WithCell(new CloudCell(6_000, 0, 3_000, 7_000, 9_000)));
        var o2 = NewAircraft(cloudy, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t2 = NewAircraft(cloudy, Faction.Red, new Vec3(12_000, 0, 8_000), heading: Math.PI / 2);
        cloudy.Aircraft.Add(o2); cloudy.Aircraft.Add(t2);
        cloudy.Sensors.UpdateContacts();
        Assert.True(o2.OwnContacts.Count == 0,
            "through the cell the IRST fix is lost — no contact at all");
    }

    [Fact]
    public void A_Cloud_Cell_Blocks_The_IrLock()
    {
        // The IR missile's seeker acquisition, isolated: in hazy air (visibility 0.5) the
        // visual range shrinks to 3 km, so at 3.5 km - outside the visual and the dialed-
        // down radar, inside the 4 km IR lock - the IR contact is the only one in play.
        // (In clear air the visual fix always outranks the IR one on quality, so the haze
        // is what makes the IR lock the per-target best.) A cell on the ray kills it.
        var model = ConvModel(radarRange: 1);

        var hazy = NewSim(weather: new Weather { Visibility = 0.5 });
        var o1 = NewAircraft(hazy, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t1 = NewAircraft(hazy, Faction.Red, new Vec3(3_500, 0, 8_000), heading: Math.PI / 2);
        hazy.Aircraft.Add(o1); hazy.Aircraft.Add(t1);
        hazy.Sensors.UpdateContacts();
        var hazyContact = Assert.Single(o1.OwnContacts, c => c.TargetId == t1.Id);
        Assert.True(hazyContact.Source == SensorType.Infrared,
            "hazy air at 3.5 km: the IR lock is the only sensor in reach");

        // The same haze plus a cloud cell on the ray: the seeker cannot acquire through it.
        var hazyWithCell = new Weather { Visibility = 0.5 };
        hazyWithCell.CloudCells.Add(MidCell());
        var cloudy = NewSim(weather: hazyWithCell);
        var o2 = NewAircraft(cloudy, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t2 = NewAircraft(cloudy, Faction.Red, new Vec3(3_500, 0, 8_000), heading: Math.PI / 2);
        cloudy.Aircraft.Add(o2); cloudy.Aircraft.Add(t2);
        cloudy.Sensors.UpdateContacts();
        Assert.True(o2.OwnContacts.Count == 0,
            "through the cell the IR seeker cannot acquire — no contact");
    }

    [Fact]
    public void Radar_Passes_Through_Clouds()
    {
        // The all-weather invariant, pinned on its own: the same cell that erases the
        // visual fix leaves the radar contact untouched (source and range alike - the
        // scalar SensorFactor, not the cell, is what shortens radar range statistically).
        var model = ConvModel(radarRange: 45_000);

        var clear = NewSim();
        var o1 = NewAircraft(clear, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t1 = NewAircraft(clear, Faction.Red, new Vec3(4_000, 0, 8_000), heading: Math.PI / 2);
        clear.Aircraft.Add(o1); clear.Aircraft.Add(t1);
        clear.Sensors.UpdateContacts();

        var cloudy = NewSim(weather: WithCell());
        var o2 = NewAircraft(cloudy, Faction.Blue, new Vec3(0, 0, 8_000), model: model);
        var t2 = NewAircraft(cloudy, Faction.Red, new Vec3(4_000, 0, 8_000), heading: Math.PI / 2);
        cloudy.Aircraft.Add(o2); cloudy.Aircraft.Add(t2);
        cloudy.Sensors.UpdateContacts();

        var c1 = Assert.Single(o1.OwnContacts, c => c.TargetId == t1.Id);
        var c2 = Assert.Single(o2.OwnContacts, c => c.TargetId == t2.Id);
        Assert.Equal(c1.Source, c2.Source);
        Assert.Equal(c1.Range, c2.Range, 9);
        Assert.Equal(c1.Quality, c2.Quality, 9);
    }

    // --- Turbulence ---------------------------------------------------------------------

    [Fact]
    public void Calm_Air_Carries_No_Gust()
    {
        // The inertness pin: zero wind => zero turbulence intensity => zero gust, so the
        // flight model's drift is exactly the historical wind drift (zero here) - Clear
        // weather's flight path is bit-for-bit the pre-H2 one.
        var w = Weather.Clear();
        Assert.Equal(0.0, w.TurbulenceIntensity, 12);
        Assert.Equal(Vec3.Zero, w.At(new Vec3(10_000, 20_000, 5_000)).TurbulenceGust);
    }

    [Fact]
    public void The_Gust_Is_Deterministic_And_Bounded()
    {
        // The gust is a pure function of (position, time): the same sample twice is
        // bit-for-bit equal, and its magnitude stays within the physical bound
        // (two sine components per axis x the wind-scaled amplitude).
        var storm = Weather.Storm(); // 28 m/s wind: intensity 0.7
        var p = new Vec3(12_345, 23_456, 7_890);

        var g1 = storm.At(p).TurbulenceGust;
        var g2 = storm.At(p).TurbulenceGust;
        Assert.Equal(g1, g2); // deterministic: no state, no RNG
        Assert.NotEqual(Vec3.Zero, g1);

        // Bound: |gust| <= 2√3 x amplitude, amplitude = 0.15 x speed x intensity.
        var intensity = storm.TurbulenceIntensity;
        Assert.Equal(28.0 / 40.0, intensity, 9);
        var bound = 2 * Math.Sqrt(3) * 0.15 * storm.WindSpeed * intensity;
        Assert.InRange(g1.Length, 0.0, bound + 1e-9);

        // The overcast (8 m/s) is far calmer than the storm - the intensity scales.
        var overcastGust = Weather.Overcast().At(p).TurbulenceGust;
        Assert.True(overcastGust.Length < g1.Length,
            $"lighter wind should gust less: {overcastGust.Length:F2} vs {g1.Length:F2} m/s");
    }

    [Fact]
    public void Turbulence_Rides_The_Flight_Path()
    {
        // The wiring pin (the same shape as FlightModelTests.Wind_Drifts_The_Aircraft):
        // Two identical jets, one advected by a hand-set gust - the gust displaces the
        // jet exactly like wind does (gust x time), on top of the calm air.
        var sim = NewSim(); // only for the id counter; the jets are stepped by hand
        var calm = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), heading: 0);
        var gusty = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), heading: 0);
        var calmWeather = Weather.Clear();
        var gustyWeather = new Weather { TurbulenceGust = new Vec3(10, 0, 0) }; // 10 m/s east gust

        for (var i = 0; i < 100; i++) // 10 s
        {
            FlightModel.Step(calm, 0, 0, 0, Tick, calmWeather, 0);
            FlightModel.Step(gusty, 0, 0, 0, Tick, gustyWeather, 0);
        }

        var dx = gusty.Pos.X - calm.Pos.X;
        Assert.True(dx is >= 80 and <= 120,
            $"a 10 m/s gust over 10 s drifts the jet ≈ 100 m east (got {dx:F1} m)");
    }

    // --- The battle-level acceptance -----------------------------------------------------

    [Fact]
    public void A_Stormy_Battle_Is_Deterministic()
    {
        // The determinism contract under the new mechanisms: two identically configured
        // storm battles (same seed) run to identical states - the gust pseudo-noise and
        // the occlusion geometry are pure functions of (position, time), so the seed
        // alone still decides everything.
        const int seed = 7;
        var a = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(Weather.Storm()), 2_000);
        var b = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(Weather.Storm()), 2_000);

        Assert.Equal(a.Aircraft.Count, b.Aircraft.Count);
        for (var i = 0; i < a.Aircraft.Count; i++)
        {
            Assert.Equal(a.Aircraft[i].Pos.X, b.Aircraft[i].Pos.X, 9);
            Assert.Equal(a.Aircraft[i].Pos.Y, b.Aircraft[i].Pos.Y, 9);
            Assert.Equal(a.Aircraft[i].Pos.Z, b.Aircraft[i].Pos.Z, 9);
            Assert.Equal(a.Aircraft[i].Alive, b.Aircraft[i].Alive);
        }
    }

    [Fact]
    public void A_Stormy_Battle_Diverges_From_Its_Clear_Twin()
    {
        // The perturbation pin: the same skirmish (same seed) in clear air vs under a
        // storm - the wind drift, the turbulence gusts and the degraded sensor picture
        // move the battle away from its clear twin. (The gust wiring itself is pinned
        // above at the model level; this is the end-to-end acceptance.)
        const int seed = 7;

        var clear = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(Weather.Clear()), 2_000);
        var stormy = Run(Scenarios.Skirmish(TestData.Fencer(), seed).WithWeather(Weather.Storm()), 2_000);

        var maxDrift = 0.0;
        for (var i = 0; i < Math.Min(clear.Aircraft.Count, stormy.Aircraft.Count); i++)
            maxDrift = Math.Max(maxDrift, (clear.Aircraft[i].Pos - stormy.Aircraft[i].Pos).Length);
        Assert.True(maxDrift > 1.0,
            $"Expected the stormy battle to diverge from the clear twin; max aircraft drift {maxDrift:F2} m");
    }

    // --- Icing ---------------------------------------------------------------------------

    [Fact]
    public void Icing_Is_One_In_Warm_Or_Dry_Air()
    {
        // The inertness pin: warm air (>= +5 °C) and cold-but-dry air carry no icing -
        // the factor is exactly 1.0, so Clear weather's thrust is bit-for-bit unchanged.
        Assert.Equal(1.0, Weather.Clear().IcingFactor, 12); // 15 °C, dry
        Assert.Equal(1.0, new Weather { Temperature = 25 }.IcingFactor, 12);
        Assert.Equal(1.0, new Weather { Temperature = -15 }.IcingFactor, 12); // cold, but dry

        // Cold and moist: the factor drops toward the 0.75 floor (a quarter of the thrust).
        var mild = new Weather { Temperature = 0, CloudCover = 0.2 };
        Assert.InRange(mild.IcingFactor, 0.98, 1.0);
        var wet = new Weather { Temperature = -15, CloudCover = 0.8 };
        Assert.InRange(wet.IcingFactor, 0.79, 0.81); // 1 - 0.25 x 1 x 0.8
        var extreme = new Weather { Temperature = -60, CloudCover = 1.0, Precipitation = 1.0 };
        Assert.Equal(0.75, extreme.IcingFactor, 9); // the floor
    }

    [Fact]
    public void Icing_Slows_A_Jet_In_Cold_Moist_Air()
    {
        // The wiring pin: two identical jets at -15 °C - one in dry air (no icing), one
        // in cloud (icing costs thrust). Same temperature => same air density, so the
        // only difference is the icing factor: the iced jet ends up slower.
        var sim = NewSim(); // only for the id counter; the jets are stepped by hand
        var dry = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), heading: 0);
        var wet = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), heading: 0);
        var dryWeather = new Weather { Temperature = -15 };
        var wetWeather = new Weather { Temperature = -15, CloudCover = 0.8 };

        for (var i = 0; i < 200; i++) // 20 s
        {
            FlightModel.Step(dry, 0, 0, 0, Tick, dryWeather, 0);
            FlightModel.Step(wet, 0, 0, 0, Tick, wetWeather, 0);
        }

        Assert.True(dry.Alive && wet.Alive, "both jets should survive the test window");
        Assert.True(wet.Airspeed < dry.Airspeed - 1.0,
            $"the iced jet should be slower: {wet.Airspeed:F1} vs {dry.Airspeed:F1} m/s");
    }

    // --- The presets ----------------------------------------------------------------------

    [Fact]
    public void Built_In_Presets_Carry_No_Cloud_Cells()
    {
        // The golden-preserving posture: no built-in preset ships cloud cells (cells are
        // scenario data - a battle opts in), and every canonical scenario is Clear, so
        // the golden hash holds by construction.
        foreach (var w in new[]
        {
            Weather.Clear(), Weather.Overcast(), Weather.Storm(),
            Weather.ClearVarying(), Weather.OvercastVarying(), Weather.StormVarying(),
            Weather.FrontalPassage(40_000), Weather.Shear(),
        })
            Assert.Empty(w.CloudCells);
    }

    [Fact]
    public void Presets_Are_Reproducible_Across_Instances()
    {
        // The acceptance criterion: a preset rebuilt from scratch samples identically -
        // the H2 mechanisms (cells, gust, icing) carry no hidden state, so two fresh
        // instances give the same snapshot at the same position and time.
        var p = new Vec3(12_345, 23_456, 7_890);
        foreach (var (first, second) in new[]
        {
            (Weather.Storm(), Weather.Storm()),
            (Weather.FrontalPassage(40_000), Weather.FrontalPassage(40_000)),
            (Weather.Shear(), Weather.Shear()),
        })
        {
            var s1 = first.At(p, 40_000, 40_000);
            var s2 = second.At(p, 40_000, 40_000);
            Assert.Equal(s1.WindSpeed, s2.WindSpeed, 12);
            Assert.Equal(s1.Visibility, s2.Visibility, 12);
            Assert.Equal(s1.CloudCover, s2.CloudCover, 12);
            Assert.Equal(s1.Temperature, s2.Temperature, 12);
            Assert.Equal(s1.TurbulenceGust, s2.TurbulenceGust);
            Assert.Equal(s1.IcingFactor, s2.IcingFactor, 12);
        }
    }

    /// <summary>Run a battle to completion (or a tick cap) and return the sim.</summary>
    private static BattleSimulation Run(Scenario scenario, int maxTicks)
    {
        var sim = scenario.Build();
        for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
            sim.Tick(Tick);
        return sim;
    }
}