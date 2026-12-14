using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The HUD frame builder (<c>frontend-shared-core.md</c> section HUD v1 spec): the frame the
/// cockpit renderers draw is assembled from the battle by a pure observer - honest sensing
/// (the player's own picture only), display units, the deterministic contact order. These
/// tests pin the builder's contract; the geometry itself is pinned by <see cref="HudMathTests"/>.
/// </summary>
public class HudModelTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    // --- The fixture (the ManualFlightTests shape, local to this project) ---------------------

    private static BattleSimulation NewSim() => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test",
            Era = Era.Modern,
            Width = 40_000,
            Depth = 40_000,
            BlueBase = new Vec3(4_000, 4_000, 0),
            RedBase = new Vec3(36_000, 36_000, 0),
            Terrain = FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = Weather.Clear(),
    };

    private static AircraftModel ConvModel() => new()
    {
        Name = "Conv", Mass = 9_500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        MaxThrust = 115_000, MilitaryThrust = 70_000, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3_200, Tsfc = 0.4288, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = 45_000, VisualRange = 6_000, Rcs = 1.0,
        JammerRange = 0, JammerPower = 0, HasDataLink = true, IrstRange = 0, Stealth = false,
    };

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos, Loadout? loadout = null) =>
        new(sim.NextId())
        {
            Callsign = faction == Faction.Blue ? "Blue 1" : "Red 1",
            Faction = faction,
            Model = ConvModel(),
            Loadout = loadout ?? new Loadout(),
            Pos = pos,
            Heading = 0, // north
            Speed = 300,
            Fuel = 3_200,
            Skill = 0.5,
        };

    private static MissileType Missile(string name, int foxNumber) => new()
    {
        Name = name,
        Speed = 800, MaxRange = 50_000, LaunchRange = 30_000, LockRange = 40_000,
        MaxAspect = 1.0, MaxTurnG = 30, Pk = 0.7, Proximity = 15,
        SeekerRange = 20_000, SeekerError = 0.002,
        FoxNumber = foxNumber,
    };

    private static Contact ContactOn(int targetId, Vec3 estimatedPosition) => new()
    {
        TargetId = targetId,
        EstimatedPosition = estimatedPosition,
        Range = 1_000, // the sensor's own range field; the frame's geometry reads positions
        Quality = 0.9,
        Source = SensorType.Radar,
    };

    /// <summary>A one-jet battle: the player's jet, its squadron, its pilot, its EW suite -
    /// the shape <see cref="HudModel.Build"/> reads (nothing else is required to build a frame).</summary>
    private static (BattleSimulation sim, Aircraft jet, Pilot pilot) JetFight(Loadout? loadout = null)
    {
        var sim = NewSim();
        var jet = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), loadout);
        sim.Aircraft.Add(jet);
        sim.RecordStartingAircraft(); // a one-sided battle must not end on tick one
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = jet });
        var sq = new Squadron { Name = "BlueSq", Faction = Faction.Blue };
        sq.Members.Add(jet);
        sim.Squadrons.Add(sq);
        var pilot = new Pilot { Aircraft = jet, Squadron = sq };
        sim.AddPilot(pilot);
        return (sim, jet, pilot);
    }

    // --- The frame's flight state -------------------------------------------------------------

    [Fact]
    public void Build_ReadsTheFlightStateInDisplayUnits()
    {
        var (sim, jet, _) = JetFight();
        jet.Heading = Math.PI / 2; // east
        jet.ClimbRate = 100;
        jet.Speed = 100; // pitch 45°
        jet.Bank = 0.5;
        jet.RollAttitude = 0.2;
        jet.Throttle = 0.7;
        jet.Afterburner = true;
        jet.Fuel = 1_600; // half of the 3_200 capacity
        jet.Integrity = 0.8;

        var frame = HudModel.Build(jet, sim);

        Assert.Equal(90.0, frame.HeadingDeg, 9);
        Assert.Equal(45.0, frame.PitchDeg, 9);
        Assert.Equal((0.5 + 0.2) * HudMath.DegPerRad, frame.RollDeg, 9);
        Assert.Equal(Math.Sqrt(100 * 100 + 100 * 100), frame.SpeedMs, 9); // the true airspeed
        Assert.Equal(8_000.0, frame.AltitudeM, 9);
        Assert.Equal(100.0, frame.VerticalSpeedMs, 9);
        Assert.Equal(0.7, frame.Throttle, 9);
        Assert.True(frame.Afterburner);
        Assert.Equal(0.5, frame.FuelFraction, 9);
        Assert.Equal(0.8, frame.Integrity, 9);
        Assert.Equal("Blue 1", frame.Callsign);
        Assert.Equal("Conv", frame.Airframe);
        Assert.False(frame.IsManual); // AI-driven until the seam takes it
        Assert.Null(frame.SelectedTargetId);
    }

    [Fact]
    public void Build_MarksTheJetManual_WhenTheSeamTakesIt()
    {
        var (sim, jet, pilot) = JetFight();

        pilot.Manual = new ManualInput { Throttle = 1.0 };
        Assert.True(HudModel.Build(jet, sim).IsManual);

        pilot.Manual = null; // released back to the AI
        Assert.False(HudModel.Build(jet, sim).IsManual);
    }

    // --- The weapon / fuel state ---------------------------------------------------------------

    [Fact]
    public void Build_ListsTheStores_WithFoxNumbers_AndTheCountermeasureCounts()
    {
        var loadout = new Loadout { GunAmmo = 250, Flares = 30, Chaff = 40 };
        loadout.Missiles.Add(new MissileLoad { Type = Missile("AIM-120", 3), Count = 4 });
        loadout.Missiles.Add(new MissileLoad { Type = Missile("AIM-9X", 1), Count = 2 });
        loadout.Missiles.Add(new MissileLoad { Type = Missile("Spent", 1), Count = 0 });
        var (sim, jet, _) = JetFight(loadout);

        var frame = HudModel.Build(jet, sim);

        Assert.Equal(250, frame.GunAmmo);
        Assert.Equal(30, frame.Flares);
        Assert.Equal(40, frame.Chaff);
        Assert.Equal(2, frame.Stores.Count); // the spent rack drops off the panel
        Assert.Equal("AIM-120", frame.Stores[0].Name);
        Assert.Equal(3, frame.Stores[0].FoxNumber);
        Assert.Equal(4, frame.Stores[0].Count);
        Assert.Equal("AIM-9X", frame.Stores[1].Name);
        Assert.Equal(1, frame.Stores[1].FoxNumber);
    }

    // --- The honest contact picture -------------------------------------------------------------

    [Fact]
    public void Build_ReadsTheJetsOwnPicture_WithTheDeterministicOrder()
    {
        var (sim, jet, _) = JetFight();

        // Two tracks the jet's own sensors hold: one ahead-right (NE), one due astern (S).
        // The higher id is added first - the frame must still come out ascending (the log's order).
        var ahead = NewAircraft(sim, Faction.Red, new Vec3(2_000, 2_000, 8_000));
        var astern = NewAircraft(sim, Faction.Red, new Vec3(0, -5_000, 8_000));
        sim.Aircraft.Add(astern); // added first -> lower id
        sim.Aircraft.Add(ahead);
        sim.RecordStartingAircraft();

        jet.Contacts.Add(ContactOn(ahead.Id, new Vec3(2_000, 2_000, 8_000)));
        jet.Contacts.Add(ContactOn(astern.Id, new Vec3(0, -5_000, 8_000)));
        jet.Contacts[1].Identification = Identification.Friendly; // the IFF the track carries

        var frame = HudModel.Build(jet, sim);

        Assert.Equal(2, frame.Contacts.Count);
        Assert.Equal(
            new[] { astern.Id, ahead.Id }.OrderBy(id => id).ToArray(),
            frame.Contacts.Select(c => c.TargetId).ToArray());

        var north = frame.Contacts.First(c => c.TargetId == ahead.Id);
        var south = frame.Contacts.First(c => c.TargetId == astern.Id);

        // The NE track: ahead-right of a north-heading jet (45°); the S track: dead astern.
        Assert.Equal(45.0, north.RelativeBearingDeg, 6);
        Assert.Equal(180.0, Math.Abs(south.RelativeBearingDeg), 6);
        Assert.Equal(Identification.Friendly, south.Identification);

        // The labels resolve to the callsigns of the entities the jet's picture holds.
        Assert.Equal(ahead.Callsign, north.Label);
        Assert.Equal(astern.Callsign, south.Label);

        // The scope ranged itself over the furthest track (the 10 km ladder rung); both
        // contacts sit inside it.
        Assert.Equal(10_000.0, frame.ScopeRangeM, 9);
        Assert.All(frame.Contacts, c => Assert.False(c.Scope.Out));
    }

    [Fact]
    public void Build_UnknownTrack_FallsBackToATrackLabel()
    {
        var (sim, jet, _) = JetFight();

        // A track with no entity behind it (the picture, not the registry, is what the pilot
        // knows): the label is the honest stand-in.
        jet.Contacts.Add(new Contact
        {
            TargetId = 999,
            EstimatedPosition = new Vec3(0, 3_000, 8_000),
            Range = 3_000,
            Quality = 0.6,
            Source = SensorType.InfraredSearch,
            Identification = Identification.Unknown,
        });

        var frame = HudModel.Build(jet, sim);

        Assert.Single(frame.Contacts);
        Assert.Equal("TRACK 999", frame.Contacts[0].Label);
    }

    [Fact]
    public void Build_EmptyPicture_StillRangedsTheScope_AndCarriesNoWarnings()
    {
        var (sim, jet, _) = JetFight();

        var frame = HudModel.Build(jet, sim);

        Assert.Empty(frame.Contacts);
        Assert.Equal(HudMath.ScopeRangeLadderKm[0] * 1_000, frame.ScopeRangeM, 9); // the base rung - never dark
        Assert.False(frame.Warnings.Rwr);
        Assert.False(frame.Warnings.GroundRwr);
        Assert.False(frame.Warnings.InboundMissile);
        Assert.Null(frame.Warnings.InboundBearingDeg);
        Assert.Empty(frame.Ticker);
    }

    // --- The selection + the live-picture path ---------------------------------------------------

    [Fact]
    public void Build_SelectionMarksTheCycledTrack_InALiveBattle()
    {
        var (sim, jet, pilot) = JetFight();

        // A foe 3 km dead north - inside the jet's picture within a few ticks (the same
        // geometry the M1 weapon tests use). The foe flies straight (no pilot of its own -
        // the test is about the HUD's read of the seam, not the foe's AI).
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();

        for (var i = 0; i < 10 && jet.Contacts.Count == 0; i++)
        {
            sim.Tick(Tick);
        }

        Assert.NotEmpty(jet.Contacts); // the jet's own sensors saw the foe

        pilot.Manual = new ManualInput { Throttle = 1.0 }; // take the stick
        pilot.QueueCommand(ManualCommandKind.CycleTarget); // ... and select
        sim.Tick(Tick);

        Assert.Equal(foe.Id, pilot.SelectedTargetId);

        var frame = HudModel.Build(jet, sim);
        Assert.Contains(frame.Contacts, c => c.IsSelected && c.TargetId == foe.Id);
        Assert.Equal(foe.Id, frame.SelectedTargetId);
    }

    // --- The event ticker ------------------------------------------------------------------------

    [Fact]
    public void Build_Ticker_CarriesTheMostRecentEvents_InOrder()
    {
        var (sim, jet, _) = JetFight();

        for (var i = 0; i < HudModel.TickerEvents + 5; i++)
        {
            sim.RaiseEvent(SimEventType.Info, $"event {i}");
        }

        var frame = HudModel.Build(jet, sim);

        Assert.Equal(HudModel.TickerEvents, frame.Ticker.Count);
        Assert.Equal("event 5", frame.Ticker[0].Message); // the oldest kept
        Assert.Equal($"event {HudModel.TickerEvents + 4}", frame.Ticker[^1].Message); // newest last
        Assert.All(frame.Ticker, line => Assert.Equal(SimEventType.Info, line.Type));
    }
}
