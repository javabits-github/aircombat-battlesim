using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the BFM geometry/energy state (<see cref="BfmState"/>, T2.5a). The state is
/// the shared input to the closed-loop flight control (pursuit guidance, energy-maneuver
/// triggers, guns tracking), so its geometry and energy quantities are pinned here
/// directly: the angle-off anchors (head-on / beam / tail-chase), the aspect and
/// elevation signs, the closing-rate sign convention, the specific-energy and corner-speed
/// formulas, and the determinism contract (pure function of its inputs - no RNG).
/// </summary>
public class BfmStateTests
{
    /// <summary>
    /// A conventional jet at <paramref name="pos"/> (300 m/s by default, level).
    /// Constructed directly - <see cref="BfmState.Of"/> reads only the aircraft's own
    /// state, so no sim is needed.
    /// </summary>
    private static Aircraft NewAircraft(Vec3 pos, double heading = 0,
        double speed = 300, double climbRate = 0) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Blue,
        Model = ConvModel(),
        Loadout = new Loadout(),
        Pos = pos,
        Heading = heading,
        Speed = speed,
        ClimbRate = climbRate,
        Fuel = 3_000,
        Integrity = 1.0,
        EngineOn = true,
    };

    // --- Angle-off (the BFM geometry) ---------------------------------------------

    [Fact]
    public void AngleOff_Head_On_Is_Zero_Beam_Is_Quarter_Tail_Chase_Is_Pi()
    {
        // Flying north at 300 m/s (velocity along the nose): the classic BFM geometries.
        var a = NewAircraft(new Vec3(0, 0, 8_000));

        var headOn = BfmState.Of(a, new Vec3(0, 5_000, 8_000), Vec3.Zero);
        Assert.Equal(0.0, headOn.AngleOff, 9);

        var beam = BfmState.Of(a, new Vec3(5_000, 0, 8_000), Vec3.Zero);
        Assert.Equal(Math.PI / 2, beam.AngleOff, 9);

        var tail = BfmState.Of(a, new Vec3(0, -5_000, 8_000), Vec3.Zero);
        Assert.Equal(Math.PI, tail.AngleOff, 9);
    }

    [Fact]
    public void AngleOff_Is_The_3D_Angle_Between_Velocity_And_Line_To_Target()
    {
        // The target 5 km ahead and 5 km up: the line to it rises 45°, so the angle-off
        // of a level-flying jet is 45° even though the target is due ahead (aspect 0) -
        // the angle-off is the full 3D energy geometry, not just the plan-view bearing.
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var s = BfmState.Of(a, new Vec3(0, 5_000, 13_000), Vec3.Zero);

        Assert.Equal(Math.PI / 4, s.AngleOff, 9);
        Assert.Equal(0.0, s.Aspect, 9);   // still due ahead in plan view
        Assert.Equal(Math.PI / 4, s.Elevation, 9); // ...but 45° above
    }

    [Fact]
    public void AngleOff_Is_Bounded_And_Neutral_For_A_Stationary_Reference()
    {
        // A (near-)zero velocity makes the angle undefined; the clamp yields π/2 (beam) -
        // a neutral value that neither turn nor climb logic can act on.
        var a = NewAircraft(new Vec3(0, 0, 8_000), speed: 0, climbRate: 0);
        var s = BfmState.Of(a, new Vec3(1_000, 1_000, 8_000), Vec3.Zero);
        Assert.Equal(Math.PI / 2, s.AngleOff, 9);
    }

    // --- Aspect and elevation (the turn / climb geometry) -------------------------

    [Fact]
    public void Aspect_Is_Signed_With_Right_Positive()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north

        Assert.Equal(0.0, BfmState.Of(a, new Vec3(0, 5_000, 8_000), Vec3.Zero).Aspect, 9);   // ahead
        Assert.Equal(Math.PI / 2, BfmState.Of(a, new Vec3(5_000, 0, 8_000), Vec3.Zero).Aspect, 9); // right
        Assert.Equal(-Math.PI / 2, BfmState.Of(a, new Vec3(-5_000, 0, 8_000), Vec3.Zero).Aspect, 9); // left
        Assert.Equal(Math.PI, BfmState.Of(a, new Vec3(0, -5_000, 8_000), Vec3.Zero).Aspect, 9); // behind
    }

    [Fact]
    public void Elevation_Is_Signed_With_Above_Positive()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000));

        Assert.Equal(0.0, BfmState.Of(a, new Vec3(0, 5_000, 8_000), Vec3.Zero).Elevation, 9); // level
        Assert.Equal(Math.PI / 4, BfmState.Of(a, new Vec3(0, 5_000, 13_000), Vec3.Zero).Elevation, 9); // 5 km up at 5 km
        Assert.Equal(-Math.PI / 4, BfmState.Of(a, new Vec3(0, 5_000, 3_000), Vec3.Zero).Elevation, 9); // 5 km down at 5 km
    }

    // --- Closing rate --------------------------------------------------------------

    [Fact]
    public void ClosingRate_Is_Positive_Closing_Negative_Fleeing_Zero_With_Match()
    {
        // Flying north at 300 m/s; the reference is 3 km ahead on the same line.
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var ahead = new Vec3(0, 3_000, 8_000);

        var closing = BfmState.Of(a, ahead, new Vec3(0, -300, 0)); // head-on at 300
        Assert.Equal(600.0, closing.ClosingRate, 6);

        var matching = BfmState.Of(a, ahead, new Vec3(0, 300, 0)); // same speed and direction
        Assert.Equal(0.0, matching.ClosingRate, 6);

        var fleeing = BfmState.Of(a, ahead, new Vec3(0, 500, 0)); // outrunning the approach
        Assert.Equal(-200.0, fleeing.ClosingRate, 6);
    }

    [Fact]
    public void ClosingRate_Is_The_Line_Of_Sight_Component_Not_The_Total_Relative_Speed()
    {
        // Classic crossing geometry: own jet flies north at 300 m/s, the reference is 3 km
        // to the east (on the right beam) flying south at 300 m/s. The total relative speed
        // is 600 m/s, but the relative velocity is perpendicular to the line of sight, so
        // the range rate is exactly zero - pinning that the closing rate is the
        // line-of-sight component, not the total relative speed.
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north
        var s = BfmState.Of(a, new Vec3(3_000, 0, 8_000), new Vec3(0, -300, 0)); // right beam, flying south

        Assert.Equal(0.0, s.ClosingRate, 6);
        Assert.Equal(Math.PI / 2, s.Aspect, 9); // the reference is on the right beam
    }

    [Fact]
    public void CrossTrackRate_Is_Signed_With_Right_Of_The_Line_Positive()
    {
        // Own jet flies north; the reference is 3 km ahead (a northward line of sight,
        // whose right side is east). The cross-track rate is the reference's motion
        // relative to own across that line.
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // 300 m/s north
        var ahead = new Vec3(0, 3_000, 8_000);

        // Moving east (300 m/s): relative motion across the line is 300 m/s to the right.
        Assert.Equal(300.0, BfmState.Of(a, ahead, new Vec3(300, 0, 0)).CrossTrackRate, 6);

        // Moving west: 300 m/s to the left.
        Assert.Equal(-300.0, BfmState.Of(a, ahead, new Vec3(-300, 0, 0)).CrossTrackRate, 6);

        // Head-on (flying south at 300): the relative motion is along the line of sight,
        // so there is no cross-track component.
        Assert.Equal(0.0, BfmState.Of(a, ahead, new Vec3(0, -300, 0)).CrossTrackRate, 6);
    }

    [Fact]
    public void CrossTrackRate_Uses_Own_Right_Vector_For_A_Vertical_Line()
    {
        // The reference directly above has no horizontal line of sight; the "right of the
        // line" falls back to the aircraft's own right vector (own jet faces north, so
        // east is right). A reference moving east reports +300.
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // facing north
        var above = new Vec3(0, 0, 11_000); // 3 km straight up
        Assert.Equal(300.0, BfmState.Of(a, above, new Vec3(300, 0, 0)).CrossTrackRate, 6);
    }

    // --- Specific energy -----------------------------------------------------------

    [Fact]
    public void Ps_Is_Kinetic_Potential_And_Monotonic_In_Speed_And_Altitude()
    {
        var a = NewAircraft(new Vec3(0, 0, 8_000)); // v = 300 (level), h = 8 km
        var s = BfmState.Of(a, new Vec3(1_000, 1_000, 8_000), Vec3.Zero);

        // 1/2*300^2 + 9.81*8000 = 45,000 + 78,480.
        Assert.Equal(123_480.0, s.Ps, 3);

        var faster = NewAircraft(new Vec3(0, 0, 8_000), speed: 400);
        Assert.True(BfmState.Of(faster, new Vec3(1_000, 1_000, 8_000), Vec3.Zero).Ps > s.Ps);

        var higher = NewAircraft(new Vec3(0, 0, 12_000));
        Assert.True(BfmState.Of(higher, new Vec3(1_000, 1_000, 12_000), Vec3.Zero).Ps > s.Ps);
    }

    // --- Corner speed ---------------------------------------------------------------

    [Fact]
    public void CornerSpeed_Matches_The_Lift_Limit_Formula()
    {
        // ConvModel: S = 42 m^2, clMax = ClAlpha*StallAoA = 6.0*0.35 = 2.1,
        // nMax = 8 (intact). The mass is the live state (G3 - mass as state): the
        // fixture flies on 3 000 of the 3 200 kg capacity, so it weighs 9 300 kg,
        // not the 9 500 kg baseline. At sea level (ρ = 1.225):
        //   v = √(2*m*g*nMax / (ρ*S*clMax)) = √(2*9300*9.81*8 / (1.225*42*2.1)) ~ 116.2 m/s.
        var a = NewAircraft(new Vec3(0, 0, 0)); // sea level
        var expected = Math.Sqrt(2.0 * a.Mass * FlightModel.G * 8.0 / (1.225 * 42 * 2.1));
        Assert.Equal(expected, a.CornerSpeed, 6);
        Assert.Equal(116.2, a.CornerSpeed, 1);
    }

    [Fact]
    public void CornerSpeed_Rises_As_Altitude_Falls()
    {
        // Thinner air at altitude produces less lift at the same speed, so the corner
        // speed (∝ 1/√ρ) is higher up: a jet that can pull max G at 200 m/s at sea level
        // needs more speed for the same turn at 8 km.
        var seaLevel = NewAircraft(new Vec3(0, 0, 0));
        var high = NewAircraft(new Vec3(0, 0, 8_000));
        Assert.True(high.CornerSpeed > seaLevel.CornerSpeed,
            $"corner speed should rise with altitude (sea level {seaLevel.CornerSpeed:F0} vs 8 km {high.CornerSpeed:F0})");
    }

    [Fact]
    public void CornerSpeed_Scales_With_Mass_And_Inv_sqrt_Wing_Area()
    {
        // Corner speed ∝ √(m/S): a heavier airframe (2x mass) needs 2x the lift for the
        // same G -> √2x the corner speed; a bigger wing (4x area) gives 4x the lift ->
        // 1/2 the corner speed (v ∝ 1/√S).
        var conv = ConvModel();
        var heavy = new AircraftModel
        {
            Name = "Heavy", Mass = conv.Mass * 2, WingArea = conv.WingArea,
            Cd0 = conv.Cd0, KInduced = conv.KInduced, ClAlpha = conv.ClAlpha, StallAoA = conv.StallAoA,
            MaxThrust = conv.MaxThrust, MilitaryThrust = conv.MilitaryThrust, MaxG = conv.MaxG,
            MaxSpeed = conv.MaxSpeed, StallSpeed = conv.StallSpeed,
            FuelCapacity = conv.FuelCapacity, Tsfc = conv.Tsfc, FuelReserve = conv.FuelReserve,
            MaxAltitude = conv.MaxAltitude, RadarRange = conv.RadarRange, VisualRange = conv.VisualRange,
        };
        var bigWing = new AircraftModel
        {
            Name = "BigWing", Mass = conv.Mass, WingArea = conv.WingArea * 4,
            Cd0 = conv.Cd0, KInduced = conv.KInduced, ClAlpha = conv.ClAlpha, StallAoA = conv.StallAoA,
            MaxThrust = conv.MaxThrust, MilitaryThrust = conv.MilitaryThrust, MaxG = conv.MaxG,
            MaxSpeed = conv.MaxSpeed, StallSpeed = conv.StallSpeed,
            FuelCapacity = conv.FuelCapacity, Tsfc = conv.Tsfc, FuelReserve = conv.FuelReserve,
            MaxAltitude = conv.MaxAltitude, RadarRange = conv.RadarRange, VisualRange = conv.VisualRange,
        };

        // Full tanks on all three (G3: mass = baseline - burnt fuel, so a full tank keeps
        // each airframe at its model's baseline mass - the √2 ratio stays exact).
        var a = new Aircraft(1) { Callsign = "T", Faction = Faction.Blue, Model = conv, Loadout = new Loadout(), Pos = new Vec3(0, 0, 0), Fuel = conv.FuelCapacity };
        var heavyJet = new Aircraft(2) { Callsign = "H", Faction = Faction.Blue, Model = heavy, Loadout = new Loadout(), Pos = new Vec3(0, 0, 0), Fuel = conv.FuelCapacity };
        var bigWingJet = new Aircraft(3) { Callsign = "W", Faction = Faction.Blue, Model = bigWing, Loadout = new Loadout(), Pos = new Vec3(0, 0, 0), Fuel = conv.FuelCapacity };

        Assert.Equal(a.CornerSpeed * Math.Sqrt(2), heavyJet.CornerSpeed, 3);
        Assert.Equal(a.CornerSpeed / 2.0, bigWingJet.CornerSpeed, 3);
    }

    // --- Energy margin ---------------------------------------------------------------

    [Fact]
    public void PsMargin_Is_Zero_At_Corner_Speed_And_Signs_With_The_Speed()
    {
        var atCorner = NewAircraft(new Vec3(0, 0, 8_000), speed: NewAircraft(new Vec3(0, 0, 8_000)).CornerSpeed);
        Assert.Equal(0.0, BfmState.Of(atCorner, new Vec3(1_000, 1_000, 8_000), Vec3.Zero).PsMargin, 3);

        var above = NewAircraft(new Vec3(0, 0, 8_000), speed: 400); // well above corner (~188 at 8 km)
        Assert.True(BfmState.Of(above, new Vec3(1_000, 1_000, 8_000), Vec3.Zero).PsMargin > 0);

        var below = NewAircraft(new Vec3(0, 0, 8_000), speed: 150); // below corner
        Assert.True(BfmState.Of(below, new Vec3(1_000, 1_000, 8_000), Vec3.Zero).PsMargin < 0);
    }

    [Fact]
    public void PsMargin_Is_Purely_Kinetic_With_No_Potential_Term()
    {
        // The margin is 1/2*(v^2 - v_corner(h)^2): altitude enters *only* through the corner
        // speed (thinner air, higher v_corner) - never through the g*h potential term that
        // Ps itself contains. Two jets at 300 m/s, one at sea level and one at 8 km, each
        // match their own kinetic formula exactly; the margins differ only because the
        // densities (and thus the corner speeds) differ.
        var low = NewAircraft(new Vec3(0, 0, 0), speed: 300);
        var high = NewAircraft(new Vec3(0, 0, 8_000), speed: 300);
        var mLow = BfmState.Of(low, new Vec3(1_000, 1_000, 0), Vec3.Zero).PsMargin;
        var mHigh = BfmState.Of(high, new Vec3(1_000, 1_000, 8_000), Vec3.Zero).PsMargin;
        Assert.Equal(0.5 * (300 * 300 - low.CornerSpeed * low.CornerSpeed), mLow, 6);
        Assert.Equal(0.5 * (300 * 300 - high.CornerSpeed * high.CornerSpeed), mHigh, 6);
        Assert.NotEqual(mLow, mHigh, 3); // the density difference shows
    }

    // --- Contract --------------------------------------------------------------------

    [Fact]
    public void The_State_Uses_The_Estimates_It_Is_Given_Not_Truth()
    {
        // Honest sensing: the state is computed from whatever reference it is handed. An
        // estimate offset 500 m from the true position yields a range 500 m off (the
        // caller - the pilot - is responsible for passing its contact/MAW estimates).
        var a = NewAircraft(new Vec3(0, 0, 8_000));
        var truePos = new Vec3(0, 5_000, 8_000);
        var estimate = truePos + new Vec3(500, 0, 0);

        var s = BfmState.Of(a, estimate, Vec3.Zero);
        Assert.Equal((estimate - a.Pos).Length, s.Range, 6);
        Assert.NotEqual(5_000.0, s.Range, 0); // not the true range
    }

    [Fact]
    public void The_State_Is_Deterministic()
    {
        var a = NewAircraft(new Vec3(1_000, 2_000, 8_000), heading: 1.2, speed: 350, climbRate: 40);
        var target = new Vec3(6_000, 9_000, 10_500);
        var targetVel = new Vec3(-120, 80, -5);

        var s1 = BfmState.Of(a, target, targetVel);
        var s2 = BfmState.Of(a, target, targetVel);

        Assert.Equal(s1.Range, s2.Range);
        Assert.Equal(s1.Aspect, s2.Aspect);
        Assert.Equal(s1.AngleOff, s2.AngleOff);
        Assert.Equal(s1.Elevation, s2.Elevation);
        Assert.Equal(s1.ClosingRate, s2.ClosingRate);
        Assert.Equal(s1.Ps, s2.Ps);
        Assert.Equal(s1.CornerSpeed, s2.CornerSpeed);
        Assert.Equal(s1.PsMargin, s2.PsMargin);
    }
}
