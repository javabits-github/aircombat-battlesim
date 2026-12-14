using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the C7 radar track-quality model: the scan ripple (the fire-control quality
/// oscillates as the search beam sweeps past - full on the dwell, dipping on the far side)
/// and the track confirmation (a held track converges to a better solution - up to
/// +ConfirmBonus). Both ride the radar contact <b>quality</b> only - the detection
/// membership (range / LOS gates) is unchanged - on both the air and the ground paths.
/// The pure helpers are pinned in <see cref="RadarPhysicsTests"/>; these tests pin the
/// accumulator semantics and the wiring through the two sensor systems.
/// </summary>
public class RadarTrackQualityTests
{
    // --- The held-time accumulator (pure Track semantics) ------------------------------

    [Fact]
    public void Held_Seconds_Accumulate_While_The_Track_Is_Continuously_Fixed()
    {
        var track = new Track();
        var measurement = new Vec3(1_000, 0, 8_000);

        track.Update(measurement, 0.0); // the first fix establishes the track, no hold yet
        Assert.Equal(0.0, track.HeldSeconds, 12);

        for (var i = 1; i <= 20; i++)
            track.Update(measurement, i * 0.1); // a fix every tick

        Assert.Equal(2.0, track.HeldSeconds, 9); // 20 fixes x 0.1 s
    }

    [Fact]
    public void Held_Seconds_Restart_After_A_Lost_Track()
    {
        var track = new Track();
        var measurement = new Vec3(1_000, 0, 8_000);

        track.Update(measurement, 0.0);
        for (var i = 1; i <= 20; i++)
            track.Update(measurement, i * 0.1); // 2 s of continuous fixes
        Assert.Equal(2.0, track.HeldSeconds, 9);

        // A gap beyond the hold window (masked / out of range): the track was lost and
        // re-acquired - the confirmation restarts from zero (the position file survives).
        track.Update(measurement, 2.0 + RadarPhysics.ConfirmHoldGap + 1.0);
        Assert.Equal(0.0, track.HeldSeconds, 12);

        // ...and accumulates again from there (short gaps, under the hold window).
        track.Update(measurement, 3.6);
        track.Update(measurement, 3.7);
        Assert.Equal(0.2, track.HeldSeconds, 9);
    }

    [Fact]
    public void Held_Seconds_Survive_A_Short_Gap_Under_The_Hold_Window()
    {
        var track = new Track();
        var measurement = new Vec3(1_000, 0, 8_000);

        track.Update(measurement, 0.0);
        track.Update(measurement, 0.1);
        // A missed scan (a fix 0.3 s late) is under the hold window: the confirmation
        // carries over and keeps accumulating - it is a re-acquisition only past the gap.
        track.Update(measurement, 0.1 + 0.3);
        Assert.Equal(0.4, track.HeldSeconds, 9);
    }

    // --- The air path: quality grows with the held track, flickers with the scan ------

    /// <summary>
    /// An observer and a target with identical flight state (same model, speed, heading):
    /// the relative geometry - range, azimuth - is frozen for the whole run, so the only
    /// things that move the radar quality are the C7 terms themselves. The observer's
    /// radar range is halved (20 km) so the 10 km pair sits mid-ramp.
    /// </summary>
    private static (BattleSimulation sim, Aircraft observer, Aircraft target) FrozenPair()
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000),
            model: ConvModel(radarRange: 20_000), heading: 0);
        var target = NewAircraft(sim, Faction.Red, new Vec3(10_000, 0, 8_000), heading: 0);
        sim.Aircraft.Add(observer);
        sim.Aircraft.Add(target);
        return (sim, observer, target);
    }

    private static double RadarQuality(BattleSimulation sim, Aircraft observer, Aircraft target) =>
        observer.OwnContacts.Single(c => c.TargetId == target.Id && c.Source == SensorType.Radar).Quality;

    [Fact]
    public void A_Held_Radar_Track_Quality_Grows_With_The_Confirmation()
    {
        var (sim, observer, target) = FrozenPair();

        // Sample at two times exactly ScanPeriod apart x 10 - the scan ripple is at the
        // *same* phase at both samples, and the frozen geometry holds the range term, so
        // the only difference is the confirmation: ~4 s held vs ~44 s held.
        for (var i = 0; i < 40; i++) sim.Tick(0.1);
        var early = RadarQuality(sim, observer, target);

        for (var i = 0; i < 400; i++) sim.Tick(0.1);
        var late = RadarQuality(sim, observer, target);

        // The confirmation at ~4 s is ~1.14x, at ~44 s ~1.30x (saturated): a ~14% lift.
        // The frozen geometry and the matched scan phase leave the ripple as a common
        // factor, so the ratio is the confirmation ratio alone.
        Assert.True(late > early * 1.05,
            $"a 40 s older track should be clearly better (early {early:F4} vs late {late:F4})");
    }

    [Fact]
    public void The_Radar_Quality_Flickers_Over_One_Scan_Period()
    {
        var (sim, observer, target) = FrozenPair();

        // One full scan period of samples: the ripple must sweep its whole band inside
        // the window (whatever the start phase), so the spread is at least the ripple
        // depth times the base quality (~0.8 x 0.25 ~ 0.2), minus the slow confirmation
        // drift the window adds on top.
        var samples = new List<double>(40);
        for (var i = 0; i < 40; i++)
        {
            sim.Tick(0.1);
            samples.Add(RadarQuality(sim, observer, target));
        }

        var spread = samples.Max() - samples.Min();
        Assert.True(spread > 0.15,
            $"the quality should ripple with the scan (spread {spread:F4} over one period)");
    }

    // --- The ground path: the same terms ride the ground radar's quality ---------------

    [Fact]
    public void A_Ground_Radar_Quality_Flickers_With_Its_Scan()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 45_000,
            Height = 50,
        };
        sim.AddGroundUnit(radar);

        // The target flies east (heading π/2): its azimuth from the radar stays pinned at
        // π/2, so the ripple is purely the scan clock's; the range drifts only ~1.2 km
        // over the 4 s window (a ~1% base-quality change - far below the ripple band).
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(target);
        sim.RecordStartingAircraft(); // one-sided battle: Red fields no aircraft (L5 - it can never be wiped out)

        var samples = new List<double>(40);
        for (var i = 0; i < 40; i++)
        {
            sim.Tick(0.1);
            var contact = radar.Contacts.Single(c => c.TargetId == target.Id);
            samples.Add(contact.Quality);
        }

        var spread = samples.Max() - samples.Min();
        Assert.True(spread > 0.15,
            $"the ground radar's quality should ripple with its scan (spread {spread:F4} over one period)");
    }

    [Fact]
    public void A_Held_Ground_Track_Quality_Grows_With_The_Confirmation()
    {
        var sim = NewSim();
        var radar = new GroundRadar(sim.NextId())
        {
            Name = "EW Radar",
            Faction = Faction.Red,
            Position = new Vec3(0, 0, 0),
            Range = 200_000, // wide: the target stays in range for the whole run
            Height = 50,
        };
        sim.AddGroundUnit(radar);

        // The target flies straight away (east, radially): the azimuth stays pinned, the
        // range grows slowly, and the held time climbs - the confirmation lift (~14% over
        // the window) dominates the ~1% range-term drift.
        var target = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 0, 8_000), heading: Math.PI / 2);
        sim.Aircraft.Add(target);
        sim.RecordStartingAircraft(); // one-sided battle: Red fields no aircraft (L5 - it can never be wiped out)

        sim.Tick(0.1);
        sim.Tick(0.1);
        var early = radar.Contacts.Single(c => c.TargetId == target.Id).Quality;

        for (var i = 0; i < 38; i++) sim.Tick(0.1);
        var late = radar.Contacts.Single(c => c.TargetId == target.Id).Quality;

        Assert.True(late > early,
            $"a 4 s older ground track should be at least as good (early {early:F4} vs late {late:F4})");
    }
}