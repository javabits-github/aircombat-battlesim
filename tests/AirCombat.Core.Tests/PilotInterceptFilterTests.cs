using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the P3 setpoint-stabilization law (the intercept solution's per-pilot
/// first-order low-pass, <see cref="Pilot.InterceptPoint"/>) arithmetically, by hand -
/// the same law class as the P1 track filter (<see cref="TrackFilterTests"/>), one layer
/// up: each step closes <c>dt/(τ+dt)</c> of the innovation, so the convergence is
/// cadence-independent. The pins: the first call and every target switch seed the raw
/// solution (a target switch is a decision, not a twitch), a constant solution is held
/// without drift (the pure first-order property), the two-step low-pass arithmetic, the
/// closing speed's own low-pass (its noise rides tGo - the lead offset is velocity * tGo,
/// tens of seconds at BVR), and the dt-awareness. The behavioral
/// consequence rides the twitch meter's setpoint-jitter ceiling and the golden; these are
/// the direct arithmetic pins. The tick is the sim's 0.1 s cadence; τ is
/// <see cref="Tuning.Pilot.InterceptTau"/> (0.75 s, pinned by
/// <see cref="TuningRegistryTests"/>).
/// </summary>
public class PilotInterceptFilterTests
{
    private const double Dt = 0.1; // the sim's tick (s)

    // The fixture jet: 300 m/s (NewAircraft's default), at (20 000, 20 000, 8 000).
    // The contact: 1 000 m dead ahead in X, flying 300 m/s in X - the raw solution is
    // closing = max(100, 300 + 300*0.5) = 450 m/s, tGo = 1000/450 s, and the point is
    // (21 000 + 300*1000/450, 20 000, 8 000) = (21 666.67, 20 000, 8 000).
    private static (Pilot pilot, Contact contact) NewFilterPilot()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000));
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        var contact = new Contact
        {
            TargetId = 7,
            EstimatedPosition = new Vec3(21_000, 20_000, 8_000),
            Range = 1_000,
            Quality = 0.9,
            Source = SensorType.Radar,
            EstimatedVelocity = new Vec3(300, 0, 0),
        };
        return (pilot, contact);
    }

    private static Contact Moved(Contact c, double dx) => new()
    {
        TargetId = c.TargetId,
        EstimatedPosition = new Vec3(c.EstimatedPosition.X + dx, c.EstimatedPosition.Y, c.EstimatedPosition.Z),
        Range = c.Range,
        Quality = c.Quality,
        Source = c.Source,
        EstimatedVelocity = c.EstimatedVelocity,
    };

    [Fact]
    public void The_First_Call_Sees_The_Raw_Solution()
    {
        var (pilot, contact) = NewFilterPilot();

        // No memory yet: the first call is the raw lead arithmetic - no low-pass transient
        // on tick one (the first-fix branch, the Track precedent).
        var point = pilot.InterceptPoint(contact, Dt);

        // closing = 300 + 300*0.5 = 450; tGo = 1000/450; x = 21 000 + 300*(1000/450).
        Assert.Equal(21_000.0 + 300.0 * (1_000.0 / 450.0), point.X, 9);
        Assert.Equal(20_000.0, point.Y, 9);
        Assert.Equal(8_000.0, point.Z, 9);

        // The meter's read surface: the computed setpoint is observable, stamped with the
        // tick it was computed on (0 here - UpdateBody has not run; the battle stamps it).
        var observed = pilot.LastInterceptPoint!.Value;
        Assert.Equal(point.X, observed.X, 9);
        Assert.Equal(point.Y, observed.Y, 9);
        Assert.Equal(point.Z, observed.Z, 9);
        Assert.Equal(0, pilot.LastInterceptTick);
    }

    [Fact]
    public void A_Constant_Solution_Is_Held_Without_Drift()
    {
        var (pilot, contact) = NewFilterPilot();

        // The pure first-order property (no integral term): a constant raw solution has
        // zero innovation, so the filter holds its seed exactly - 60 ticks of it do not
        // move the setpoint a micrometer. (A controller with memory that accumulated
        // would drift; this law is clean.)
        var seed = pilot.InterceptPoint(contact, Dt);
        for (var i = 0; i < 60; i++)
            pilot.InterceptPoint(contact, Dt);

        Assert.Equal(seed.X, pilot.LastInterceptPoint!.Value.X, 9);
        Assert.Equal(seed.Y, pilot.LastInterceptPoint!.Value.Y, 9);
        Assert.Equal(seed.Z, pilot.LastInterceptPoint!.Value.Z, 9);
    }

    [Fact]
    public void The_LowPass_Closes_Dt_Over_Tau_Plus_Dt_Of_The_Innovation()
    {
        var (pilot, contact) = NewFilterPilot();

        // Seed, then the target steps +100 m in X: the filter closes
        // alpha = 0.1/(0.75+0.1) = 2/17 of the innovation - the raw point moves by
        // 100 + 300*(1100/450 - 1000/450) = 166.67 m, the filtered point by 2/17 of it.
        var seed = pilot.InterceptPoint(contact, Dt);
        var moved = Moved(contact, 100.0);
        var rawX = 21_100.0 + 300.0 * (1_100.0 / 450.0); // the unfiltered solution's X
        var point = pilot.InterceptPoint(moved, Dt);

        var alpha = Dt / (Tuning.Pilot.InterceptTau + Dt); // 2/17
        Assert.Equal(seed.X + alpha * (rawX - seed.X), point.X, 9);
        // And the trail: the filtered point sits 15/17 of the way back from the raw.
        Assert.True(point.X < rawX);
        Assert.True(point.X > seed.X);
    }

    [Fact]
    public void The_Closing_Speed_Rides_Its_Own_LowPass()
    {
        var (pilot, contact) = NewFilterPilot();

        // Seed at 300 m/s target speed (closing 450), then the velocity estimate jumps to
        // 600 m/s (raw closing 600): the filtered closing closes 2/17 of the way -
        // 450 + (2/17)*150 = 467.65 - and tGo reads the filtered value (1000/467.65),
        // not the raw one (1000/600). The closing's noise rides tGo: the lead offset is
        // velocity * tGo, and at BVR tGo is tens of seconds.
        var seed = pilot.InterceptPoint(contact, Dt);
        var fast = new Contact
        {
            TargetId = contact.TargetId,
            EstimatedPosition = contact.EstimatedPosition,
            Range = contact.Range,
            Quality = contact.Quality,
            Source = contact.Source,
            EstimatedVelocity = new Vec3(600, 0, 0),
        };
        var point = pilot.InterceptPoint(fast, Dt);

        var alpha = Dt / (Tuning.Pilot.InterceptTau + Dt); // 2/17
        var filteredClosing = 450.0 + alpha * (600.0 - 450.0); // 467.647...
        var tGo = 1_000.0 / filteredClosing;
        var rawX = 21_000.0 + 600.0 * tGo;
        Assert.Equal(seed.X + alpha * (rawX - seed.X), point.X, 9);

        // The contrast: without the closing low-pass, tGo would read 1000/600 and the raw
        // point would sit at 22 000 - the filter keeps the point off that jump.
        Assert.True(point.X < 21_000.0 + 600.0 * (1_000.0 / 600.0));
    }

    [Fact]
    public void A_Target_Switch_ReSeeds_The_Raw_Solution()
    {
        var (pilot, contact) = NewFilterPilot();

        // Build a hold on target 7 (the filter's memory belongs to it)...
        pilot.InterceptPoint(contact, Dt);
        var held = pilot.InterceptPoint(Moved(contact, 100.0), Dt);

        // ...then switch to a new target: the first call on the new track seeds its raw
        // solution - the pilot does not drag across a geometry change it chose (a target
        // switch is a decision, not a twitch - the meter's own rule).
        var other = new Contact
        {
            TargetId = 8,
            EstimatedPosition = new Vec3(30_000, 20_000, 8_000),
            Range = 10_000,
            Quality = 0.9,
            Source = SensorType.Radar,
            EstimatedVelocity = new Vec3(-300, 0, 0),
        };
        var point = pilot.InterceptPoint(other, Dt);

        // closing = max(100, 300 + 300*0.5) = 450; tGo = 10 000/450; x = 30 000 - 300*(10 000/450).
        Assert.Equal(30_000.0 - 300.0 * (10_000.0 / 450.0), point.X, 9);

        // The memory is the new target's now: stepping the new track low-passes from the
        // seed (the old target's held value plays no part).
        var otherMoved = new Contact
        {
            TargetId = 8,
            EstimatedPosition = new Vec3(other.EstimatedPosition.X + 50, 20_000, 8_000),
            Range = other.Range,
            Quality = other.Quality,
            Source = other.Source,
            EstimatedVelocity = other.EstimatedVelocity,
        };
        var seedX = point.X;
        var alpha = Dt / (Tuning.Pilot.InterceptTau + Dt);
        var rawX = 30_050.0 - 300.0 * (10_050.0 / 450.0);
        Assert.Equal(seedX + alpha * (rawX - seedX), pilot.InterceptPoint(otherMoved, Dt).X, 9);
        Assert.NotEqual(held.X, point.X); // the switch moved the setpoint (the decision)
    }

    [Fact]
    public void The_Law_Is_DtAware_A_Bigger_Step_Closes_Proportionally_More()
    {
        var (pilot, contact) = NewFilterPilot();
        pilot.InterceptPoint(contact, Dt); // seed at the 0.1 s cadence

        // The same innovation at a 0.2 s step: alpha = 0.2/(0.75+0.2) = 4/19 - the time
        // constants are in seconds, not per-step, so the filter converges at the same
        // rate whatever the cadence (the P1 law's property, the reason it is the law).
        var moved = Moved(contact, 100.0);
        var seed = pilot.LastInterceptPoint!.Value;
        var rawX = 21_100.0 + 300.0 * (1_100.0 / 450.0);
        var alpha = 0.2 / (Tuning.Pilot.InterceptTau + 0.2); // 4/19
        Assert.Equal(seed.X + alpha * (rawX - seed.X), pilot.InterceptPoint(moved, 0.2).X, 9);
    }
}