using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// The shared geometry predicates (F1): the seeker gimbal cone test - the single policy
/// source both the live fly-out (<see cref="MissileGuidance"/>) and the gate's two-body
/// prediction (<see cref="MissileIntercept"/>) ask, so the two can never disagree on the
/// geometry that decides seeker lock (the B1 lesson).
/// </summary>
public class WeaponsGeometryTests
{
    // --- SeekerInGimbal ---------------------------------------------------------------

    [Fact]
    public void SeekerInGimbal_Target_Inside_The_Cone_Is_Tracked()
    {
        // The target dead ahead (0 rad off the missile's axis) and comfortably inside a
        // realistic ~20° field of regard.
        var axis = new Vec3(0, 1, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(0, 2_000, 0), 0.35));
        // 0.3 rad (~17°) off-axis: still inside the 0.35 rad cone.
        var offAxis = new Vec3(Math.Sin(0.3), Math.Cos(0.3), 0) * 2_000;
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, offAxis, 0.35));
    }

    [Fact]
    public void SeekerInGimbal_Target_Outside_The_Cone_Is_Blind()
    {
        // The target 90° abeam - far outside any seeker's field of regard: the hard break
        // / overshoot geometry the gimbal exists for.
        var axis = new Vec3(0, 1, 0);
        Assert.False(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(2_000, 0, 0), 0.35));
        // Behind the missile (the overshoot geometry): also blind.
        Assert.False(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(0, -2_000, 0), 0.35));
    }

    [Fact]
    public void SeekerInGimbal_Zero_Limit_Is_Unlimited()
    {
        // The documented unlimited sentinel (the loader's zero convention): even a target
        // dead abeam or behind tracks - the legacy behavior, and what the bomb file (no
        // seeker at all) and the synthetic test types rely on.
        var axis = new Vec3(0, 1, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(2_000, 0, 0), 0));
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, new Vec3(0, -2_000, 0), 0));
    }

    [Fact]
    public void SeekerInGimbal_Degenerate_Vectors_Impose_No_Constraint()
    {
        // A stalled missile (zero velocity) or a coincident position (zero range) has no
        // defined axis/LOS: the test must not produce NaN or a spurious blind verdict -
        // it imposes no constraint (the guidance falls through to the other gates).
        var axis = new Vec3(0, 1, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(Vec3.Zero, new Vec3(2_000, 0, 0), 0.35));
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, Vec3.Zero, 0.35));
    }

    [Fact]
    public void SeekerInGimbal_Is_Scale_Invariant()
    {
        // The test normalizes both inputs: the raw (non-unit) velocity and range vectors
        // the callers hold give the same verdict as their normalized forms.
        var axis = new Vec3(0, 850, 0);
        var inside = new Vec3(Math.Sin(0.3), Math.Cos(0.3), 0) * 2_000;
        var outside = new Vec3(2_000, 0, 0);
        Assert.True(WeaponsGeometry.SeekerInGimbal(axis, inside, 0.35));
        Assert.False(WeaponsGeometry.SeekerInGimbal(axis, outside, 0.35));
    }

    // --- Primitive distance regressions -------------------------------------------

    [Fact]
    public void PointToSegment_Does_Not_Treat_A_Short_Segment_As_Degenerate()
    {
        // The point is exactly the short segment's endpoint. The old 1e-9 denominator
        // floor pulled the projection back toward the start and reported 9e-6 m.
        var a = Vec3.Zero;
        var b = new Vec3(1e-5, 0, 0);
        Assert.Equal(0.0, WeaponsGeometry.PointToSegment(b, a, b), 9);
    }

    [Fact]
    public void SegmentToSegment_Finds_A_Tiny_Collinear_Overlap()
    {
        // Both segments are shorter than the old epsilon, but they overlap at 1e-5 m.
        var distance = WeaponsGeometry.SegmentToSegment(
            Vec3.Zero, new Vec3(1e-5, 0, 0),
            new Vec3(5e-6, 0, 0), new Vec3(1.5e-5, 0, 0));
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SegmentToSegment_Finds_A_Near_Parallel_Interior_Crossing()
    {
        // The directions differ by only 1e-6 rad, so the old denominator test treated
        // this as parallel. The exact closest pair is at s=t=0.5, not at an endpoint.
        var distance = WeaponsGeometry.SegmentToSegment(
            Vec3.Zero, new Vec3(1, 0, 0),
            new Vec3(0, -0.5e-6, 0), new Vec3(1, 0.5e-6, 0));
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SegmentToRectangle_Detects_A_Crossing_With_A_Tiny_Normal_Component()
    {
        // A nearly face-parallel segment crosses the filled rectangle at its midpoint.
        // The old parallel branch returned the 1e-10 m normal offset instead of zero.
        const double delta = 1e-10;
        var rectangle = new WeaponsGeometry.Rectangle(
            new Vec3(0, 0, 1), new Vec3(0, 1, 0), new Vec3(1, 0, 0), new Vec3(0, 0, 1), 5, 3);
        var distance = WeaponsGeometry.SegmentToRectangle(
            new Vec3(-4, 0, 1 + delta), new Vec3(4, 0, 1 - delta), rectangle);
        Assert.Equal(0.0, distance, 9);
    }

    // --- Oriented aircraft terminal geometry -------------------------------------

    private static Aircraft DimensionalTarget(Vec3 pos, double heading = 0, double wingspan = 6, double height = 2)
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, pos,
            model: ConvModel(length: 10, wingspan: wingspan, height: height), heading: heading);
        target.PrevPos = pos;
        return target;
    }

    [Fact]
    public void PointToAircraft_Uses_The_Oriented_Airframe_Envelope()
    {
        var target = DimensionalTarget(new Vec3(0, 0, 8_000));
        // The box is 10 m long (nose along +Y), 6 m wide (X), and 2 m high.
        Assert.Equal(1.0, WeaponsGeometry.PointToAircraft(new Vec3(0, 6, 8_000), target), 9);
        Assert.Equal(1.0, WeaponsGeometry.PointToAircraft(new Vec3(4, 0, 8_000), target), 9);
        Assert.Equal(1.0, WeaponsGeometry.PointToAircraft(new Vec3(0, 0, 8_002), target), 9);
        Assert.Equal(0.0, WeaponsGeometry.PointToAircraft(new Vec3(0, 0, 8_000), target), 9);
    }

    [Fact]
    public void PointToAircraft_Rotates_The_Envelope_With_Heading_And_Roll()
    {
        var east = DimensionalTarget(new Vec3(0, 0, 8_000), heading: Math.PI / 2);
        Assert.Equal(1.0, WeaponsGeometry.PointToAircraft(new Vec3(6, 0, 8_000), east), 9);
        Assert.Equal(1.0, WeaponsGeometry.PointToAircraft(new Vec3(0, 4, 8_000), east), 9);

        var rolled = DimensionalTarget(new Vec3(0, 0, 8_000));
        rolled.Bank = Math.PI / 2;
        // At +90 degrees the wing axis points down and the body-up axis points east.
        Assert.Equal(0.0, WeaponsGeometry.PointToAircraft(new Vec3(0, 0, 8_002), rolled), 9);
        Assert.Equal(1.0, WeaponsGeometry.PointToAircraft(new Vec3(2, 0, 8_000), rolled), 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Detects_A_Crossing_Through_The_Fuselage()
    {
        var target = DimensionalTarget(new Vec3(0, 0, 8_000));
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(0, -10, 8_000), new Vec3(0, 10, 8_000), target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Covers_An_Interior_Face_Approach()
    {
        var target = DimensionalTarget(new Vec3(0, 0, 8_000));
        // The segment is parallel to the top face. Its projection enters that face only
        // in the middle; the closest pair is interior-to-face, one metre above the box.
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(-4, 6, 8_002), new Vec3(4, -6, 8_002), target);
        Assert.Equal(1.0, distance, 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Covers_An_Interior_Face_Whose_Endpoints_Miss_The_Shadow()
    {
        // The segment runs parallel to the nose face, 2 m ahead of it, but its endpoints
        // sit outside the face's wingspan/height shadow - only its middle passes over the
        // face. The closest pair is interior-to-face at exactly the face offset; the
        // endpoint (sqrt(8)) and edge (sqrt(5)) terms alone overshoot it.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 0),
            model: ConvModel(length: 10, wingspan: 2, height: 2), heading: 0);

        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(0, 7, -3), new Vec3(0, 7, 3), target);

        Assert.Equal(2.0, distance, 9);
    }

    [Fact]
    public void Cutoff_Is_A_Certified_Rejection_Not_A_Substitute_Distance()
    {
        var target = DimensionalTarget(Vec3.Zero);
        // The fixed-pose segment passes through the envelope, so even a tiny positive
        // cutoff must return the actual zero rather than the cutoff or a sentinel.
        var crossing = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(0, -10, 0), new Vec3(0, 10, 0), target, cutoff: 0.001);
        Assert.Equal(0.0, crossing, 9);

        // One metre above the top face is exactly the cutoff: the strict fuze has no
        // distance below it, so the query may reject it. A slightly larger cutoff keeps
        // the actual one-metre measurement available to the caller.
        var above = new Vec3(0, 0, 2);
        Assert.True(double.IsPositiveInfinity(WeaponsGeometry.SweptDistanceToAircraft(
            above, above, target, cutoff: 1.0)));
        Assert.Equal(1.0, WeaponsGeometry.SweptDistanceToAircraft(
            above, above, target, cutoff: 1.001), 9);
    }

    [Fact]
    public void Cutoff_Does_Not_Hide_An_Unsampled_Rotating_Crossing()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000),
            model: ConvModel(length: 10, wingspan: 1, height: 1), heading: Math.PI / 2);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevStateValid = true;

        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(3.2, 3.2, 7_999), new Vec3(3.2, 3.2, 8_001), target, cutoff: 0.001);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Does_Not_Miss_An_Unsampled_Rotating_Crossing()
    {
        // A thin 10 x 1 x 1 m envelope turns from north to east. At the unsampled
        // 45-degree attitude the missile's vertical segment passes through (3.2, 3.2, 0)
        // in the target frame. Every sampled attitude is too far from that alignment:
        // the path stays outside each sampled box, so a sampled-only minimum is positive.
        // Synchronized refinement must nevertheless find the crossing between samples.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000),
            model: ConvModel(length: 10, wingspan: 1, height: 1), heading: Math.PI / 2);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevStateValid = true;

        var sampledMinimum = double.PositiveInfinity;
        for (var i = 0; i <= 5; i++)
        {
            var sample = DimensionalTarget(target.Pos, heading: Math.PI / 2 * i / 5.0,
                wingspan: 1, height: 1);
            sampledMinimum = Math.Min(sampledMinimum,
                WeaponsGeometry.PointToAircraft(new Vec3(3.2, 3.2, 8_000), sample));
        }
        Assert.True(sampledMinimum > 0.1, "The sampled poses must miss the crossing point.");

        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(3.2, 3.2, 7_999), new Vec3(3.2, 3.2, 8_001), target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Refines_A_Narrow_Crossing_Between_Samples()
    {
        // The crossing is at 0.9 of the tick. The production grid has at most seven
        // intervals; this deliberately denser 16-sample grid also misses the crossing.
        // The thin envelope and corner point make every sampled pose miss, so only
        // synchronized interval refinement finds the actual intersection.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000),
            model: ConvModel(length: 20, wingspan: 0.2, height: 0.2), heading: 1.0);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;

        const double crossingHeading = 0.9;
        var nose = new Vec3(Math.Sin(crossingHeading), Math.Cos(crossingHeading), 0);
        var right = new Vec3(Math.Cos(crossingHeading), -Math.Sin(crossingHeading), 0);
        var point = target.Pos + nose * 9.5 + right * 0.09 + new Vec3(0, 0, 0.09);
        var sampledMinimum = double.PositiveInfinity;
        for (var i = 0; i <= 16; i++)
        {
            target.Heading = i / 16.0;
            sampledMinimum = Math.Min(sampledMinimum, WeaponsGeometry.PointToAircraft(point, target));
        }
        target.Heading = 1.0;
        Assert.True(sampledMinimum > 0.1, "The initial sample grid must miss this crossing.");

        var distance = WeaponsGeometry.SweptDistanceToAircraft(point, point, target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Does_Not_Ignore_A_Tiny_Rotation()
    {
        // The missile crosses the current box at its rotated corner. The old fixed-
        // orientation shortcut used the previous box for a 1e-9 rad heading change.
        var target = DimensionalTarget(Vec3.Zero, heading: 1e-9);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;

        const double h = 1e-9;
        var corner = new Vec3(
            5 * Math.Sin(h) + 3 * Math.Cos(h),
            5 * Math.Cos(h) - 3 * Math.Sin(h),
            0);
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            corner + new Vec3(0, 0, -1), corner + new Vec3(0, 0, 1), target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SweptIntervalCount_Is_Capped_At_Seven_Intervals()
    {
        var target = DimensionalTarget(new Vec3(100, 0, 8_000), heading: Math.PI);
        target.PrevPos = new Vec3(-100, 0, 8_000);
        target.PrevHeading = 0;
        target.PrevStateValid = true;

        Assert.Equal(7, WeaponsGeometry.SweptIntervalCount(
            target, target.PrevPos, target.PrevHeading, target.PrevPitch, target.PrevRoll));
    }

    [Fact]
    public void SweptDistanceToAircraft_Without_A_Valid_Previous_State_Uses_The_Current_Pose()
    {
        var target = DimensionalTarget(new Vec3(0, 0, 8_000));
        target.PrevStateValid = false;
        target.PrevPos = Vec3.Zero; // a directly constructed aircraft must not sweep from the origin
        target.PrevHeading = Math.PI; // stale attitude must not rotate the current envelope either
        target.PrevPitch = 0.5;
        target.PrevRoll = 0.25;
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(0, -10, 8_000), new Vec3(0, 10, 8_000), target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void Real_Flight_Step_Supplies_The_Previous_Airframe_Pose()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000),
            model: ConvModel(length: 10, wingspan: 6, height: 2));
        // Explicitly initialize every previous-state field; the real step must replace
        // the stale values with the complete pre-step pose.
        target.PrevPos = new Vec3(1, 2, 3);
        target.PrevHeading = 1;
        target.PrevPitch = 0.5;
        target.PrevRoll = 0.25;
        target.PrevStateValid = false;
        var oldPos = target.Pos;
        var oldHeading = target.Heading;
        var oldPitch = target.Pitch;
        var oldRoll = target.Roll;

        FlightModel.Step(target, turnCommand: 0, climbCommand: 0, rollCommand: 0,
            0.1, Weather.Clear(), 0);

        Assert.True(target.PrevStateValid);
        Assert.Equal(oldPos, target.PrevPos);
        Assert.Equal(oldHeading, target.PrevHeading, 9);
        Assert.Equal(oldPitch, target.PrevPitch, 9);
        Assert.Equal(oldRoll, target.PrevRoll, 9);

        // The target moves 30 m north. A vertical missile path at the midpoint of that
        // swept center path crosses the envelope; a current-pose-only fallback would not.
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(0, 15, 7_999), new Vec3(0, 15, 8_001), target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void Landed_Aircraft_Uses_The_Current_Pose_After_A_Real_Step()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(20, 20, 8_000),
            model: ConvModel(length: 10, wingspan: 6, height: 2));
        target.Landed = true;
        target.PrevPos = new Vec3(1, 2, 3);
        target.PrevHeading = 1;
        target.PrevPitch = 0.5;
        target.PrevRoll = 0.25;
        target.PrevStateValid = true;

        FlightModel.Step(target, turnCommand: 0, climbCommand: 0, rollCommand: 0,
            0.1, Weather.Clear(), 0);

        Assert.False(target.PrevStateValid);
        Assert.Equal(target.Pos, target.PrevPos);
        Assert.Equal(target.Heading, target.PrevHeading, 9);
        Assert.Equal(target.Pitch, target.PrevPitch, 9);
        Assert.Equal(target.Roll, target.PrevRoll, 9);
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(20, 20, 7_999), new Vec3(20, 20, 8_001), target);
        Assert.Equal(0.0, distance, 9);
    }

    [Fact]
    public void SweptDistanceToAircraft_Does_Not_Reuse_Asynchronous_Legacy_Endpoints()
    {
        // The target's final center (5, 0) lies on the missile's geometric segment, but
        // at a different time: the missile is at (10, 0) when the target reaches (5, 0).
        // The legacy endpoint approximation therefore reports a false zero even though
        // the synchronized paths never meet. The oriented surface is 3.130495 m away.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(5, 0, 0),
            model: ConvModel(length: 2, wingspan: 2, height: 2));
        target.PrevPos = new Vec3(0, 10, 0);
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;

        var missilePrev = new Vec3(0, 0, 0);
        var missilePos = new Vec3(10, 0, 0);
        var legacy = Math.Min(
            Math.Min(WeaponsGeometry.PointToSegment(target.PrevPos, missilePrev, missilePos),
                WeaponsGeometry.PointToSegment(target.Pos, missilePrev, missilePos)),
            Math.Min(WeaponsGeometry.PointToSegment(missilePrev, target.PrevPos, target.Pos),
                WeaponsGeometry.PointToSegment(missilePos, target.PrevPos, target.Pos)));
        Assert.Equal(0.0, legacy, 9);

        var distance = WeaponsGeometry.SweptDistanceToAircraft(missilePrev, missilePos, target);
        Assert.Equal(3.1304951685, distance, 6);
    }

    /// <summary>
    /// The legacy four-endpoint approximation - the asynchronous false-crossing source the
    /// synchronized geometry replaced. Kept here so the same-shot regressions can show the
    /// value the old code would have reported on the same captured states.
    /// </summary>
    private static double LegacyEndpointMinimum(Vec3 missilePrev, Vec3 missilePos, Aircraft target) =>
        Math.Min(
            Math.Min(WeaponsGeometry.PointToSegment(target.PrevPos, missilePrev, missilePos),
                WeaponsGeometry.PointToSegment(target.Pos, missilePrev, missilePos)),
            Math.Min(WeaponsGeometry.PointToSegment(missilePrev, target.PrevPos, target.Pos),
                WeaponsGeometry.PointToSegment(missilePos, target.PrevPos, target.Pos)));

    [Fact]
    public void Same_Shot_Air_AIM120D_T340_Uses_The_Synchronized_Surface_Distance()
    {
        // Same-shot regression from canonical F16vMig29 seed 11: at t=340.5 the AIM-120D
        // (launcher 10, target 13) passes 49.04 m from the MiG-29's swept surface, while
        // the legacy endpoint approximation reports a false 13.73 m crossing - inside the
        // 25 m proximity fuze, where it would have detonated. The captured states below
        // are the exact pre/post-tick poses the battle measured (full-precision snapshot);
        // Speed is pinned to 1 only so the derived Pitch reproduces the captured value.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red,
            new Vec3(197150.97232432268, 205867.3281556554, 8724.751954911493),
            model: ConvModel(length: 17.37, wingspan: 11.36, height: 4.73),
            heading: -0.8322778349897396);
        target.Bank = 0.9483635486005046;
        target.RollAttitude = 3.2241867372567355E-08;
        target.Speed = 1;
        target.ClimbRate = Math.Tan(-0.016561207754814997);
        target.PrevPos = new Vec3(197192.5759292787, 205829.4532109052, 8725.683800704852);
        target.PrevHeading = -0.834707754712005;
        target.PrevPitch = -3.859777694402827E-05;
        target.PrevRoll = 1.4483635860602102;
        target.PrevStateValid = true;

        var missilePrev = new Vec3(197158.74664039997, 205876.44181616348, 8731.456439957476);
        var missilePos = new Vec3(197167.26473177175, 205987.9526104208, 8740.468038073574);

        var distance = WeaponsGeometry.SweptDistanceToAircraft(missilePrev, missilePos, target);
        Assert.Equal(49.04036306672447, distance, 9);

        var legacy = LegacyEndpointMinimum(missilePrev, missilePos, target);
        Assert.Equal(13.72766979708561, legacy, 9);
        // The behavioral consequence: the synchronized surface stays outside the 25 m
        // proximity fuze, while the legacy approximation would fire a false crossing.
        Assert.True(distance > 25.0);
        Assert.True(legacy < 25.0);
    }

    [Fact]
    public void Same_Shot_Naval_SAM_T336_Uses_The_Synchronized_Surface_Distance()
    {
        // Same-shot regression from canonical Fa18FvSurfaceGroup seed 1000: at t=336.7 a
        // ship SAM (launcher 10, target 5) passes 54.22 m from the F/A-18F's swept surface,
        // while the legacy endpoint approximation reports a false 12.90 m crossing - inside
        // the 30 m proximity fuze. Under the legacy geometry such false crossings were the
        // source of the seed's Blue losses; the synchronized geometry lets the SAM expire
        // instead. (The old t=354.1 "divergent" naval measurement was an artifact of the
        // legacy-only trajectory - after missile 30 detonated at 336.7 the shared RNG
        // stream shifted - and does not exist on the synchronized trajectory, where the
        // nearest SAM at 354.1 is 14.4 km away.)
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Blue,
            new Vec3(203819.37931631395, 204576.6409177689, 8933.621374133842),
            model: ConvModel(length: 18.3, wingspan: 11.4, height: 4.9),
            heading: -0.17400327851677252);
        target.Bank = -0.9466518092714546;
        target.RollAttitude = 0;
        target.Speed = 1;
        target.ClimbRate = Math.Tan(-0.04002335716218942);
        target.PrevPos = new Vec3(203830.22937487887, 204514.91602344083, 8936.131028392587);
        target.PrevHeading = -0.17183131147694508;
        target.PrevPitch = -0.02963702851092295;
        target.PrevRoll = -1.4466518092714546;
        target.PrevStateValid = true;

        var missilePrev = new Vec3(203837.977579104, 204585.7226400724, 8926.168564149903);
        var missilePos = new Vec3(203727.93349277857, 204610.18751305825, 8978.679302432514);

        var distance = WeaponsGeometry.SweptDistanceToAircraft(missilePrev, missilePos, target);
        Assert.Equal(54.217652858589844, distance, 9);

        var legacy = LegacyEndpointMinimum(missilePrev, missilePos, target);
        Assert.Equal(12.901714168046597, legacy, 9);
        // The behavioral consequence: the synchronized surface stays outside the 30 m
        // proximity fuze, while the legacy approximation would fire a false crossing.
        Assert.True(distance > 30.0);
        Assert.True(legacy < 30.0);
    }

    [Fact]
    public void Exhausted_Refinement_Is_Inconclusive_Not_A_Certified_Rejection()
    {
        // A rotating thin envelope around a stationary point on the nose axis: the
        // synchronized surface distance stays positive (~4.9 m at every attitude), so
        // the search refines toward the true minimum instead of witnessing a fuze or a
        // zero. With the full budget the search converges and certifies the rejection
        // (+infinity above the 4.85 m cutoff); with an exhausted budget it must report
        // the actual sampled measurement - never +infinity (a certified rejection it
        // cannot support) and never a fabricated zero.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, Vec3.Zero,
            model: ConvModel(length: 10, wingspan: 2, height: 2), heading: Math.PI / 2);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;
        var p = new Vec3(0, 10, 0); // on the nose axis: 5 m beyond the nose face

        var full = WeaponsGeometry.SweptDistanceToAircraft(p, p, target,
            cutoff: 4.85, fuzeCutoff: 5.0, out var certifiedFull);
        Assert.True(certifiedFull);
        Assert.True(double.IsPositiveInfinity(full));

        var exhausted = WeaponsGeometry.SweptDistanceToAircraft(p, p, target,
            cutoff: 4.85, fuzeCutoff: 5.0, out var certifiedExhausted, maxRefinements: 0);
        Assert.False(certifiedExhausted);
        Assert.True(double.IsFinite(exhausted));
        Assert.True(exhausted > 4.85);
        Assert.True(exhausted < 5.0);
    }

    [Fact]
    public void Zero_Dimension_Target_Uses_Synchronized_Center_Path_Distance()
    {
        // The final target center lies on the missile's geometric segment, so the old
        // asynchronous endpoint approximation reports a false zero. At the synchronized
        // closest pair (t = 0.8), the centers are (8, 0) and (4, 2), sqrt(20) apart.
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(5, 0, 0));
        target.PrevPos = new Vec3(0, 10, 0);
        target.PrevStateValid = true;

        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            new Vec3(0, 0, 0), new Vec3(10, 0, 0), target);

        Assert.Equal(Math.Sqrt(20), distance, 9);
    }

    [Fact]
    public void Zero_Dimension_Models_Keep_The_Legacy_Point_Target_Distance()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000));
        target.PrevPos = target.Pos;
        Assert.Equal(6.0, WeaponsGeometry.PointToAircraft(new Vec3(0, 6, 8_000), target), 9);
    }

    [Theory]
    [InlineData(1.0, 1e-6)]
    [InlineData(1e6, 1e-8)]
    [InlineData(1e9, 1e-8)]
    [InlineData(1e9, 1e-10)]
    public void SegmentToSegment_Normalizes_Near_Parallel_Crossings(double scale, double angle)
    {
        // The exact closest pair is s=t=0.5. The raw determinant loses this crossing at
        // large scales; the normalized solve must retain it without a fixed epsilon.
        var distance = WeaponsGeometry.SegmentToSegment(
            Vec3.Zero, new Vec3(scale, 0, 0),
            new Vec3(0, -scale * angle / 2, 0), new Vec3(scale, scale * angle / 2, 0));
        Assert.Equal(0.0, distance);
    }

    [Fact]
    public void PointToBox_And_Zero_Length_Sweep_Return_Exact_Zero_For_A_Rotated_Interior()
    {
        var target = DimensionalTarget(new Vec3(0, 0, 8_000), heading: Math.PI / 4);
        var h = Math.PI / 4;
        var nose = new Vec3(Math.Sin(h), Math.Cos(h), 0);
        var right = new Vec3(Math.Cos(h), -Math.Sin(h), 0);
        var p = target.Pos + nose * 1.2 + right * 1.1 + new Vec3(0, 0, 0.4);

        Assert.Equal(0.0, WeaponsGeometry.PointToAircraft(p, target));
        Assert.Equal(0.0, WeaponsGeometry.SweptDistanceToAircraft(p, p, target));
    }

    [Fact]
    public void Rotating_Envelope_Uses_Synchronized_Distance_Not_An_Asynchronous_Crossing()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, Vec3.Zero,
            model: ConvModel(length: 10, wingspan: 2, height: 2), heading: Math.PI / 2);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;

        // A fixed-pose solve finds a crossing at a different time parameter. The actual
        // synchronized path stays 3.5 m away and must not be replaced by that zero.
        var missilePrev = new Vec3(-100, 4.5, 0);
        var missilePos = new Vec3(0, 4.5, 0);
        Assert.Equal(3.5, WeaponsGeometry.SweptDistanceToAircraft(missilePrev, missilePos, target), 6);
    }

    [Fact]
    public void Rotating_Envelope_Point_Sweep_Does_Not_Report_An_Asynchronous_Zero()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, Vec3.Zero,
            model: ConvModel(length: 10, wingspan: 2, height: 2), heading: Math.PI);
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;
        var p = new Vec3(4.5, 4.5, 0);

        Assert.Equal(1.2649415181939527, WeaponsGeometry.SweptDistanceToAircraft(p, p, target), 6);
    }

    [Fact]
    public void Rotating_Search_Does_Not_Exceed_A_Dense_Sampled_Reference()
    {
        static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

        void Check(
            Vec3 startPos, Vec3 endPos,
            double startHeading, double endHeading,
            double startPitch, double endPitch,
            double startRoll, double endRoll,
            Vec3 missilePrev, Vec3 missilePos,
            double wingspan, double height)
        {
            var sim = NewSim();
            var target = NewAircraft(sim, Faction.Red, endPos,
                model: ConvModel(length: 10, wingspan: wingspan, height: height));
            target.Bank = 0;
            target.Speed = 1;
            target.ClimbRate = Math.Tan(startPitch);
            startPitch = target.Pitch;
            target.PrevPos = startPos;
            target.PrevHeading = startHeading;
            target.PrevPitch = startPitch;
            target.PrevRoll = MathUtil.WrapAngle(startRoll);
            target.PrevStateValid = true;
            target.Heading = endHeading;
            target.ClimbRate = Math.Tan(endPitch);
            endPitch = target.Pitch;
            target.RollAttitude = endRoll;

            const int samples = 400;
            var denseMinimum = double.PositiveInfinity;
            for (var i = 0; i <= samples; i++)
            {
                var t = (double)i / samples;
                target.Pos = Lerp(startPos, endPos, t);
                target.Heading = startHeading + MathUtil.WrapAngle(endHeading - startHeading) * t;
                target.ClimbRate = Math.Tan(MathUtil.Lerp(startPitch, endPitch, t));
                target.RollAttitude = startRoll + MathUtil.WrapAngle(endRoll - startRoll) * t;
                denseMinimum = Math.Min(denseMinimum, WeaponsGeometry.PointToAircraft(
                    Lerp(missilePrev, missilePos, t), target));
            }
            // Restore the exact end pose used by the adaptive query.
            target.Pos = endPos;
            target.Heading = endHeading;
            target.ClimbRate = Math.Tan(endPitch);
            target.RollAttitude = endRoll;

            var adaptive = WeaponsGeometry.SweptDistanceToAircraft(
                missilePrev, missilePos, target);
            Assert.True(adaptive <= denseMinimum + 1e-4,
                $"Adaptive minimum {adaptive:R} exceeds dense reference {denseMinimum:R}.");
        }

        Check(Vec3.Zero, Vec3.Zero, 0, Math.PI / 2, 0, 0, 0, 0,
            new Vec3(3.2, 3.2, 0), new Vec3(3.2, 3.2, 0), 1, 1);
        Check(new Vec3(0, 0, 0), new Vec3(4, 2, 1), 0.2, 1.4, -0.2, 0.3, -0.4, 0.5,
            new Vec3(-5, 3, 2), new Vec3(6, -2, 0), 2, 1);
        Check(Vec3.Zero, Vec3.Zero, 0, 0, 0, 0, 0, 0.2,
            new Vec3(0, 10, 0), new Vec3(0, 10, 0), 6, 2);

        // Deterministic coupled cases exercise the interval bounds away from the
        // hand-picked crossing geometries. Dense sampling is a reference upper bound,
        // not a replacement for the adaptive certificate.
        var random = new Random(1234);
        for (var i = 0; i < 8; i++)
        {
            double Next(double low, double high) => low + random.NextDouble() * (high - low);
            Check(
                new Vec3(Next(-2, 2), Next(-2, 2), Next(-1, 1)),
                new Vec3(Next(-2, 2), Next(-2, 2), Next(-1, 1)),
                Next(-1, 1), Next(-1, 1), Next(-0.3, 0.3), Next(-0.3, 0.3),
                Next(-0.5, 0.5), Next(-0.5, 0.5),
                new Vec3(Next(-8, 8), Next(-8, 8), Next(-3, 3)),
                new Vec3(Next(-8, 8), Next(-8, 8), Next(-3, 3)),
                Next(0.5, 4), Next(0.5, 2));
        }
    }

    [Fact]
    public void Constant_Distance_Pure_Roll_Is_Certified_At_The_Cutoff()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, Vec3.Zero,
            model: ConvModel(length: 10, wingspan: 6, height: 2));
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;
        target.RollAttitude = 0.2;

        // The point is on the nose axis, five metres beyond the nose face. Roll
        // rotates only the right/up axes, so the distance is exactly five throughout.
        var p = new Vec3(0, 10, 0);
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            p, p, target, cutoff: 5.0, fuzeCutoff: 5.0, out var certified);

        Assert.True(certified);
        Assert.True(double.IsPositiveInfinity(distance));
    }

    [Fact]
    public void Rotating_Cutoff_Does_Not_Snap_A_Sub_Tolerance_Distance_To_Zero()
    {
        var sim = NewSim();
        var target = NewAircraft(sim, Faction.Red, Vec3.Zero,
            model: ConvModel(length: 10, wingspan: 6, height: 2));
        target.PrevPos = target.Pos;
        target.PrevHeading = 0;
        target.PrevPitch = 0;
        target.PrevRoll = 0;
        target.PrevStateValid = true;
        target.RollAttitude = 0.2;

        // The true distance is about 5e-9 m, greater than the 1e-9 m cutoff. It
        // must be rejected, not snapped to zero and mistaken for a fuze crossing.
        var p = new Vec3(0, 5.0 + 5e-9, 0);
        var distance = WeaponsGeometry.SweptDistanceToAircraft(
            p, p, target, cutoff: 1e-9, fuzeCutoff: 1e-9, out var certified);

        Assert.True(certified);
        Assert.True(double.IsPositiveInfinity(distance));
    }
}
