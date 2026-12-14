using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// G3 - mass as state. The unit's contract, in one line: fuel is weight, not a timer.
/// These tests pin the three legs of that claim:
/// <list type="bullet">
/// <item><b>The mass identity.</b> <see cref="Aircraft.Mass"/> is derived - baseline mass
/// minus the burnt fuel minus the spent stores - so it falls with the burn *exactly*, and
/// at t = 0 (full tank, clean racks) it equals the model's baseline mass to the kilogram
/// (the anchor that keeps the G4 envelope checks green at the start of every battle).</item>
/// <item><b>The TSFC burn.</b> Burn is thrust-driven (kg/s = TSFC x thrust), calibrated so
/// the reference condition - full throttle at military power, sea level; props: full shaft
/// power - burns exactly the old flat <c>fuelBurn</c> rate (the pacing-preserving
/// derivation). The shape follows the engine: jets ride throttle/√ρ/damage/AB through the
/// live thrust, props ride shaft power x throttle with no altitude falloff.</item>
/// <item><b>The acceptance.</b> A jet on bingo fuel out-turns the full-fuel one - the
/// sustained and instantaneous turn limits both read the live mass, so the lighter
/// airframe holds more G on the same wing. Stores join in: spending a rack sheds its
/// weight (<see cref="Loadout.SpentStoreMass"/>) and its drag area
/// (<see cref="Loadout.StoreDragArea"/>), so a weapons-emptied jet turns better still.</item>
/// </list>
/// </summary>
public class MassAsStateTests
{
    private const double Tick = 0.1;

    /// <summary>A Fencer (the shipped jet fixture) in a clean state; fuel defaults to a full tank.</summary>
    private static Aircraft NewJet(double fuel, double speed = 200, double alt = 5_000,
        double throttle = 1.0, bool ab = false, Loadout? loadout = null) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Blue,
        Model = TestData.Fencer(),
        Loadout = loadout ?? new Loadout(),
        Pos = new Vec3(0, 0, alt),
        Speed = speed,
        Throttle = throttle,
        Afterburner = ab,
        Fuel = fuel,
        EngineOn = true,
    };

    /// <summary>A Spitfire (the shipped prop fixture) in a clean state; fuel defaults to a full tank.</summary>
    private static Aircraft NewProp(double fuel, double speed = 150, double alt = 100,
        double throttle = 1.0) => new(1)
    {
        Callsign = "Test",
        Faction = Faction.Red,
        Model = TestData.Spitfire(),
        Loadout = new Loadout(),
        Pos = new Vec3(0, 0, alt),
        Speed = speed,
        Throttle = throttle,
        Fuel = fuel,
        EngineOn = true,
    };

    private static void Step(Aircraft a, int ticks, double turn = 0)
    {
        for (var i = 0; i < ticks; i++)
            FlightModel.Step(a, turn, 0, 0, Tick, Weather.Clear(), 0);
    }

    // --- The mass identity -----------------------------------------------------------

    [Fact]
    public void Full_Tank_Keeps_The_Baseline_Mass()
    {
        // The t = 0 anchor: Mass is the baseline mass at full fuel + default loadout, so
        // a full-tank airframe weighs exactly its model's mass. This is what keeps the
        // G4 envelope checks (calibrated on the published figures) green at battle start.
        var jet = NewJet(TestData.Fencer().FuelCapacity);
        var prop = NewProp(TestData.Spitfire().FuelCapacity);
        Assert.Equal(jet.Model.Mass, jet.Mass, 9);
        Assert.Equal(prop.Model.Mass, prop.Mass, 9);
    }

    [Fact]
    public void Mass_Falls_With_The_Burn_Exactly()
    {
        // The identity: every kilogram burnt leaves the airframe - Δmass = Δfuel, to the
        // gram, over a sustained burn. (Empty racks: no store spend to confound it.)
        var a = NewJet(TestData.Fencer().FuelCapacity - 500, speed: 250, alt: 5_000);
        var fuel0 = a.Fuel;
        var mass0 = a.Mass;
        Step(a, 500); // 50 s of full throttle
        var burnt = fuel0 - a.Fuel;
        Assert.True(burnt > 0, "Expected the burn to consume fuel");
        Assert.Equal(burnt, mass0 - a.Mass, 6);
        Assert.True(a.Mass < a.Model.Mass,
            $"Expected the burnt airframe to be lighter than baseline, {a.Mass:F1} vs {a.Model.Mass:F1}");
    }

    // --- The TSFC burn ----------------------------------------------------------------

    [Fact]
    public void Reference_Condition_Burn_Matches_The_Established_Rate()
    {
        // The pacing-preserving derivation: the reference condition (full throttle at
        // military power, sea level; props: full shaft power) burns exactly the old flat
        // fuelBurn rate the calibration was derived from - Fencer 0.85 kg/s, Spitfire
        // 1.0 kg/s. The 4-decimal tsfc rounding leaves a sub-0.1% residue.
        var jet = NewJet(TestData.Fencer().FuelCapacity);
        Assert.InRange(jet.MilitaryFuelFlow, 0.85 * 0.995, 0.85 * 1.005);
        var prop = NewProp(TestData.Spitfire().FuelCapacity);
        Assert.InRange(prop.MilitaryFuelFlow, 1.0 * 0.995, 1.0 * 1.005);

        // And the live burn matches the reference at the reference condition: one tick at
        // 100 m, full throttle, military power burns MilitaryFuelFlow scaled by the live
        // density factor. (Clear weather's sea-level density is temperature-derived -
        // 1.225*273.15/288.15 ~ 1.161 - so the constant's sea level is not the atmosphere
        // the jet actually sits in; the test follows the real one.)
        var seaJet = NewJet(TestData.Fencer().FuelCapacity, alt: 100);
        var w = Weather.Clear();
        var densityFactor = Math.Sqrt(FlightModel.AirDensity(100, w.SeaLevelDensity) / FlightModel.SeaLevelDensity);
        var fuelBefore = seaJet.Fuel;
        Step(seaJet, 1);
        var actual = (fuelBefore - seaJet.Fuel) / Tick;
        Assert.Equal(seaJet.MilitaryFuelFlow * densityFactor, actual, 6);
    }

    [Fact]
    public void Jet_Burn_Is_Proportional_To_Throttle()
    {
        // Thrust carries the throttle linearly, so the burn does too: one tick at half
        // throttle burns exactly half of what full throttle burns (identical state apart
        // from the throttle - the 0.5 scaling is exact in IEEE arithmetic).
        var full = NewJet(1_000);
        var half = NewJet(1_000, throttle: 0.5);
        var fuelFull = full.Fuel;
        var fuelHalf = half.Fuel;
        Step(full, 1);
        Step(half, 1);
        var burnFull = fuelFull - full.Fuel;
        var burnHalf = fuelHalf - half.Fuel;
        Assert.True(burnFull > 0, "Expected a burn at full throttle");
        Assert.Equal(burnFull, burnHalf * 2, 9);
    }

    [Fact]
    public void Afterburner_Burn_Scales_With_Thrust_Ratio_And_The_Tsfc_Factor()
    {
        // The AB penalty is multiplicative on top of the thrust the reheat actually
        // produces: burn(AB)/burn(mil) = (MaxThrust/MilitaryThrust) x AfterburnerTsfcFactor.
        // One tick, identical state - the ratio is the model's own arithmetic, pinned exactly.
        var m = TestData.Fencer();
        var mil = NewJet(1_000, ab: false);
        var ab = NewJet(1_000, ab: true);
        var milFuel = mil.Fuel;
        var abFuel = ab.Fuel;
        Step(mil, 1);
        Step(ab, 1);
        var expected = (m.MaxThrust / m.MilitaryThrust) * FlightModel.AfterburnerTsfcFactor;
        Assert.Equal(expected, (abFuel - ab.Fuel) / (milFuel - mil.Fuel), 9);
        Assert.True(FlightModel.AfterburnerTsfcFactor > 1.0,
            "The reheat must cost fuel beyond the thrust it adds");
    }

    [Fact]
    public void Prop_Burn_Scales_With_Throttle_And_Holds_With_Altitude()
    {
        // Props burn shaft power x throttle - linear in throttle (one tick, exact), and
        // with *no* density factor: the supercharged engine holds its rated power with
        // altitude (the documented divergence from the old blanket 0.55+0.45ρr factor).
        var sea = NewProp(1_000, alt: 100);
        var high = NewProp(1_000, alt: 8_000);
        var half = NewProp(1_000, alt: 100, throttle: 0.5);
        var seaFuel = sea.Fuel;
        var highFuel = high.Fuel;
        var halfFuel = half.Fuel;
        Step(sea, 1);
        Step(high, 1);
        Step(half, 1);
        Assert.Equal(seaFuel - sea.Fuel, highFuel - high.Fuel, 9); // altitude-invariant
        Assert.Equal(seaFuel - sea.Fuel, (halfFuel - half.Fuel) * 2, 9); // throttle-linear
    }

    // --- The acceptance: bingo fuel turns better --------------------------------------

    [Fact]
    public void Bingo_Fuel_Jet_Turns_Measurably_Better_Than_The_Full_Fuel_One()
    {
        // G3's acceptance, in the plan's words: "a bingo-fuel jet turns measurably
        // better". Two identical Fencers at the same speed and altitude - one full, one
        // on half a tank (1 600 kg lighter, ~17%). The turn limits read the *live* mass:
        //
        //  - Sustained (200 m/s, 5 km): the thrust-limited load rises with 1/m^2 - the
        //    lighter jet holds ~7.5 G against the full jet's ~6.2 G (both under the 8 G
        //    cap, so the margin is the physics, not the clip). The sustained turn rate
        //    follows: measurably higher, > 5% expected with room to spare.
        //  - Instantaneous (150 m/s, below the corner speed for the hard limit): the
        //    AoA-limited regime - the wing holds ClMax*qS/(mg) regardless of thrust, so
        //    the lighter airframe pulls proportionally more (n ∝ 1/m, ~+20%).
        //  - Dynamic: the same hard-turn command converges to the lighter jet's higher
        //    sustained bank (3 s >> the 0.15 s bank-easing lag, so both are at their caps).
        var m = TestData.Fencer();
        var full = NewJet(m.FuelCapacity, speed: 200);
        var half = NewJet(m.FuelCapacity / 2, speed: 200);
        Assert.True(half.Mass < full.Mass, "Sanity: the burnt jet is lighter");

        Assert.True(half.SustainedTurnRate > full.SustainedTurnRate * 1.05,
            $"Bingo-fuel sustained turn should beat the full tank by > 5%: " +
            $"half {half.SustainedTurnRate:F3} vs full {full.SustainedTurnRate:F3} rad/s");

        var instFull = NewJet(m.FuelCapacity, speed: 150);
        var instHalf = NewJet(m.FuelCapacity / 2, speed: 150);
        Assert.True(instHalf.InstantaneousTurnRate > instFull.InstantaneousTurnRate * 1.05,
            $"Below the corner speed the lighter wing should hold more G: " +
            $"half {instHalf.InstantaneousTurnRate:F3} vs full {instFull.InstantaneousTurnRate:F3} rad/s");

        Step(full, 30, turn: 2.0);
        Step(half, 30, turn: 2.0);
        Assert.True(Math.Abs(half.Bank) > Math.Abs(full.Bank),
            $"The sustained bank should be deeper on the lighter airframe: " +
            $"half {half.Bank * 57.2958:F1}° vs full {full.Bank * 57.2958:F1}°");
    }

    // --- Stores: weight and drag --------------------------------------------------------

    [Fact]
    public void Spent_Stores_Shed_Weight_And_Drag()
    {
        // The rack's worth: a declared-CdA store (AIM-120D: cd0 x referenceArea) and a
        // no-aero store (CBU-87: the fallback drag area) both weigh and drag while
        // carried; spending one sheds its mass (Consume -> SpentStoreMass) and stops its
        // drag contribution. An empty-rack consume is a no-op; a type with no launchMass
        // falls back to the defensive store mass.
        var cat = TestData.MissileCatalog();
        var amraam = cat.Find("AIM-120D")!;
        var cbu = cat.Find("CBU-87")!;
        Assert.True(amraam.LaunchMass > 0 && cbu.LaunchMass > 0,
            "The shipped stores carry sourced launch masses (G3)");

        var loadout = new Loadout().WithMissile(amraam, 4).WithMissile(cbu, 2);
        var declaredCdA = amraam.Cd0 * amraam.ReferenceArea;
        Assert.Equal(4 * declaredCdA + 2 * Loadout.FallbackStoreDragAreaM2,
            loadout.StoreDragArea, 9);

        var jet = NewJet(TestData.Fencer().FuelCapacity, loadout: loadout);
        var baseline = jet.Model.Mass; // the racks' weight is baked into the baseline
        Assert.Equal(baseline, jet.Mass, 9); // clean racks: nothing spent yet

        loadout.Consume(amraam);
        Assert.Equal(amraam.LaunchMass, loadout.SpentStoreMass, 9);
        Assert.Equal(baseline - amraam.LaunchMass, jet.Mass, 9); // the weight left
        Assert.Equal(3 * declaredCdA + 2 * Loadout.FallbackStoreDragAreaM2,
            loadout.StoreDragArea, 9); // and so did the drag

        loadout.Consume(cbu);
        Assert.Equal(amraam.LaunchMass + cbu.LaunchMass, loadout.SpentStoreMass, 9);
        Assert.Equal(3 * declaredCdA + Loadout.FallbackStoreDragAreaM2,
            loadout.StoreDragArea, 9);

        // Empty the AMRAAM rack, then verify the exhausted consume is a no-op.
        for (var i = 0; i < 3; i++) loadout.Consume(amraam);
        var spent = loadout.SpentStoreMass;
        loadout.Consume(amraam);
        Assert.Equal(spent, loadout.SpentStoreMass, 9);
        Assert.Equal(0, loadout.Count(amraam));

        // The defensive floor: a store with no launchMass still sheds weight when spent.
        // (Consume matches the type by reference - hold one instance, as the sim does.)
        var legacyType = MissileTestTypes.LegacyType();
        var legacy = new Loadout().WithMissile(legacyType, 1);
        legacy.Consume(legacyType);
        Assert.Equal(Loadout.FallbackStoreMassKg, legacy.SpentStoreMass, 9);
    }

    [Fact]
    public void Cloned_Loadout_Carries_The_Spent_Mass()
    {
        // The pilots clone before spending (CountermeasuresLoadout discipline): the clone
        // must carry the spent-store mass, or a jet that re-clones would regain weight.
        var cat = TestData.MissileCatalog();
        var amraam = cat.Find("AIM-120D")!;
        var loadout = new Loadout().WithMissile(amraam, 2);
        loadout.Consume(amraam);
        var clone = loadout.Clone();
        Assert.Equal(loadout.SpentStoreMass, clone.SpentStoreMass, 9);
        Assert.Equal(1, clone.Count(amraam));
    }
}