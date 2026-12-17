using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the intercept-solution law (<see cref="Pilot.InterceptPoint"/>) arithmetically, by
/// hand. The solution is built from honest contact estimates on two first-order stages (the
/// P1/P3 law class): a per-pilot low-pass on the target velocity (<see
/// cref="Tuning.Pilot.InterceptVelocityTau"/>) that seeds at zero on the first call / target
/// switch, and the P3 low-pass on the solution itself (<see
/// cref="Tuning.Pilot.InterceptTau"/>). The closing speed is the geometric range rate -
/// <c>dot(ownVel - targetVel, lineOfSight)</c>, floored at 100 m/s - not the old
/// own-speed + half-target-speed proxy, so a collision-course geometry yields a setpoint on
/// the nose. The pins: the first call is pure pursuit (zero velocity seed), the velocity
/// low-pass closes <c>dt/(τ_v+dt)</c>, the solution low-pass closes <c>dt/(τ_s+dt)</c>, the
/// geometric closing (and its 100 m/s floor), the target-switch reset, and dt-awareness.
/// The tick is the sim's 0.1 s cadence; the time constants are pinned by
/// <see cref="TuningRegistryTests"/>.
/// </summary>
public class PilotInterceptFilterTests
{
    private const double Dt = 0.1; // the sim's tick (s)

    // The fixture jet: 300 m/s east (heading π/2), at (20 000, 20 000, 8 000). The contact:
    // 10 km dead ahead in +X, flying west at 300 m/s (head-on) - the geometric closing is
    // 300 - (-300) = 600 m/s once the velocity filter has converged; after the first fix it
    // is the own-speed projection 300 m/s (the velocity filter's zero seed).
    private static (Pilot pilot, Contact contact) NewFilterPilot()
    {
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: Math.PI / 2);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        var contact = new Contact
        {
            TargetId = 7,
            EstimatedPosition = new Vec3(30_000, 20_000, 8_000),
            Range = 10_000,
            Quality = 0.9,
            Source = SensorType.Radar,
            EstimatedVelocity = new Vec3(-300, 0, 0),
        };
        return (pilot, contact);
    }

    private static Contact With(Contact c, Vec3? pos = null, Vec3? vel = null, int? id = null) => new()
    {
        TargetId = id ?? c.TargetId,
        EstimatedPosition = pos ?? c.EstimatedPosition,
        Range = c.Range,
        Quality = c.Quality,
        Source = c.Source,
        EstimatedVelocity = vel ?? c.EstimatedVelocity,
    };

    private static double Alpha(double tau, double dt) => dt / (tau + dt);

    [Fact]
    public void The_First_Call_Is_Pure_Pursuit_The_Velocity_Filter_Seeds_At_Zero()
    {
        var (pilot, contact) = NewFilterPilot();

        // First call: the velocity low-pass starts at zero (the freshly-acquired track
        // velocity is noise-dominated), so the solution is the target's estimated position
        // - pure pursuit - and the closing speed is the own-velocity projection on the
        // line of sight (300 m/s), not a lead. The old raw-lead seed is gone (it threw the
        // aim point tens of km off the nose on the first noisy fix).
        var point = pilot.InterceptPoint(contact, Dt);
        Assert.Equal(30_000.0, point.X, 9);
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
    public void The_Target_Velocity_Rides_Its_Own_LowPass()
    {
        var (pilot, contact) = NewFilterPilot();
        var seed = pilot.InterceptPoint(contact, Dt);

        // Second call, same contact: the target velocity estimate closes dt/(τ_v+dt) of
        // the reported velocity (0 -> -300 * α_v). The geometric closing is then
        // dot(ownVel - v_est, +X) = 300 + 300*α_v. The closing state was seeded at the
        // first call's geometric closing (300), so it closes α_s of the innovation, and
        // tGo reads the filtered closing. The raw solution is position + v_est * tGo; the
        // solution low-pass closes α_s of the innovation from the pure-pursuit seed.
        var alphaV = Alpha(Tuning.Pilot.InterceptVelocityTau, Dt);
        var alphaS = Alpha(Tuning.Pilot.InterceptTau, Dt);
        var vEst = new Vec3(-300.0 * alphaV, 0, 0);
        var closing = 300.0 + 300.0 * alphaV;
        var closingFiltered = 300.0 + alphaS * (closing - 300.0);
        var tGo = 10_000.0 / closingFiltered;
        var rawX = 30_000.0 + vEst.X * tGo;
        var point = pilot.InterceptPoint(contact, Dt);
        Assert.Equal(seed.X + alphaS * (rawX - seed.X), point.X, 9);
        Assert.Equal(20_000.0, point.Y, 9);
        Assert.True(point.X < 30_000.0); // the velocity filter is building a westward lead

        // The velocity low-pass is the second stage, not a re-seed: a much bigger jump in
        // the reported velocity moves the estimate by only α_v of the jump.
        var jumped = With(contact, vel: new Vec3(-1_500, 0, 0));
        var afterJump = pilot.InterceptPoint(jumped, Dt);
        Assert.True(afterJump.X < point.X); // still moving smoothly westward
        // The filtered estimate moves only α_v of the 1.5 km/s jump: the arithmetic is
        // the same two stages, not a re-seed (the raw lead would be -1500 * tGo ~ -50 km).
        var vEstAfter = vEst + alphaV * (new Vec3(-1_500, 0, 0) - vEst);
        var closingAfter = 300.0 - vEstAfter.X;
        var closingFilteredAfter = closingFiltered + alphaS * (closingAfter - closingFiltered);
        var tGoAfter = 10_000.0 / closingFilteredAfter;
        var rawXAfter = 30_000.0 + vEstAfter.X * tGoAfter;
        Assert.Equal(point.X + alphaS * (rawXAfter - point.X), afterJump.X, 9);
    }

    [Fact]
    public void The_Solution_LowPass_Closes_Dt_Over_Tau_Plus_Dt_Of_The_Innovation()
    {
        var (pilot, contact) = NewFilterPilot();

        // A stationary target (estimated velocity zero) keeps the velocity filter at zero,
        // so the raw solution is the estimated position itself: the P3 solution low-pass is
        // isolated. Seed, then step the position +100 m: the solution closes α_s of it.
        var still = With(contact, vel: Vec3.Zero);
        var seed = pilot.InterceptPoint(still, Dt);
        var moved = With(still, pos: new Vec3(30_100, 20_000, 8_000));
        var point = pilot.InterceptPoint(moved, Dt);

        var alphaS = Alpha(Tuning.Pilot.InterceptTau, Dt); // 2/17
        Assert.Equal(seed.X + alphaS * 100.0, point.X, 9);
        Assert.Equal(20_000.0, point.Y, 9);

        // A constant solution is held without drift: zero innovation, zero motion, 60 ticks.
        var (pilot2, contact2) = NewFilterPilot();
        var still2 = With(contact2, vel: Vec3.Zero);
        var heldSeed = pilot2.InterceptPoint(still2, Dt);
        for (var i = 0; i < 60; i++)
            pilot2.InterceptPoint(still2, Dt);
        Assert.Equal(heldSeed.X, pilot2.LastInterceptPoint!.Value.X, 9);
        Assert.Equal(heldSeed.Y, pilot2.LastInterceptPoint!.Value.Y, 9);
        Assert.Equal(heldSeed.Z, pilot2.LastInterceptPoint!.Value.Z, 9);
    }

    [Fact]
    public void The_Closing_Speed_Is_The_Geometric_Projection_And_Has_A_100_Floor()
    {
        // Own jet flies east at 300 m/s. The target sits 10 km due north (so the line of
        // sight is +Y) and flies south at 300 m/s - the closing projection on the line is
        // 300 * α_v (tiny), below the 100 m/s floor. The floor must bind: the seed closing
        // is 100, tGo = 10 000 / 100 = 100 s, and the raw lead rides the filtered velocity
        // by v_est * 100. Without the floor the 0.3 m/s closing would make tGo 33 km.
        var sim = NewSim();
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), heading: Math.PI / 2);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        var contact = new Contact
        {
            TargetId = 7,
            EstimatedPosition = new Vec3(20_000, 30_000, 8_000),
            Range = 10_000,
            Quality = 0.9,
            Source = SensorType.Radar,
            EstimatedVelocity = new Vec3(0, -300, 0),
        };
        var seed = pilot.InterceptPoint(contact, Dt);
        // First call: geometric closing dot((300,0,0), (0,1,0)) = 0 -> floored to 100; the
        // zero-seeded velocity makes the solution the target position itself.
        Assert.Equal(20_000.0, seed.X, 9);
        Assert.Equal(30_000.0, seed.Y, 9);

        var alphaV = Alpha(Tuning.Pilot.InterceptVelocityTau, Dt);
        var alphaS = Alpha(Tuning.Pilot.InterceptTau, Dt);
        var vEst = new Vec3(0, -300.0 * alphaV, 0);
        // dot(ownVel - v_est, +Y) = 300*α_v < 100 -> still floored; so the closing state
        // holds its seed of 100 and tGo is 100 s.
        var tGo = 10_000.0 / 100.0;
        var rawY = 30_000.0 + vEst.Y * tGo;
        var point = pilot.InterceptPoint(contact, Dt);
        Assert.Equal(20_000.0, point.X, 9);
        Assert.Equal(seed.Y + alphaS * (rawY - seed.Y), point.Y, 9);
    }

    [Fact]
    public void A_Target_Switch_ReSeeds_The_Pure_Pursuit_Solution()
    {
        var (pilot, contact) = NewFilterPilot();

        // Build a hold on target 7 (the filter's memory belongs to it)...
        pilot.InterceptPoint(contact, Dt);
        pilot.InterceptPoint(contact, Dt);

        // ...then switch to a new target: the first call on the new track seeds at zero
        // velocity - pure pursuit at the new estimated position, no dragged lead from the
        // old target (a target switch is a decision, not a twitch).
        var other = new Contact
        {
            TargetId = 8,
            EstimatedPosition = new Vec3(40_000, 20_000, 8_000),
            Range = 20_000,
            Quality = 0.9,
            Source = SensorType.Radar,
            EstimatedVelocity = new Vec3(-300, 0, 0),
        };
        var point = pilot.InterceptPoint(other, Dt);
        Assert.Equal(40_000.0, point.X, 9);
        Assert.Equal(20_000.0, point.Y, 9);
        Assert.Equal(8_000.0, point.Z, 9);

        // The memory is the new target's now: stepping the new track low-passes from the
        // seed with the velocity filter starting at zero for this track (not carrying the
        // old target's estimate).
        var alphaV = Alpha(Tuning.Pilot.InterceptVelocityTau, Dt);
        var alphaS = Alpha(Tuning.Pilot.InterceptTau, Dt);
        var vEst = new Vec3(-300.0 * alphaV, 0, 0);
        var closing = 300.0 + 300.0 * alphaV;
        // First-call seed closing for the new target: own projection 300 m/s (zero target
        // velocity seed) -> the closing low-pass closes α_s of the innovation.
        var closingFiltered = 300.0 + alphaS * (closing - 300.0);
        var tGo = 20_000.0 / closingFiltered;
        var rawX = 40_000.0 + vEst.X * tGo;
        Assert.Equal(40_000.0 + alphaS * (rawX - 40_000.0), pilot.InterceptPoint(other, Dt).X, 9);
    }

    [Fact]
    public void The_Law_Is_DtAware_A_Bigger_Step_Closes_Proportionally_More()
    {
        var (pilot, contact) = NewFilterPilot();

        // The same innovation at a 0.2 s step: both stages close dt/(τ+dt) of their
        // innovation - the time constants are in seconds, not per-step, so the filter
        // converges at the same rate whatever the cadence (the P1 law's property).
        var seed = pilot.InterceptPoint(contact, Dt);
        const double dt = 0.2;
        var alphaV = Alpha(Tuning.Pilot.InterceptVelocityTau, dt);
        var alphaS = Alpha(Tuning.Pilot.InterceptTau, dt);
        var vEst = new Vec3(-300.0 * alphaV, 0, 0);
        var closing = 300.0 + 300.0 * alphaV;
        var closingFiltered = 300.0 + alphaS * (closing - 300.0);
        var tGo = 10_000.0 / closingFiltered;
        var rawX = 30_000.0 + vEst.X * tGo;
        Assert.Equal(seed.X + alphaS * (rawX - seed.X), pilot.InterceptPoint(contact, dt).X, 9);
    }
}
