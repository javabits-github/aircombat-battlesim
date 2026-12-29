using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Behaviour tests for the energy-based flight model (<see cref="FlightModel"/>). These
/// pin the *intended* physics - turns bleed energy, stall forces a dive, fuel burns,
/// climb is excess-power-limited, the service ceiling is a hard cap, terrain contact
/// crashes, and wind drifts the airframe - so a regression in any of them is caught
/// directly rather than only as a weak signal in the full-battle smoke test.
///
/// Assertions are directional (or bounded), not exact-value, so they are robust to the
/// lumped coefficients while still catching a broken model.
/// </summary>
public class FlightModelTests
{
    private const double Tick = 0.1;

    /// <summary>A Fencer in a clean, controllable state. All params overridable per test.</summary>
    private static Aircraft NewAircraft(double speed = 300, double climb = 0, double alt = 5_000,
        double throttle = 1.0, bool ab = false, double fuel = 3_000, double integrity = 1.0,
        double heading = 0.0, double bank = 0.0) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Blue,
        Model = TestData.Fencer(),
        Loadout = new Loadout(),
        Pos = new Vec3(0, 0, alt),
        Heading = heading,
        Speed = speed,
        ClimbRate = climb,
        Bank = bank,
        Throttle = throttle,
        Afterburner = ab,
        Fuel = fuel,
        Integrity = integrity,
        EngineOn = true,
    };

    /// <summary>A Spitfire Mk IX (the shipped WWII-prop fixture) in a clean state.</summary>
    private static Aircraft NewPropAircraft(double speed = 150, double climb = 0, double alt = 100,
        double throttle = 1.0, bool ab = false, double fuel = 3_000, double integrity = 1.0) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Red,
        Model = TestData.Spitfire(),
        Loadout = new Loadout(),
        Pos = new Vec3(0, 0, alt),
        Speed = speed,
        ClimbRate = climb,
        Throttle = throttle,
        Afterburner = ab,
        Fuel = fuel,
        Integrity = integrity,
        EngineOn = true,
    };

    /// <summary>Step the flight model <paramref name="ticks"/> times with fixed commands.</summary>
    private static void Step(Aircraft a, int ticks, double turn = 0, double climb = 0,
        double roll = 0, Weather? weather = null, double ground = 0)
    {
        var w = weather ?? Weather.Clear();
        for (var i = 0; i < ticks; i++)
            FlightModel.Step(a, turn, climb, roll, Tick, w, ground);
    }

    // --- Propeller branch (T4.2a) --------------------------------------------------

    [Fact]
    public void PropThrust_Is_Capped_Below_Design_Speed_And_Falls_As_Over_Power_Above()
    {
        var a = NewPropAircraft();
        var m = a.Model;
        var peak = m.MaxThrust;
        var power = m.PropPower * 1000.0; // kW -> W

        // Below the design speed the 1/v curve would diverge, so the peak (static)
        // thrust cap binds: constant thrust.
        Assert.Equal(peak, a.PropThrust(1.0, m.MaxSpeed * 0.5), 3);
        Assert.Equal(peak, a.PropThrust(1.0, 50), 3);

        // At the design speed the curve meets the cap (the data keeps them equal).
        Assert.Equal(peak, a.PropThrust(1.0, m.MaxSpeed), 2);

        // Above it the constant-power branch takes over: T = P*η/v, falling as 1/v.
        var t = a.PropThrust(1.0, m.MaxSpeed * 2);
        Assert.Equal(power * FlightModel.PropellerEfficiency / (m.MaxSpeed * 2), t, 3);
        Assert.True(t < peak, $"Expected thrust to fall past the design speed, got {t:F0} vs peak {peak:F0}");
    }

    [Fact]
    public void PropThrust_Holds_Power_With_Altitude_While_Jet_Thrust_Falls()
    {
        // A supercharged piston engine holds its shaft power with altitude (no density
        // falloff); a turbine loses √(ρ/ρ_0). Same speed, very different altitude.
        var propLow = NewPropAircraft(alt: 100, speed: 150);
        var propHigh = NewPropAircraft(alt: 8_000, speed: 150);
        Assert.Equal(propLow.PropThrust(1.0, 150), propHigh.PropThrust(1.0, 150), 3);

        var jetLow = NewAircraft(alt: 100, speed: 300);
        var jetHigh = NewAircraft(alt: 8_000, speed: 300);
        var ratioHigh = FlightModel.AirDensity(8_000) / FlightModel.SeaLevelDensity;
        Assert.True(jetHigh.EffectiveThrust(false, ratioHigh, 300) < jetLow.EffectiveThrust(false, 1.0, 300),
            "Expected the jet's thrust to fall with altitude (√ρ turbine falloff)");
    }

    [Fact]
    public void PropThrust_Ignores_Afterburner_But_Scales_With_Throttle_And_Damage()
    {
        var a = NewPropAircraft(speed: 150);
        var full = a.PropThrust(1.0, 150);
        a.Afterburner = true; // inert for a propeller (a supercharged engine has none)
        Assert.Equal(full, a.EffectiveThrust(true, 1.0, 150), 3);

        a.Throttle = 0.5;
        Assert.Equal(full * 0.5, a.PropThrust(1.0, 150), 3);
        a.Integrity = 0.5; // EffectiveThrust derives damageFactor = 0.35 + 0.65*0.5 = 0.675
        Assert.Equal(full * 0.5 * 0.675, a.EffectiveThrust(false, 1.0, 150), 2);
    }

    [Fact]
    public void Full_Throttle_Prop_At_Sea_Level_Settles_At_The_Published_Max()
    {
        // T4.2(d) calibration: the data is derived so the sea-level full-throttle
        // thrust = drag equilibrium equals the published max speed (maxThrust = P*η/v*,
        // cd0 = P*η/(v**qS) - k*cl^2). The equilibrium is stable from both sides.
        var a = NewPropAircraft(alt: 100, speed: 150);
        Step(a, 2_500); // 250 s of full throttle, wings level
        var v = a.Airspeed;
        Assert.True(Math.Abs(v - a.Model.MaxSpeed) <= 0.05 * a.Model.MaxSpeed,
            $"Expected the settled sea-level equilibrium at the published max {a.Model.MaxSpeed} m/s (±5%), got {v:F1} m/s");

        var fast = NewPropAircraft(alt: 100, speed: a.Model.MaxSpeed * 1.5); // above the equilibrium
        Step(fast, 2_500);
        Assert.True(fast.Airspeed < a.Model.MaxSpeed * 1.5, $"Expected deceleration from above the equilibrium, got {fast.Airspeed:F1} m/s");
        Assert.True(Math.Abs(fast.Airspeed - a.Model.MaxSpeed) <= 0.05 * a.Model.MaxSpeed,
            $"Expected {fast.Airspeed:F1} m/s to settle at the published max {a.Model.MaxSpeed} m/s (±5%)");
    }

    [Fact]
    public void Full_Throttle_Prop_At_Altitude_Settles_Above_The_Published_Max()
    {
        // T4.2(d) accepted model gap: the sim's supercharged engine holds shaft power
        // with altitude (no density falloff), while drag falls with density - so the
        // equilibrium climbs above the sea-level-calibrated published max (the
        // Spitfire settles ~28% above its published figure at 7.6 km). The test pins
        // that it is above, not below.
        var a = NewPropAircraft(alt: 7_600, speed: 190);
        Step(a, 2_500); // 250 s of full throttle
        var v = a.Airspeed;
        Assert.True(v > a.Model.MaxSpeed,
            $"Expected the altitude equilibrium above the published max {a.Model.MaxSpeed} m/s (no engine density falloff), got {v:F1} m/s");
        Assert.True(v <= 1.5 * a.Model.MaxSpeed,
            $"Expected the altitude equilibrium within 50% of the published max, got {v:F1} m/s");
    }

    [Fact]
    public void Full_Throttle_Jet_Settles_Below_Its_Published_Max()
    {
        // The jet-side twin of the clamp deletion: with afterburner the Fencer settles
        // where the wave-drag rise meets its thrust - below its published max, so the
        // top speed is a physical equilibrium, not a plateau.
        var a = NewAircraft(alt: 100, speed: 300, ab: true);
        Step(a, 1_500); // 150 s of afterburner
        var v = a.Airspeed;
        Assert.True(v >= 0.5 * a.Model.MaxSpeed && v <= a.Model.MaxSpeed,
            $"Expected the afterburner equilibrium in [0.5×max, max] = [{0.5 * a.Model.MaxSpeed:F0}, {a.Model.MaxSpeed}] m/s, got {v:F1} m/s");
        Assert.True(v < a.Model.MaxSpeed,
            $"Expected the wave-drag rise to cap the speed below the published max, got {v:F1} m/s");
    }

    // --- Wave drag (T4.2a) ---------------------------------------------------------

    [Fact]
    public void WaveDragFraction_Rises_Past_Critical_Mach_Peaks_And_Plates_Above()
    {
        const double cm = 0.8;
        // Zero at and below the critical Mach.
        Assert.Equal(0.0, FlightModel.WaveDragFraction(cm - 0.1, cm), 9);
        Assert.Equal(0.0, FlightModel.WaveDragFraction(cm, cm), 9);
        // A linear rise through the drag-divergence region to a peak of +1.0xCd0.
        Assert.Equal(0.5, FlightModel.WaveDragFraction(cm + 0.15, cm), 2);
        Assert.Equal(1.0, FlightModel.WaveDragFraction(cm + 0.3, cm), 2);
        // A decay to the supersonic plateau (+0.5xCd0) and then flat.
        Assert.InRange(FlightModel.WaveDragFraction(cm + 1.7, cm), 0.49, 0.51);
        Assert.InRange(FlightModel.WaveDragFraction(cm + 3.0, cm), 0.49, 0.51);
        Assert.Equal(FlightModel.WaveDragFraction(cm + 3.0, cm), FlightModel.WaveDragFraction(cm + 5.0, cm), 9);
    }

    [Fact]
    public void WaveDragFraction_Is_Anchored_On_The_Airframes_Critical_Mach()
    {
        // The same shape, shifted by the critical Mach: a WWII prop (0.72) stays clean
        // at speeds a generic jet (0.8) has already diverged.
        Assert.True(FlightModel.WaveDragFraction(0.78, 0.72) > FlightModel.WaveDragFraction(0.78, 0.8),
            "Expected the lower-critical-Mach airframe to carry more wave drag at Mach 0.78");
        Assert.Equal(0.0, FlightModel.WaveDragFraction(0.7, 0.72), 9);
    }

    // --- Speed equilibrium (thrust vs drag) -------------------------------------

    [Fact]
    public void Full_Throttle_From_Below_Equilibrium_Gains_Speed()
    {
        var a = NewAircraft(speed: 200);
        Step(a, 20);
        Assert.True(a.Speed > 200, $"Expected speed to rise from 200, got {a.Speed:F1}");
    }

    [Fact]
    public void Full_Throttle_From_Above_Equilibrium_Loses_Speed()
    {
        var a = NewAircraft(speed: 550);
        Step(a, 20);
        Assert.True(a.Speed < 550, $"Expected speed to fall from 550, got {a.Speed:F1}");
    }

    // --- Turn energy model -------------------------------------------------------

    [Fact]
    public void Sustained_Turn_Bleeds_More_Speed_Than_Wings_Level()
    {
        // Two identical aircraft: one wings-level, one in a hard (sustained) turn. The
        // induced-drag term (∝ n^2) makes the turning one lose more speed - the energy
        // cost of a turn. (Speed 300 < 0.6*MaxSpeed so the turn is sustained, not an
        // instantaneous energy burn.)
        var level = NewAircraft(speed: 300);
        var turning = NewAircraft(speed: 300);
        Step(level, 30, turn: 0);
        Step(turning, 30, turn: 2.0);
        Assert.True(turning.Speed < level.Speed,
            $"Turning aircraft should bleed more speed: turning {turning.Speed:F1} vs level {level.Speed:F1}");
    }

    [Fact]
    public void Turn_Without_Excess_Energy_Is_Capped_At_Sustained_Bank()
    {
        var sustainedMaxBank = Math.Acos(1.0 / Math.Max(1.01, TestData.Fencer().MaxG));
        var a = NewAircraft(speed: 300); // no AB, climb 0, v < 0.6*MaxSpeed -> no excess energy
        Step(a, 5, turn: 2.0);
        Assert.True(Math.Abs(a.Bank) <= sustainedMaxBank + 1e-6,
            $"Expected bank {a.Bank:F3} capped at the sustained limit {sustainedMaxBank:F3}");
    }

    [Fact]
    public void Turn_With_Excess_Energy_Exceeds_Sustained_Bank()
    {
        var sustainedMaxBank = Math.Acos(1.0 / Math.Max(1.01, TestData.Fencer().MaxG));
        var a = NewAircraft(speed: 300, ab: true); // afterburner = excess energy
        // The bank eases toward the requested bank (a first-order lag), so give it enough
        // ticks to converge to the instantaneous bank before asserting on it.
        Step(a, 15, turn: 2.0);
        Assert.True(a.Bank > sustainedMaxBank,
            $"Expected an instantaneous bank {a.Bank:F3} beyond the sustained limit {sustainedMaxBank:F3}");
    }

    [Fact]
    public void Instantaneous_Turn_Rate_Exceeds_Sustained()
    {
        var a = NewAircraft(speed: 300);
        Assert.True(a.InstantaneousTurnRate > a.SustainedTurnRate,
            $"Instantaneous {a.InstantaneousTurnRate:F3} rad/s should exceed sustained {a.SustainedTurnRate:F3}");
    }

    // --- Turn limits (T4.2c) ------------------------------------------------------

    [Fact]
    public void Sustained_Turn_Rate_Falls_With_Altitude()
    {
        // T4.2c acceptance: the sustained turn rate falls with altitude. The sustained
        // bank is the largest load level flight can hold (thrust = drag at that load);
        // in thin air the induced cost of a given bank rises (∝ 1/ρ) while the jet's
        // thrust falls off (√ρ), so the rate falls. Same speed at two altitudes - 200 m/s
        // stays below the Fencer's critical Mach at both, so no wave drag confounds it.
        var low = NewAircraft(speed: 200, alt: 1_000);
        var high = NewAircraft(speed: 200, alt: 10_000);
        Assert.True(high.SustainedTurnRate < low.SustainedTurnRate,
            $"Sustained turn rate should fall with altitude: 10 km {high.SustainedTurnRate:F3} vs 1 km {low.SustainedTurnRate:F3} rad/s");
    }

    [Fact]
    public void Instantaneous_Turn_Is_AoA_Limited_Below_Corner_Speed()
    {
        // T4.2c acceptance: the instantaneous turn is AoA-limited. It is capped by the
        // wing's lift capacity (ClMax*qS/(mg)), not just the G-limit - below the corner
        // speed for a load the wing cannot produce it, so the turn stalls out. At 150 m/s
        // (below the ~193 m/s corner speed for the 13 g hard limit at 5 km, above the
        // 130 m/s stall) the lift limit binds: the rate is lower than a pure G-limit
        // would allow.
        var a = NewAircraft(speed: 150, alt: 5_000);
        var hardG = a.HardMaxG;
        var gLimitedRate = FlightModel.G * Math.Tan(Math.Acos(1.0 / Math.Max(1.01, hardG)))
            / Math.Max(1.0, a.Airspeed);
        Assert.True(a.InstantaneousTurnRate < gLimitedRate,
            $"Below the corner speed the instantaneous turn should be AoA-limited: {a.InstantaneousTurnRate:F3} vs G-limited {gLimitedRate:F3} rad/s");
    }

    [Fact]
    public void Sustained_Turn_Bank_Is_Shallower_At_Altitude()
    {
        // T4.2c, at the physics level: the same hard-turn command produces a shallower
        // sustained bank in thin air. Both aircraft request the same yaw rate (2 rad/s at
        // 200 m/s -> ~89° of bank, beyond any limit) with no excess energy, so each is
        // capped at its sustained bank - which the altitude-dependent load limit makes
        // shallower at 10 km than at 1 km. (30 ticks >> the 0.15 s bank-easing lag, so
        // both have converged to their caps.)
        var low = NewAircraft(speed: 200, alt: 1_000);
        var high = NewAircraft(speed: 200, alt: 10_000);
        Step(low, 30, turn: 2.0);
        Step(high, 30, turn: 2.0);
        Assert.True(Math.Abs(high.Bank) < Math.Abs(low.Bank),
            $"The sustained bank should be shallower at altitude: 10 km {high.Bank * 57.2958:F1}° vs 1 km {low.Bank * 57.2958:F1}°");
    }

    // --- Stall -------------------------------------------------------------------

    [Fact]
    public void Below_Stall_Speed_Dives_And_Floors_Speed()
    {
        var a = NewAircraft(speed: 100); // below the Fencer's 130 m/s stall speed
        Step(a, 1);
        Assert.True(a.ClimbRate < 0, $"Expected a dive after a stall, got climb {a.ClimbRate:F1} m/s");
        Assert.True(a.Airspeed > 100, $"Expected speed floored near stall, got {a.Airspeed:F1} m/s");
    }

    // --- Fuel --------------------------------------------------------------------

    [Fact]
    public void Fuel_Burns_With_Throttle()
    {
        var a = NewAircraft(fuel: 1_000);
        var before = a.Fuel;
        Step(a, 10);
        Assert.True(a.Fuel < before, $"Expected fuel to decrease, {before} -> {a.Fuel:F1}");
    }

    [Fact]
    public void Afterburner_Burns_Faster_Than_Military()
    {
        var military = NewAircraft(fuel: 1_000, ab: false);
        var ab = NewAircraft(fuel: 1_000, ab: true);
        Step(military, 10);
        Step(ab, 10);
        Assert.True(ab.Fuel < military.Fuel,
            $"Afterburner should burn more fuel: AB {ab.Fuel:F1} vs military {military.Fuel:F1}");
    }

    [Fact]
    public void Engine_Turns_Off_When_Fuel_Empty()
    {
        var a = NewAircraft(fuel: 0.05); // runs out within the first tick
        Step(a, 10);
        Assert.False(a.EngineOn, "Expected the engine to shut down once fuel is exhausted");
        Assert.Equal(0, a.Throttle);
    }

    // --- Climb / excess power / ceiling ------------------------------------------

    [Fact]
    public void Sustained_Climb_Is_Limited_By_Excess_Power()
    {
        // The sustained side of the energy-climb contract (re-derived 2026-12-27 with the
        // zoom-climb fix): a climb the airframe can *hold* - no speed bleed - is limited by
        // its excess power. ClimbAuthority is the (T - D)/(m*g) balance, the sine of the
        // steepest sustained climb; the Fencer's at 300 m/s is ~0.21, a ~61 m/s climb.
        // Commanding a climb at that rate spends the surplus exactly on the climb's gravity
        // cost, so the speed holds - the zoom's signature (bleeding speed) is absent.
        // Command past the limit and the climb is funded as a zoom instead (the companion
        // test below). This is the sustained limit the old "excess-power-limited climb"
        // meant, now that climbs beyond it are zooms rather than collapses.
        var a = NewAircraft(speed: 300);
        var sustainedRate = a.Airspeed * FlightModel.ClimbAuthority(a, 1.0, Weather.Clear());
        var v0 = a.Airspeed;
        Step(a, 100, climb: sustainedRate);

        Assert.True(a.ClimbRate > 0,
            $"Expected a positive sustained climb within the excess power, got {a.ClimbRate:F1} m/s (limit {sustainedRate:F1})");
        Assert.True(a.Airspeed > v0 - 5,
            $"A climb held at the sustained limit should not bleed speed (the zoom's signature): {v0:F1} -> {a.Airspeed:F1} m/s");
    }

    [Fact]
    public void Climb_Without_Excess_Power_Is_A_Zoom_That_Bleeds_Speed()
    {
        // The zoom side of the energy-climb contract (the 2026-12-27 wingover fix). At a
        // speed where drag exceeds thrust (550 m/s - ClimbAuthority is negative here) there
        // is no surplus power to climb with, but a real airframe still climbs by converting
        // kinetic energy: the pull-up of a wingover, immelmann or yo-yo funds climbs beyond
        // the sustained surplus from the speed it bleeds. A commanded climb is therefore
        // realized as a *zoom* - the old sustained-only model collapsed it to ~0, which made
        // the gallery's wingover a flat glide. The climb rate is large, the speed bleeds to
        // pay for it (KE -> PE), and the total specific energy never rises: the integration
        // charges the climb its gravity cost (dvDt -= g*sin(gamma)), so the funding is exact,
        // not a gift. The zoom is finite - it ends as the reserve runs out (v -> stall).
        var a = NewAircraft(speed: 550);
        var e0 = a.Airspeed * a.Airspeed / 2 + FlightModel.G * a.Altitude;
        Step(a, 30, climb: 200);
        var e1 = a.Airspeed * a.Airspeed / 2 + FlightModel.G * a.Altitude;

        Assert.True(a.ClimbRate > 100,
            $"A climb with no surplus should be realized as a zoom, not collapse to ~0: got {a.ClimbRate:F1} m/s (the 200 m/s command cap less the climb lag; the sustained-only model gave ~0)");
        Assert.True(a.Airspeed < 540,
            $"The zoom is funded by bleeding speed (KE -> PE): 550 -> {a.Airspeed:F1} m/s total airspeed");
        Assert.True(e1 <= e0,
            $"A zoom converts energy, it does not create it: specific energy {e0:F0} -> {e1:F0} J/kg must not rise (drag exceeds thrust here)");
    }

    [Fact]
    public void Cannot_Climb_Above_The_Service_Ceiling()
    {
        var a = NewAircraft(alt: TestData.Fencer().MaxAltitude);
        var before = a.Altitude;
        Step(a, 10, climb: 200);
        Assert.True(a.Altitude <= before + 1,
            $"Altitude should not rise above the service ceiling, {before:F0} -> {a.Altitude:F0}");
    }

    // --- Terrain -----------------------------------------------------------------

    [Fact]
    public void Terrain_Impact_Destroys_The_Aircraft()
    {
        var a = NewAircraft(alt: 10, climb: -50); // descending toward the ground
        Step(a, 5, ground: 0);
        Assert.False(a.Alive, "Expected the aircraft to crash on terrain contact");
    }

    [Fact]
    public void No_Crash_When_Well_Above_Terrain()
    {
        var a = NewAircraft(alt: 8_000);
        Step(a, 10, ground: 0);
        Assert.True(a.Alive, "Expected the aircraft to survive well above the terrain");
    }

    // --- Wind --------------------------------------------------------------------

    [Fact]
    public void Wind_Drifts_The_Aircraft()
    {
        var clear = NewAircraft(heading: 0);
        var windy = NewAircraft(heading: 0);
        var clearWeather = Weather.Clear();
        var windyWeather = Weather.Clear();
        windyWeather.WindSpeed = 10;
        windyWeather.WindHeading = Math.PI / 2; // blowing east

        for (var i = 0; i < 100; i++) // 10 s
        {
            FlightModel.Step(clear, 0, 0, 0, Tick, clearWeather, 0);
            FlightModel.Step(windy, 0, 0, 0, Tick, windyWeather, 0);
        }

        // Identical own motion; the only difference is the wind, so the eastward
        // separation should be ~ wind speed x time = 10 m/s x 10 s = 100 m.
        var dx = windy.Pos.X - clear.Pos.X;
        Assert.InRange(dx, 80, 120);
    }

    // --- Swept terminal geometry ---------------------------------------------------

    [Fact]
    public void Step_Captures_The_Pre_Step_Position_And_Attitude()
    {
        var a = NewAircraft(heading: 0, bank: 0);
        a.RollAttitude = 0.2;
        a.ClimbRate = 20;
        var oldPos = a.Pos;
        var oldHeading = a.Heading;
        var oldPitch = a.Pitch;
        var oldRoll = a.Roll;

        FlightModel.Step(a, turnCommand: 0.4, climbCommand: 40, rollCommand: 1.0,
            Tick, Weather.Clear(), 0);

        Assert.Equal(oldPos, a.PrevPos);
        Assert.Equal(oldHeading, a.PrevHeading, 9);
        Assert.Equal(oldPitch, a.PrevPitch, 9);
        Assert.Equal(oldRoll, a.PrevRoll, 9);
        Assert.True(a.PrevStateValid);
    }

    [Fact]
    public void Step_Landed_Clears_The_Stale_Swept_State()
    {
        var a = NewAircraft();
        a.Landed = true;
        a.PrevStateValid = true;
        a.PrevPos = new Vec3(1, 2, 3);
        a.PrevHeading = 1.0;
        a.PrevPitch = 0.5;
        a.PrevRoll = 0.25;

        FlightModel.Step(a, turnCommand: 0, climbCommand: 0, rollCommand: 0,
            Tick, Weather.Clear(), 0);

        Assert.False(a.PrevStateValid);
        Assert.Equal(a.Pos, a.PrevPos);
        Assert.Equal(a.Heading, a.PrevHeading, 9);
        Assert.Equal(a.Pitch, a.PrevPitch, 9);
        Assert.Equal(a.Roll, a.PrevRoll, 9);
    }

    [Fact]
    public void Touchdown_In_The_Step_Clears_The_Stale_Swept_State()
    {
        var a = NewAircraft(alt: 1, climb: -50);
        a.Landing = true;
        a.PrevStateValid = true;
        a.PrevPos = new Vec3(1, 2, 3);

        FlightModel.Step(a, turnCommand: 0, climbCommand: -50, rollCommand: 0,
            Tick, Weather.Clear(), 0);

        Assert.True(a.Landed);
        Assert.False(a.PrevStateValid);
        Assert.Equal(a.Pos, a.PrevPos);
        Assert.Equal(a.Heading, a.PrevHeading, 9);
        Assert.Equal(a.Pitch, a.PrevPitch, 9);
        Assert.Equal(a.Roll, a.PrevRoll, 9);
    }

    [Fact]
    public void Crash_In_The_Step_Clears_The_Stale_Swept_State()
    {
        var a = NewAircraft(alt: 1, climb: -50);
        a.PrevStateValid = true;
        a.PrevPos = new Vec3(1, 2, 3);

        FlightModel.Step(a, turnCommand: 0, climbCommand: -50, rollCommand: 0,
            Tick, Weather.Clear(), 0);

        Assert.False(a.Alive);
        Assert.False(a.PrevStateValid);
        Assert.Equal(a.Pos, a.PrevPos);
        Assert.Equal(a.Heading, a.PrevHeading, 9);
        Assert.Equal(a.Pitch, a.PrevPitch, 9);
        Assert.Equal(a.Roll, a.PrevRoll, 9);
    }

    // --- Roll channel --------------------------------------------------------------

    [Fact]
    public void RollCommand_Integrates_Into_The_Roll_Attitude()
    {
        var a = NewAircraft();
        Step(a, 10, roll: 2.0); // 1 s of rolling at 2 rad/s (under the rate limit)
        Assert.InRange(a.RollAttitude, 1.8, 2.2);
        // Roll = bank + attitude; with no turn the bank is ~0, so Roll tracks the attitude.
        Assert.InRange(a.Roll, 1.8, 2.2);
    }

    [Fact]
    public void Roll_Rate_Is_Limited_By_Speed()
    {
        var fast = NewAircraft(speed: 300);
        var slow = NewAircraft(speed: 200);
        Step(fast, 5, roll: 5.0); // 0.5 s, command beyond the limit; the model clamps it
        Step(slow, 5, roll: 5.0);
        // maxRollRate = min(5, 1 + v/100): 4.0 rad/s at 300 m/s vs 3.0 at 200 m/s, so in
        // 0.5 s the faster airframe rolls ~2 rad vs ~1.5 rad (both under π, no wrap).
        Assert.True(fast.RollAttitude > slow.RollAttitude,
            $"Expected the faster airframe to roll further ({fast.RollAttitude:F2} vs {slow.RollAttitude:F2})");
    }

    [Fact]
    public void Damage_Degrades_The_Roll_Rate_The_Bank_Lag_And_The_Hard_G_Ceiling()
    {
        // The damage-agility fix (2026-12-17): a damaged airframe is slower to roll and
        // slower to change bank, and its transient G ceiling no longer cancels against the
        // 13 g cap. The Fencer's MaxG is 8 -> de facto pristine hard ceiling min(14.4, 13)
        // = 13 g; at 40% integrity the structural factor is 0.45 + 0.55*0.4 = 0.67, so the
        // hard ceiling is 13 * 0.67^2 = 5.836 g (not the old ~8.7 g).
        var healthy = NewAircraft(speed: 300, alt: 5_000);
        var wounded = NewAircraft(speed: 300, alt: 5_000, integrity: 0.4);
        var factor = 0.45 + 0.55 * 0.4;
        Assert.Equal(factor, wounded.DamageManeuverFactor, 9);
        Assert.Equal(13.0, healthy.HardMaxG, 9);
        Assert.Equal(13.0 * factor * factor, wounded.HardMaxG, 9);
        Assert.True(wounded.EffectiveMaxG < healthy.EffectiveMaxG,
            "damage must lower the sustained G limit too");

        // Roll attitude: a roll command beyond the cap integrates at maxRollRate * dt; the
        // wounded jet caps at 0.67x the roll rate, so in 0.5 s it rolls ~0.67x as far.
        var healthyRoll = NewAircraft(speed: 300);
        var woundedRoll = NewAircraft(speed: 300, integrity: 0.4);
        Step(healthyRoll, 5, roll: 5.0);
        Step(woundedRoll, 5, roll: 5.0);
        Assert.InRange(woundedRoll.RollAttitude / healthyRoll.RollAttitude, 0.64, 0.70);

        // Bank response: under a hard turn the damaged jet's bank climbs slower (both the
        // longer lag and the smaller roll-rate cap bind) and settles well below the
        // pristine bank. High speed + afterburner keeps hasExcessEnergy true so the hard
        // G ceiling is the bank limit.
        var healthyTurn = NewAircraft(speed: 350, alt: 5_000, ab: true);
        var woundedTurn = NewAircraft(speed: 350, alt: 5_000, ab: true, integrity: 0.4);
        Step(healthyTurn, 3, turn: 10.0);
        Step(woundedTurn, 3, turn: 10.0);
        Assert.True(woundedTurn.Bank < healthyTurn.Bank,
            $"the damaged airframe must bank slower: {woundedTurn.Bank:F2} vs {healthyTurn.Bank:F2} rad");

        // Settle both on the hard-turn command: the damaged jet stays at or below its
        // HardMaxG (5.836 g), nowhere near the pristine 13 g ceiling.
        Step(healthyTurn, 40, turn: 10.0);
        Step(woundedTurn, 40, turn: 10.0);
        var woundedLoad = 1.0 / Math.Cos(woundedTurn.Bank);
        Assert.True(woundedLoad <= woundedTurn.HardMaxG + 1e-3,
            $"the damaged jet pulled {woundedLoad:F2} g past its {woundedTurn.HardMaxG:F2} g ceiling");
        Assert.True(1.0 / Math.Cos(healthyTurn.Bank) > woundedLoad + 1.0,
            "the damaged hard-turn bank should stay well below the pristine one");

        // Speed: the same throttle also settles slower when damaged (the thrust damage
        // ramp and increased drag were already there; this pins the "flies slower" side).
        var healthyFast = NewAircraft(speed: 300, alt: 5_000, throttle: 1.0);
        var woundedFast = NewAircraft(speed: 300, alt: 5_000, throttle: 1.0, integrity: 0.4);
        Step(healthyFast, 100, turn: 0);
        Step(woundedFast, 100, turn: 0);
        Assert.True(woundedFast.Airspeed < healthyFast.Airspeed - 10.0,
            $"the damaged jet should fly slower: {woundedFast.Airspeed:F1} vs {healthyFast.Airspeed:F1} m/s");
    }

    [Fact]
    public void RollAttitude_Self_Rights_When_The_Pilot_Stops_Rolling()
    {
        var a = NewAircraft();
        Step(a, 10, roll: 2.0); // roll to ~2 rad
        Assert.True(a.RollAttitude > 1.5, $"Expected the aircraft to have rolled, got {a.RollAttitude:F2}");
        Step(a, 50, roll: 0);   // 5 s with no roll command
        Assert.True(Math.Abs(a.RollAttitude) < 0.1,
            $"Expected the stability augmentation to right the airframe, got {a.RollAttitude:F2}");
    }

    [Fact]
    public void RollAccum_Counts_A_Full_Roll_While_RollAttitude_Wraps()
    {
        var a = NewAircraft();
        // ~4 s of continuous right roll at 300 m/s (maxRollRate ~4 rad/s): more than 2π.
        Step(a, 40, roll: 2.0);
        Assert.True(a.RollAccum > 2 * Math.PI,
            $"Expected a full 360° roll to accumulate, got {a.RollAccum * 180 / Math.PI:F0}°");
        Assert.Equal(MathUtil.WrapAngle(a.RollAccum), a.RollAttitude, 6);
        // Releasing the roll self-rights RollAttitude without unwinding RollAccum.
        var before = a.RollAccum;
        Step(a, 20, roll: 0);
        Assert.Equal(before, a.RollAccum);
        Assert.True(Math.Abs(a.RollAttitude) < 0.1, $"Expected the wings to self-right, got {a.RollAttitude:F2}");
    }

    [Fact]
    public void Inverted_Flight_Flips_The_Climb_Authority()
    {
        var upright = NewAircraft(alt: 8_000);
        var inverted = NewAircraft(alt: 8_000);
        inverted.RollAttitude = Math.PI; // wings inverted: lift points down
        Step(upright, 1, climb: 100);
        Step(inverted, 1, climb: 100);
        Assert.True(upright.ClimbRate > 0,
            $"Expected the upright aircraft to climb, got {upright.ClimbRate:F1} m/s");
        Assert.True(inverted.ClimbRate < 0,
            $"Expected the inverted aircraft to descend on a climb command, got {inverted.ClimbRate:F1} m/s");
    }

    // --- Helpers -----------------------------------------------------------------

    [Fact]
    public void AirDensity_Falls_With_Altitude()
    {
        Assert.Equal(FlightModel.SeaLevelDensity, FlightModel.AirDensity(0), 6);
        Assert.True(FlightModel.AirDensity(8_500) < FlightModel.AirDensity(0),
            "Density should fall with altitude");
        // At one scale height (8.5 km) the density is e^-1 of sea level.
        var expected = FlightModel.SeaLevelDensity / Math.E;
        Assert.Equal(expected, FlightModel.AirDensity(8_500), 3);
    }
}
