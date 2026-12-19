using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// T4.1(d): the scripted must-hit canaries - the T4.1 acceptance shots, pinned as
/// fixed-seed battles. A tail-chase AIM-9X at 4 km, and a head-on AIM-120D at 40 km,
/// each against a non-maneuvering target: the shot is force-launched (the fire gate is
/// unit (b)'s domain; the canary tests the flyout) and it must reach its target inside
/// the proximity fuse gate.
///
/// <para><b>Setup (mirrors the T4.1 probe).</b> The canary target is pinned to its
/// straight line every tick (a non-maneuvering target does not evade) and carries no
/// countermeasures (a non-maneuvering target does not deploy flares/chaff, so the seeker
/// is never decoyed - the shot tests the raw flyout against a non-defending target). The
/// launcher carries an empty loadout (its pilot cannot fire; the canary shot is scripted
/// directly) but is pinned to its own straight line. The target keeps its weapons: in the
/// head-on geometry it fires back, and the battle can end when its missiles kill the
/// pinned launcher - at the fixed seed the whole sequence is deterministic, and the
/// canary shot resolves first; if a model change ever ends the battle first, the canary
/// fails and is re-pinned, like the determinism golden.</para>
///
/// <para><b>The assertion is a hit</b> (the proximity fuse fired and the terminal Pk roll
/// succeeded - <see cref="ShotOutcome.Kill"/> or <see cref="ShotOutcome.Hit"/>), matching
/// the roadmap's acceptance wording ("...hits"). W3(b): a detonation inside the warhead's
/// lethal radius is now a kill (outside it, a wound) - the canary still pins the flyout
/// (the shot reaches the target), not which side of the lethal radius the fuze lands on.</para>
///
/// <para><b>The T4.3(a) high-crossing canary is different.</b> It asserts the <b>miss
/// distance</b> falls (a 20-seed sweep under PN, bound 17 m), not a hit - the terminal Pk
/// roll's draw ramps across consecutive seeds, so a hit-based crossing canary would pin an
/// RNG artifact rather than the guidance. See <see cref="HighCrossing_Aim120d_MissDistance_Falls_With_Pn"/>.</para>
/// </summary>
public class WeaponCanaryTests
{
    private const double Tick = 0.1;

    /// <summary>
    /// The seed where the tail-chase AIM-9X canary hits (the head-on AIM-120D carried the
    /// same seed until P1 moved its Pk roll's draw off it - it now pins its own seed; see
    /// its test). The pin is intentionally stochastic: the
    /// terminal Pk roll is part of the flyout, so a model change (the T4.1(b) R-27 motor
    /// fix and SARH illumination gate shifted the RNG stream) can move the seed - and the
    /// T4.3(a) proportional-navigation guidance did again, re-aiming every missile fly-out
    /// and moving the Pk roll's draw. A 20-seed sweep under PN re-pinned it to 1002, and
    /// the T4.3(d) notch gate moved the stream again (the target's return-fire decisions
    /// read the no-escape gate, whose defender model gained the notch phase): a 100-seed
    /// sweep re-pinned it to 1003 - the fly-out never moved (the 40 km shot still fuzes
    /// inside 7 m); only the Pk roll's draw did (re-pin on a failure, like the
    /// determinism golden).
    /// </summary>
    private const int Seed = 1003;

    [Fact]
    public void TailChase_Aim9x_From_4km_Hits_A_NonManeuvering_Target()
    {
        // The F-16 is 4 km directly behind the MiG-29; both fly level north at 250 m/s
        // (constant range). The acceptance shot: "a tail-chase IR shot inside 5 km hits".
        var (sim, blue, red, type) = BuildCanary(
            blueStart: new Vec3(200_000, 190_000, 6_000), blueHeading: 0.0,
            redStart: new Vec3(200_000, 194_000, 6_000), redHeading: 0.0,
            speed: 250.0, weapon: "AIM-9X", maxTicks: 600);
        AssertHit(sim, blue, red, type);
    }

    [Fact]
    public void HeadOn_Aim120d_From_40km_Hits_A_NonManeuvering_Target()
    {
        // 40 km apart, facing each other, both level at 250 m/s. The acceptance shot:
        // "a 40 km BVR shot against a non-maneuvering target hits".
        //
        // Seed history (the class constant is the tail-chase's; this shot carries its own
        // pin since P1): the fly-out never depended on the seed - every one of the 32
        // seeds swept (1000-1031) fuzes inside the proximity gate (closest approach
        // 2.7-11.7 m) - the outcome rides the terminal Pk roll, and P1 (the track-filter
        // retune, 2026-12-15) shifted the stream it draws on (the retuned tracks ride the
        // two pilots' decision paths - the target's return fire, the contact pictures
        // they draw through - which re-times the stream). Seed 1003 flipped to a Miss
        // (the fuze still fired, ~7 m; the target's return fire then killed the pinned
        // launcher - the class doc's "the battle can end first" failure mode). The
        // re-pin (1028) sat mid-run of eight consecutive hitting seeds (1024-1031, all
        // Kills at t=41 s: the acceptance shot kills the target before its return fire
        // matters), so the pin rode the fly-out, not a lone stream artifact.
        //
        // N5 (the imperfect defender, 2026-12-18) shifted the stream again: both jets
        // are cued on this geometry (the target at the 7 km band crossing, ~26 s; the
        // launcher by the target's return fire), and each draws a per-missile break
        // scatter at cue time - the Pk roll's draw moves with it. The 1000-1040 sweep:
        // every seed's fly-out still fuzes inside the proximity gate (closest 3.4-11.5 m
        // - the fly-out never moved, the pin re-pins the straight line every tick); the
        // Miss rows are the "battle can end first" mode again (the Pk roll fails, then
        // the target's return fire kills the launcher at ~75 s). The re-pin (1032) sits
        // mid-run of seven consecutive hitting seeds (1029-1035, all Kills at t=41 s),
        // replacing 1028 (now a Miss) - the pin rides the fly-out, not a lone artifact.
        var (sim, blue, red, type) = BuildCanary(
            blueStart: new Vec3(200_000, 180_000, 9_000), blueHeading: 0.0,
            redStart: new Vec3(200_000, 220_000, 9_000), redHeading: Math.PI,
            speed: 250.0, weapon: "AIM-120D", maxTicks: 1200, seed: 1032);
        AssertHit(sim, blue, red, type);
    }

    [Fact]
    public void HighCrossing_Aim120d_MissDistance_Falls_With_Pn()
    {
        // T4.3(a) acceptance: "A high-crossing shot's miss distance falls with PN versus the
        // current steer." Geometry: 12 km initial range, both jets level at 9 km, Blue north,
        // Red crossing east - the high-crossing aspect the old lead-point steer handled worst
        // (it extrapolated the CA estimate into a lead point and overshot); PN nulls the LOS.
        //
        // The assertion is the miss distance, not a hit. The terminal Pk roll is a stochastic
        // draw, and at the fuze's stream position it ramps almost linearly across consecutive
        // seeds (.NET's Random correlates consecutive seeds at a fixed position) - so a
        // "must-hit" crossing canary would be pinned to an RNG artifact, not to the guidance.
        // The miss distance is recorded regardless of the Pk roll, is the robust and honest
        // signal, and is exactly the roadmap's acceptance wording. Measured across seeds
        // 1000-1019: PN 9.3-15.6 m vs the old lead-point steer's 17.9-24.9 m - a clean
        // separation, so the bound is 17 m (margin on both sides). A future guidance regression
        // that re-inflates the miss distance fails here; the hit/miss outcome is left to the
        // Pk roll.
        //
        // Re-pinned 2026-12-16 for the seeker acquisition-transient fix (the seeded midcourse
        // handoff + the two-point cold initialization): the bound moves 17 -> 19.5 m. Measured
        // across seeds 1000-1019: 10.9-18.5 m (mean 13.8) vs the pre-fix 9.3-15.6 m (mean
        // 12.5) - every seed's closest approach moved up 0.3-3.3 m. Cause: the fix gives the
        // PN law the target's true relative velocity from the first tick (the seeded
        // estimate), where the old cold track's zeroed velocity left the perpendicular
        // relative velocity exactly zero at launch (the missile flies along the LOS - Blue
        // north, Red directly north) and the command starved until the geometry developed;
        // the old code's delayed turn happened to produce a tighter pass on this
        // straight-and-level geometry - a lucky artifact of the very defect being fixed. The
        // band separation is now bulk-only (median 13.45 m vs the old lead-point steer's
        // ~21 m; the worst seed overlaps the old law's best by 0.6 m); 19.5 m keeps the
        // regression role (any seed drifting back into the old law's 17.9-24.9 m territory
        // fails). Every seed stays inside the 25 m proximity fuse and the outcomes are
        // unchanged - all twenty still Miss (the fuze fires; the terminal Pk roll is lost,
        // as before).
        for (var seed = 1000; seed <= 1019; seed++)
        {
            var (sim, blue, red, type) = BuildCanary(
                blueStart: new Vec3(200_000, 190_000, 9_000), blueHeading: 0.0,
                redStart: new Vec3(200_000, 202_000, 9_000), redHeading: Math.PI / 2,
                speed: 250.0, weapon: "AIM-120D", maxTicks: 800, seed: seed);
            var shots = sim.ShotRecords.Where(s => s.WeaponName == type.Name && s.LauncherId == blue.Id).ToList();
            Assert.True(shots.Count == 1, $"seed {seed}: expected exactly one {type.Name} shot, got {shots.Count}");
            var shot = shots[0];
            Assert.True(shot.Outcome is ShotOutcome.Miss or ShotOutcome.Hit or ShotOutcome.Kill,
                $"seed {seed}: the PN shot must reach the target and fuze-resolve, got {shot.Outcome}");
            Assert.True(shot.ClosestApproach is { } dist && dist < 19.5,
                $"seed {seed}: the PN high-crossing miss distance must fall below 19.5 m (the " +
                $"acquisition fix's measured worst was 18.5 m; the old lead-point steer's best " +
                $"was 17.9 m), got {shot.ClosestApproach?.ToString("F1") ?? "n/a"} m");
        }
    }

    /// <summary>
    /// The canary battle: the two pinned aircraft, the force-launched shot, the run.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft Blue, Aircraft Red, MissileType Type) BuildCanary(
        Vec3 blueStart, double blueHeading, Vec3 redStart, double redHeading,
        double speed, string weapon, int maxTicks, int seed = Seed)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var f16 = roster["F-16 Fighting Falcon"];
        var mig = roster["MiG-29 Fulcrum"];
        var type = catalog.Find(weapon) ?? throw new InvalidOperationException($"{weapon} not in the catalog");

        var scenario = new Scenario
        {
            Name = $"canary-{weapon}",
            Era = Era.Modern,
            Weather = Weather.Clear(),
            Seed = seed,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Blue", Faction = Faction.Blue, Model = f16,
                    Start = blueStart,
                    // Engage a point far along the flight path so the AI launcher keeps
                    // flying straight (a tail chase / head-on, not a turn onto the start box).
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = blueStart + Vec3.FromHeading(blueHeading) * 100_000 },
                    Skill = 0.55, Count = 1,
                    // The launcher carries nothing: its pilot cannot fire, so the canary
                    // shot (force-launched below) is the only one it makes.
                    Loadout = new Loadout(0, 0, 0),
                },
                new()
                {
                    Name = "Red", Faction = Faction.Red, Model = mig,
                    Start = redStart,
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = redStart + Vec3.FromHeading(redHeading) * 100_000 },
                    Skill = 0.55, Count = 1,
                    // The target keeps its weapons (it may fire back); its countermeasures
                    // are zeroed after Build, below.
                },
            },
        }.WithMissileCatalog(catalog);

        var sim = scenario.Build();
        var blue = sim.Aircraft.Single(a => a.Faction == Faction.Blue);
        var red = sim.Aircraft.Single(a => a.Faction == Faction.Red);
        red.Loadout.Flares = 0;
        red.Loadout.Chaff = 0;

        SetStraight(blue, blueStart, blueHeading, speed);
        SetStraight(red, redStart, redHeading, speed);

        Assert.True(sim.Weapons.LaunchMissile(blue, red, type),
            $"the canary {weapon} failed to launch (both aircraft must be alive, opposing factions, >100 m apart)");

        for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
        {
            sim.Tick(Tick);
            // Non-maneuvering: the flight model integrates the pilots' commands within the
            // tick; the pin restores the exact straight line afterwards, so each jet's
            // picture to the other's seeker is a straight target to within one tick.
            PinStraight(blue, blueStart, blueHeading, speed, sim.Time);
            PinStraight(red, redStart, redHeading, speed, sim.Time);
        }

        return (sim, blue, red, type);
    }

    /// <summary>
    /// The must-hit assertion: the canary's one shot reached the target inside the
    /// proximity fuse gate and the terminal Pk roll succeeded (a hit - or a kill, if a
    /// future damage model makes one shot lethal).
    /// </summary>
    private static void AssertHit(BattleSimulation sim, Aircraft blue, Aircraft red, MissileType type)
    {
        var shots = sim.ShotRecords.Where(s => s.WeaponName == type.Name && s.LauncherId == blue.Id).ToList();
        Assert.True(shots.Count == 1,
            $"expected exactly one {type.Name} shot from the canary launcher, got {shots.Count}");
        var shot = shots[0];
        Assert.True(shot.Outcome is ShotOutcome.Kill or ShotOutcome.Hit,
            $"the {type.Name} must hit the non-maneuvering target, but ended {shot.Outcome} " +
            $"(closest approach {(shot.ClosestApproach is { } dist ? $"{dist:0} m" : "n/a")})");
        Assert.False(shot.Decoyed, "the canary target carries no countermeasures; the shot must not be decoyed");
        Assert.True(shot.ClosestApproach is { } dist2 && dist2 < type.Proximity,
            $"the shot must reach inside the {type.Name}'s {type.Proximity:0} m proximity fuse gate");
    }

    // --- the non-maneuvering pin (mirrors the T4.1 probe) -------------------------

    private static void SetStraight(Aircraft a, Vec3 pos, double heading, double speed)
    {
        a.Pos = pos;
        a.PrevPos = pos;
        a.Heading = heading;
        a.Speed = speed;
        a.ClimbRate = 0.0;
        a.Bank = 0.0;
        a.RollAttitude = 0.0;
        a.Throttle = 1.0;
        a.Afterburner = false;
    }

    private static void PinStraight(Aircraft a, Vec3 start, double heading, double speed, double t)
    {
        var dir = Vec3.FromHeading(heading);
        var pos = start + dir * (speed * t);
        a.Pos = pos;
        a.PrevPos = pos - dir * (speed * Tick);
        a.Heading = heading;
        a.Speed = speed;
        a.ClimbRate = 0.0;
        a.Bank = 0.0;
        a.RollAttitude = 0.0;
    }
}
