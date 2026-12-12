using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// The swept proximity fuse and the terminal-Pk model: a fast missile cannot tunnel
/// through the target, miss-distance lethality, the IR rear-hemisphere boost, and
/// the catalogs' lethal radii (J1).
/// </summary>
public class WeaponsTerminalPkTests
{
    // --- Proximity fuse (swept) --------------------------------------------------

    [Fact]
    public void Proximity_Fuse_Detonates_When_The_Missile_Reaches_The_Target()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 500, 8_000)); // 500 m ahead
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        var m = Assert.Single(sim.Missiles);

        // The missile moves ~72 m per tick against an 18 m fuse; the swept fuse must
        // catch the pass even though the missile ends up outside the fuse on a tick.
        for (var i = 0; i < 20 && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);

        Assert.Equal(MissileState.Dead, m.State); // the proximity fuse must have detonated
    }

    // --- Terminal Pk (T2.2: miss-distance lethality) ------------------------------
    // The terminal Pk is a function of the miss distance and the warhead's lethal radius
    // (Pk = L²/(L² + d²) × base Pk × weather, plus an IR rear-hemisphere factor), not a
    // flat coin flip. These tests pin the shape of that function: monotonic in the miss
    // distance, 1.0 at a 0 m miss, 0.5 at one lethal radius.

    /// <summary>
    /// A missile of <paramref name="type"/> placed exactly <paramref name="missDistance"/>
    /// from a target, with the target→missile direction at <paramref name="aspectAngle"/>
    /// relative to the target's nose (0 = dead ahead, π = directly behind). The placement
    /// is what <see cref="WeaponsSystem.IrRearHemisphereFactor"/> sees.
    /// </summary>
    private static (Missile m, Aircraft t) TerminalPair(
        BattleSimulation sim, MissileType type, double missDistance,
        double targetHeading = 0, double aspectAngle = 0)
    {
        var t = NewAircraft(sim, Faction.Red, new Vec3(0, 0, 8_000), heading: targetHeading);
        var dir = Vec3.FromHeading(targetHeading + aspectAngle);
        var m = new Missile(sim.NextId())
        {
            Type = type,
            LauncherId = -1,
            Faction = Faction.Blue,
            TargetId = t.Id,
            Pos = t.Pos + dir * missDistance,
            Vel = dir * -type.Speed,
        };
        return (m, t);
    }

    [Fact]
    public void TerminalPk_Is_Monotonic_In_Miss_Distance()
    {
        var sim = NewSim(); // clear weather → MissileFactor 1.0
        var type = MissileTypes.Sarh; // radar-guided → no aspect factor
        var prev = double.MaxValue;
        // Distinct: the declared lethal radius (T2.2(c)) may coincide with a fixed value.
        foreach (var d in new[] { 0.0, 2.0, 5.0, 10.0, type.EffectiveLethalRadius, 20.0, 30.0, 50.0 }
            .Distinct().OrderBy(x => x))
        {
            var (m, t) = TerminalPair(sim, type, d);
            var pk = sim.Weapons.TerminalPk(m, t, d);
            Assert.True(pk < prev,
                $"Expected Pk to fall as the miss distance grows (d={d:F1} m: {pk:F4} was not < {prev:F4})");
            prev = pk;
        }
    }

    [Fact]
    public void A_Zero_Miss_Yields_The_Base_Pk()
    {
        var sim = NewSim(); // clear weather → MissileFactor 1.0
        foreach (var type in new[] { MissileTypes.Sarh, MissileTypes.Ir })
        {
            var (m, t) = TerminalPair(sim, type, 0.0); // the missile on top of the target
            var pk = sim.Weapons.TerminalPk(m, t, 0.0);
            Assert.True(Math.Abs(pk - type.Pk) < 1e-9,
                $"Expected a 0 m miss to yield the base Pk for {type.Name} (got {pk:F4})");
        }
    }

    [Fact]
    public void Pk_Is_Half_At_One_Lethal_Radius()
    {
        var sim = NewSim();
        var type = MissileTypes.Sarh; // the geometry term is 0.5 at one lethal radius, whatever it is
        var d = type.EffectiveLethalRadius;
        var (m, t) = TerminalPair(sim, type, d);
        Assert.Equal(0.5 * type.Pk, sim.Weapons.TerminalPk(m, t, d), 9);
    }

    [Fact]
    public void A_25m_Miss_With_A_15m_Lethal_Radius_Is_A_Miss()
    {
        // The roadmap acceptance case: a 25 m miss against a 15 m lethal radius.
        var sim = NewSim();
        var type = new MissileType
        {
            Name = "Test ARH", FoxNumber = 3, IsRadarGuided = true,
            Speed = 1_500, MaxRange = 30_000, LaunchRange = 18_000, LockRange = 18_000,
            MaxAspect = 1.0, MaxTurnG = 35, Pk = 0.8, Proximity = 25, LethalRadius = 15,
            SeekerRange = 20_000, SeekerError = 30,
        };
        var (m, t) = TerminalPair(sim, type, 25);
        var pk = sim.Weapons.TerminalPk(m, t, 25);
        // 15²/(15²+25²) = 225/850 ≈ 0.265 → well below the base Pk: a miss, not a kill.
        Assert.Equal(0.8 * 225.0 / 850.0, pk, 3);
        Assert.True(pk < 0.35 * type.Pk, $"Expected a 25 m miss to be a miss (Pk {pk:F3})");
    }

    [Fact]
    public void Ir_Rear_Aspect_Boosts_The_Terminal_Pk()
    {
        // An IR missile approaching from behind the target has a clear view of the
        // high-IR-signature tail/engines — a rear-aspect shot is a good kill.
        var sim = NewSim();
        var type = MissileTypes.Ir;
        const double d = 10;
        var (front, frontTarget) = TerminalPair(sim, type, d, aspectAngle: 0);      // dead ahead
        var (rear, rearTarget) = TerminalPair(sim, type, d, aspectAngle: Math.PI);  // directly behind
        var frontPk = sim.Weapons.TerminalPk(front, frontTarget, d);
        var rearPk = sim.Weapons.TerminalPk(rear, rearTarget, d);
        Assert.True(rearPk > frontPk, $"Expected the rear-aspect shot to be a better kill (rear {rearPk:F3} ≤ front {frontPk:F3})");
        Assert.Equal(1.25 * frontPk, rearPk, 9);
    }

    [Fact]
    public void Radar_Missiles_Are_Aspect_Insensitive()
    {
        var sim = NewSim();
        var type = MissileTypes.Sarh;
        const double d = 10;
        var (front, frontTarget) = TerminalPair(sim, type, d, aspectAngle: 0);
        var (rear, rearTarget) = TerminalPair(sim, type, d, aspectAngle: Math.PI);
        Assert.Equal(
            sim.Weapons.TerminalPk(front, frontTarget, d),
            sim.Weapons.TerminalPk(rear, rearTarget, d), 9);
    }

    [Fact]
    public void Bad_Weather_Degrades_The_Terminal_Pk()
    {
        var sim = NewSim(weather: new Weather { Precipitation = 1.0, CloudCover = 1.0 });
        // MissileFactor = 1 − 0.4·precip − 0.2·cloud = 0.4 in a full storm.
        var type = MissileTypes.Sarh;
        var (m, t) = TerminalPair(sim, type, 0.0);
        Assert.Equal(0.4 * type.Pk, sim.Weapons.TerminalPk(m, t, 0.0), 9);
    }

    [Fact]
    public void EffectiveLethalRadius_Defaults_To_70pct_Of_The_Fuse_Radius()
    {
        // The built-ins all declare a lethal radius (T2.2(c)), so the default is exercised
        // with a type that does not.
        var undeclared = new MissileType
        {
            Name = "NoLethal", FoxNumber = 1, IsRadarGuided = false,
            Speed = 850, MaxRange = 28_000, LaunchRange = 8_000, LockRange = 4_000,
            MaxAspect = 1.2, MaxTurnG = 45, Pk = 0.95, Proximity = 18,
            SeekerRange = 4_000, SeekerError = 15,
        };
        Assert.Equal(18 * 0.7, undeclared.EffectiveLethalRadius, 9); // proximity 18, none declared
        var declared = new MissileType
        {
            Name = "Test", FoxNumber = 3, IsRadarGuided = true,
            Speed = 1_500, MaxRange = 30_000, LaunchRange = 18_000, LockRange = 18_000,
            MaxAspect = 1.0, MaxTurnG = 35, Pk = 0.8, Proximity = 25, LethalRadius = 15,
            SeekerRange = 20_000, SeekerError = 30,
        };
        Assert.Equal(15, declared.EffectiveLethalRadius, 9); // the declared value wins
    }
}
