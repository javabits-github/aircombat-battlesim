using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The 3D view's frame builder (W4 - phase 1 of the shared 3D-view concept): the honest
/// picture (the player's own sensors only), the sub-tick interpolation the tick loop's
/// <c>Alpha</c> exists for (the jet blends the sim's own previous/current positions; contact
/// tracks blend two generations of sensor estimates), the freshness rule (a track that left
/// the picture snaps to its fresh fix on reacquisition, never slides), the deterministic
/// order, and the observer contract.
/// </summary>
public class ViewFrameBuilderTests
{
    private const double Tick = 0.1; // the sim's cadence, matching the terminal / TickLoop

    // --- The fixture (the HudModelTests shape, local to this project) ----------------------------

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

    private static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos) =>
        new(sim.NextId())
        {
            Callsign = faction == Faction.Blue ? "Blue 1" : "Red 1",
            Faction = faction,
            Model = ConvModel(),
            Loadout = new Loadout(),
            Pos = pos,
            Heading = 0, // north
            Speed = 300,
            Fuel = 3_200,
            Skill = 0.5,
        };

    private static Contact ContactOn(int targetId, Vec3 estimatedPosition) => new()
    {
        TargetId = targetId,
        EstimatedPosition = estimatedPosition,
        Range = 1_000,
        Quality = 0.9,
        Source = SensorType.Radar,
    };

    /// <summary>A one-jet battle: the player's jet, its squadron, its pilot, its EW suite -
    /// the shape <see cref="HudModel.Build"/> reads, reused here (the builder reads the same
    /// state).</summary>
    private static (BattleSimulation sim, Aircraft jet, Pilot pilot) JetFight()
    {
        var sim = NewSim();
        var jet = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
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

    /// <summary>Ticks until the jet's own radar picks the foe up (the honest picture is the
    /// sensor system's output - the builder reads what the sensors emit, never the truth).</summary>
    private static void UntilContacted(BattleSimulation sim, Aircraft jet)
    {
        for (var i = 0; i < 50 && jet.Contacts.Count == 0; i++)
        {
            sim.Tick(Tick);
        }
    }

    // --- The player's jet -------------------------------------------------------------------------

    [Fact]
    public void TheJet_BlendsTheSimsOwnPreviousAndCurrentPositions()
    {
        var sim = NewSim();
        var jet = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(jet);
        sim.RecordStartingAircraft();
        var builder = new ViewFrameBuilder();

        // The sim's own pair: PrevPos (the last tick's state) and Pos (this tick's).
        jet.PrevPos = new Vec3(0, 0, 8_000);
        jet.Pos = new Vec3(100, 0, 8_000);

        Assert.Equal(0.0, builder.Update(jet, sim, alpha: 0.0).PlayerPos.X, 9);  // the last tick
        Assert.Equal(50.0, builder.Update(jet, sim, alpha: 0.5).PlayerPos.X, 9); // mid-blend
        Assert.Equal(100.0, builder.Update(jet, sim, alpha: 1.0).PlayerPos.X, 9); // this tick
    }

    [Fact]
    public void TheJet_CarriesItsAttitude_AndTheForwardVector()
    {
        var sim = NewSim();
        var jet = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(jet);
        sim.RecordStartingAircraft();
        var builder = new ViewFrameBuilder();

        jet.Heading = Math.PI / 2; // east
        jet.Speed = 100;
        jet.ClimbRate = 100; // pitch 45°
        jet.Bank = 3.0;
        jet.RollAttitude = 0.5; // sum 3.5 rad -> wrapped into (-pi, pi]

        var frame = builder.Update(jet, sim, alpha: 0.5);

        Assert.Equal(Math.PI / 2, frame.HeadingRad, 9);
        Assert.Equal(Math.PI / 4, frame.PitchRad, 9);
        Assert.Equal(MathUtil.WrapAngle(3.5), frame.RollRad, 9);
        Assert.Equal(ChaseCamera.ForwardFrom(Math.PI / 2, Math.PI / 4), frame.PlayerForward);
        Assert.Equal(Math.Sqrt(100 * 100 + 100 * 100), frame.SpeedMs, 9); // the true airspeed
    }

    // --- The honest contact picture -----------------------------------------------------------------

    [Fact]
    public void Contacts_RenderAtTheEstimates_InAscendingOrder_WithTheHudLabels()
    {
        var sim = NewSim();
        var jet = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000));
        sim.Aircraft.Add(jet);
        sim.RecordStartingAircraft();

        // Two tracks: one ahead-right (NE), one due astern (S). The higher id is added first -
        // the frame must still come out ascending (the log's order). Plus a stand-in track with
        // no entity behind it: the honest TRACK-n label.
        var ahead = NewAircraft(sim, Faction.Red, new Vec3(2_000, 2_000, 8_000));
        var astern = NewAircraft(sim, Faction.Red, new Vec3(0, -5_000, 8_000));
        sim.Aircraft.Add(astern); // added first -> lower id
        sim.Aircraft.Add(ahead);
        sim.RecordStartingAircraft();

        jet.Contacts.Add(ContactOn(ahead.Id, new Vec3(2_000, 2_000, 8_000)));
        jet.Contacts.Add(ContactOn(astern.Id, new Vec3(0, -5_000, 8_000)));
        jet.Contacts.Add(new Contact
        {
            TargetId = 999, // no entity behind it: the honest stand-in label
            EstimatedPosition = new Vec3(0, -5_000, 8_000),
            EstimatedVelocity = new Vec3(0, -200, 0),
            Range = 5_000,
            Quality = 0.6,
            Source = SensorType.InfraredSearch,
            Identification = Identification.Unknown,
            IsCoasted = true,
        });

        var builder = new ViewFrameBuilder();
        var frame = builder.Update(jet, sim, alpha: 0.5);

        Assert.Equal(3, frame.Contacts.Count);
        Assert.Equal(
            new[] { astern.Id, ahead.Id, 999 }.OrderBy(id => id).ToArray(),
            frame.Contacts.Select(c => c.TargetId).ToArray());

        var standIn = frame.Contacts.Last();
        Assert.Equal("TRACK 999", standIn.Label);
        Assert.Equal(Identification.Unknown, standIn.Identification);
        Assert.True(standIn.IsCoasted);
        Assert.Equal(new Vec3(0, -5_000, 8_000), standIn.Pos);  // no previous generation: the fix
        Assert.Equal(new Vec3(0, -200, 0), standIn.Vel);

        var known = frame.Contacts.First(c => c.TargetId == astern.Id);
        Assert.Equal("Red 1", known.Label); // one name per track, as the HUD reads it
        Assert.Equal(new Vec3(0, -5_000, 8_000), known.Pos);
        Assert.Equal(Identification.Hostile, known.Identification); // the pre-IFF default
    }

    [Fact]
    public void TheSelectedTrack_IsFlagged_ThroughThePilot()
    {
        var (sim, jet, pilot) = JetFight();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();
        UntilContacted(sim, jet);
        Assert.NotEmpty(jet.Contacts);

        // The selection rides the M1 seam's cycle command (the property is the pilot's own):
        // nothing selected yet -> the first contact in the ascending order.
        pilot.Manual = new ManualInput { Throttle = 1.0 };
        pilot.QueueCommand(ManualCommandKind.CycleTarget);
        sim.Tick(Tick);

        Assert.Equal(foe.Id, pilot.SelectedTargetId!.Value);

        var builder = new ViewFrameBuilder();
        var frame = builder.Update(jet, sim, alpha: 0.5);
        var selected = frame.Contacts.Single(c => c.IsSelected);
        Assert.Equal(foe.Id, selected.TargetId);
        Assert.Single(frame.Contacts); // the only track is the selected one
    }

    // --- The sub-tick interpolation -------------------------------------------------------------------

    [Fact]
    public void Contacts_BlendTheLastTwoTicks_ByAlpha()
    {
        var (sim, jet, _) = JetFight();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();
        UntilContacted(sim, jet);
        Assert.NotEmpty(jet.Contacts);

        var builder = new ViewFrameBuilder();

        // Observation one: the first fix renders at its estimate (no previous generation).
        var first = builder.Update(jet, sim, alpha: 1.0);
        var id = first.Contacts[0].TargetId;
        var posA = jet.Contacts.Single(c => c.TargetId == id).EstimatedPosition;

        // A tick lands: the generations roll over; the new fix renders whole (alpha 1).
        sim.Tick(Tick);
        var second = builder.Update(jet, sim, alpha: 1.0);
        var posB = second.Contacts.Single(c => c.TargetId == id).Pos;
        var fixB = jet.Contacts.Single(c => c.TargetId == id).EstimatedPosition;
        Assert.Equal(fixB.X, posB.X, 9);
        Assert.Equal(fixB.Y, posB.Y, 9);
        Assert.Equal(fixB.Z, posB.Z, 9);

        // The same tick, half-way: the blend sits between the two generations.
        var mid = builder.Update(jet, sim, alpha: 0.5);
        var posC = mid.Contacts.Single(c => c.TargetId == id).Pos;
        Assert.Equal((posA.X + posB.X) / 2, posC.X, 6);
        Assert.Equal((posA.Y + posB.Y) / 2, posC.Y, 6);
        Assert.Equal((posA.Z + posB.Z) / 2, posC.Z, 6);
    }

    [Fact]
    public void AlphaGuards_ClampIntoTheUnitInterval()
    {
        var (sim, jet, _) = JetFight();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();
        UntilContacted(sim, jet);
        Assert.NotEmpty(jet.Contacts);

        var builder = new ViewFrameBuilder();
        var id = builder.Update(jet, sim, alpha: 1.0).Contacts[0].TargetId;
        var posA = jet.Contacts.Single(c => c.TargetId == id).EstimatedPosition;

        sim.Tick(Tick);
        var posB = jet.Contacts.Single(c => c.TargetId == id).EstimatedPosition;

        // NaN reads as 0 (the previous generation); above 1 clamps to 1 (the current one).
        var atNaN = builder.Update(jet, sim, alpha: double.NaN).Contacts.Single(c => c.TargetId == id).Pos;
        Assert.Equal(posA.X, atNaN.X, 6);

        var atTwo = builder.Update(jet, sim, alpha: 2.0).Contacts.Single(c => c.TargetId == id).Pos;
        Assert.Equal(posB.X, atTwo.X, 6);
    }

    // --- The freshness rule ------------------------------------------------------------------------------

    [Fact]
    public void AReacquiredTrack_SnapsToItsFreshFix_NeverSlides()
    {
        var (sim, jet, _) = JetFight();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();
        UntilContacted(sim, jet);
        Assert.NotEmpty(jet.Contacts);

        var builder = new ViewFrameBuilder();
        var id = builder.Update(jet, sim, alpha: 1.0).Contacts[0].TargetId;

        // The foe leaves the picture (beyond the radar's reach): the track coasts for the
        // 3 s window (X11), then drops.
        foe.Pos = new Vec3(0, 100_000, 8_000);
        for (var i = 0; i < 40; i++)
        {
            sim.Tick(Tick);
        }

        Assert.Empty(jet.Contacts);

        // ... and comes back: the fresh fix renders whole (the generation from seconds ago is
        // past the freshness window), not a lerp from where the sensor let go of it.
        foe.Pos = new Vec3(0, 3_000, 8_000);
        UntilContacted(sim, jet);
        var frame = builder.Update(jet, sim, alpha: 0.5);

        var contact = frame.Contacts.Single(c => c.TargetId == id);
        var fix = jet.Contacts.Single(c => c.TargetId == id).EstimatedPosition;
        Assert.Equal(fix.X, contact.Pos.X, 9);
        Assert.Equal(fix.Y, contact.Pos.Y, 9);
        Assert.Equal(fix.Z, contact.Pos.Z, 9);
    }

    [Fact]
    public void Reset_ClearsTheGenerations()
    {
        var (sim, jet, _) = JetFight();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();
        UntilContacted(sim, jet);
        Assert.NotEmpty(jet.Contacts);

        var builder = new ViewFrameBuilder();
        builder.Update(jet, sim, alpha: 1.0); // generation one
        sim.Tick(Tick);
        builder.Update(jet, sim, alpha: 1.0); // generation two: the blend would have two legs

        builder.Reset(); // a new battle: the old generations are gone

        var frame = builder.Update(jet, sim, alpha: 0.5);
        var contact = frame.Contacts[0];
        var fix = jet.Contacts.Single(c => c.TargetId == contact.TargetId).EstimatedPosition;
        Assert.Equal(fix.X, contact.Pos.X, 9); // the first fix after a reset renders whole
    }

    // --- The observer contract ------------------------------------------------------------------------------

    [Fact]
    public void Update_IsAPureObserver_ItMutatesNothing()
    {
        var (sim, jet, _) = JetFight();
        var foe = NewAircraft(sim, Faction.Red, new Vec3(0, 3_000, 8_000));
        sim.Aircraft.Add(foe);
        sim.RecordStartingAircraft();
        UntilContacted(sim, jet);

        var builder = new ViewFrameBuilder();

        // The battle's state before and after a run of frame builds: identical (the builder
        // reads; it never writes - determinism intact, the TacView-exporter pattern).
        var before = (Time: sim.Time, Jet: jet.Pos, Contacts: jet.Contacts.Count);
        for (var i = 0; i < 5; i++)
        {
            builder.Update(jet, sim, alpha: 0.3);
        }

        Assert.Equal(before.Time, sim.Time);
        Assert.Equal(before.Jet, jet.Pos);
        Assert.Equal(before.Contacts, jet.Contacts.Count);
    }
}