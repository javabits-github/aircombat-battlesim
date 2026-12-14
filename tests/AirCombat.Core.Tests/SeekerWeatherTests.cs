using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// H3 - seeker-weather coupling: cloud cells occlude the missile's own seeker in flight.
///
/// <para>H2 gave the weather geometry (cloud cells that blind the launcher's optical/IR
/// sensors at acquisition time); H3 extends the same optical physics to the weapon: an IR
/// seeker cannot see through cloud either. The gate is the fourth seeker gate in
/// <c>MissileGuidance.StepMissiles</c>, beside <c>seekerLive</c> (SARH illumination) and
/// <c>inGimbal</c> (the F1 cone): when the missile->target ray pierces a cloud cell (or ends
/// inside one - the H2 <see cref="Weather.OpticallyBlocked"/> predicate, unchanged), the
/// seeker folds no measurement and steers nothing, and the missile falls through to the
/// guidance fallbacks it already has - an IR missile (no datalink, no pitbull) coasts
/// straight on its last velocity, exactly as a gimbal break or a lost illumination does.
/// The seeker re-acquires when the ray clears through the existing stale-track window
/// (&gt; 1 s stale => fresh track, the L15 reset). Radar seekers (SARH, ARH, SAM, ARM) are
/// all-weather and pass through: the check short-circuits before the geometry
/// (<c>!IsRadarGuided</c> first), so a radar-guided missile never pays for the cells.</para>
///
/// <para><b>The fixture (mirrors <see cref="WeaponCanaryTests"/>'s harness).</b> A crossing
/// geometry - the guidance matters: Blue (F-16) flies north, Red (MiG-29) crosses east
/// through the shot's corridor, both pinned to their straight lines at 250 m/s (a
/// non-maneuvering target, no countermeasures - the canary convention). The shot is
/// force-launched (<see cref="WeaponsSystem.LaunchMissile"/> - the flyout, not the fire
/// gate), and both jets carry empty loadouts so the single scripted shot is the only
/// weapon in the battle (the canary keeps the target armed for the head-on narrative;
/// this fixture isolates one shot). The assertion style is the canary's: the shot record
/// (<see cref="Shot"/> - outcome + closest approach), with the cloud-vs-clear
/// contrast pinned inside one test on identical geometry and seed.</para>
///
/// <para><b>The golden is untouched:</b> no canonical scenario ships cloud cells, the gate
/// short-circuits on <c>!IsRadarGuided</c> and on the empty cell count, and every canonical
/// battle is clear - the H2 inertness contract extended to the weapon, verified by the
/// Slow PR gate's golden canary.</para>
/// </summary>
public class SeekerWeatherTests
{
    private const double Tick = 0.1;

    // The crossing geometry: Blue flies north, Red crosses east through the corridor,
    // 5.5 km apart at launch - inside the AIM-9X's 6 km seeker range, so once the arming
    // coast ends the seeker is in range from the start (the bootstrap read) and the shot
    // tests the flyout, not an acquisition wait.
    private static readonly Vec3 BlueStart = new(200_000, 190_000, 6_000);
    private const double BlueHeading = 0.0; // north
    private static readonly Vec3 RedStart = new(200_000, 195_500, 6_000);
    private const double RedHeading = Math.PI / 2; // east
    private const double Speed = 250.0;

    // The full-coverage cell: a cloud bank over the whole engagement box (the missile's
    // corridor, the target's crossing path, the intercept region). Blue starts 5 km south
    // of the center - outside the cell, so the block is on the missile->target ray, not on
    // the launcher's own position.
    private static CloudCell FullCell => new(200_000, 195_000, 3_000, 3_000, 10_000);

    /// <summary>
    /// The clear-weather baseline: the crossing AIM-9X shot reaches the target inside the
    /// proximity fuse gate - the guidance lead on the crossing target works, and the H3
    /// gate changes nothing when no cell is present (the empty-cell short-circuit). This
    /// is the "clear-weather baselines unchanged" half of the H3 acceptance, at the
    /// fixture level. The assertion is the fuze + the closest approach, not the hit: the
    /// terminal Pk roll is a stochastic draw and pinning it would pin an RNG artifact,
    /// the same convention as <see cref="WeaponCanaryTests"/>'s high-crossing test.
    /// </summary>
    [Fact]
    public void Clear_Crossing_Aim9x_Fuzes_Inside_The_Fuse_Gate()
    {
        var (sim, blue, type) = BuildCrossing("AIM-9X");
        var shot = SingleShot(sim, blue, type);
        Assert.True(shot.Outcome is ShotOutcome.Miss or ShotOutcome.Hit or ShotOutcome.Kill,
            $"the clear crossing shot must reach the target and fuze-resolve, got {shot.Outcome} " +
            $"(closest approach {shot.ClosestApproach:0.#} m)");
        var ca = shot.ClosestApproach ?? double.NaN;
        Assert.True(ca < type.Proximity,
            $"the clear shot must fuze inside the {type.Proximity:0} m fuse gate, got {ca:0.#} m");
        Assert.False(shot.Decoyed, "the fixture target carries no countermeasures; the shot must not be decoyed");
    }

    /// <summary>
    /// The H3 acceptance, pinned as a contrast on identical geometry and seed: the same
    /// crossing AIM-9X shot, once in clear air (it fuzes inside the gate) and once through
    /// the cloud bank (the seeker is blinded - the missile folds no measurement, coasts
    /// straight, and the crossing target is no longer in front of it). The degradation is
    /// measured, not hand-picked: the cloud shot must not resolve as a hit, and its
    /// flight-closest approach (F0's tick-sampled minimum - the honest signal for a shot
    /// that never fuzes) must fall far outside the fuse gate: measured, the coasting
    /// missile misses the crossing target by ~1.8 km (flight-min 1 775 m) against the
    /// 18 m gate the clear shot fuzes inside (14 m).
    /// </summary>
    [Fact]
    public void Crossing_Aim9x_Through_A_Cloud_Measurably_Degrades_The_Shot()
    {
        var (simClear, blueClear, clearType) = BuildCrossing("AIM-9X");
        var clearShot = SingleShot(simClear, blueClear, clearType);
        Assert.True(clearShot.Outcome is ShotOutcome.Miss or ShotOutcome.Hit or ShotOutcome.Kill,
            $"the clear baseline must fuze-resolve (the fixture's own premise), got {clearShot.Outcome}");
        var clearCa = clearShot.ClosestApproach ?? double.NaN;
        Assert.True(clearCa < clearType.Proximity,
            $"the clear shot must fuze inside the fuse gate, got {clearCa:0} m");

        // The coasting shot needs a long run to resolve (out of energy / max range - it
        // never reaches the target, so nothing ends it early).
        var (simCloud, blueCloud, cloudType) = BuildCrossing("AIM-9X", cells: [FullCell], maxTicks: 2000);
        var cloudShot = SingleShot(simCloud, blueCloud, cloudType);
        Assert.False(cloudShot.Outcome is ShotOutcome.Hit or ShotOutcome.Kill,
            $"a cloud-blinded seeker must not score a hit, got {cloudShot.Outcome}");
        // The honest flight-closest-approach signal for a shot that never fuzes (F0's
        // instrumentation: the tick-sampled minimum, not the distance at death).
        var cloudMin = cloudShot.Endgame?.MinDistance ?? double.NaN;
        Assert.True(cloudMin > 1000,
            $"the cloud-blocked missile must never get within a kilometre of the target " +
            $"(the coasting shot misses the crossing target entirely), got flight-min {cloudMin:0.#} m");
    }

    /// <summary>
    /// The radar pass-through, on the same cell: the ARH seeker is a radio instrument -
    /// all-weather - so the AIM-120D through the identical cloud bank tracks and fuzes
    /// exactly as in clear air (the gate short-circuits on <c>!IsRadarGuided</c> before
    /// any cell geometry). The shot must reach the target inside the fuse gate; the
    /// terminal Pk roll's hit/miss draw is left to the seed (the canary convention -
    /// <see cref="WeaponCanaryTests"/>'s high-crossing test asserts the same), so the
    /// assertion is the fuze + the closest approach, not the outcome.
    /// </summary>
    [Fact]
    public void Crossing_Aim120d_Through_A_Cloud_Still_Fuzes_Inside_The_Gate()
    {
        var (sim, blue, type) = BuildCrossing("AIM-120D", cells: [FullCell]);
        var shot = SingleShot(sim, blue, type);
        Assert.True(shot.Outcome is ShotOutcome.Miss or ShotOutcome.Hit or ShotOutcome.Kill,
            $"the ARH must track through the cloud and fuze-resolve like a clear-air shot, " +
            $"got {shot.Outcome} (closest approach {shot.ClosestApproach:0.#} m)");
        var ca = shot.ClosestApproach ?? double.NaN;
        Assert.True(ca < type.Proximity,
            $"the cloud-piercing ARH shot must fuze inside the {type.Proximity:0} m fuse gate, " +
            $"got {ca:0.#} m");
        Assert.False(shot.Decoyed, "the target carries no countermeasures; the shot must not be decoyed");
    }

    /// <summary>
    /// The re-acquire window: a cloud band that blocks the ray mid-flight does not kill the
    /// shot's guidance - the missile coasts through the band (its track goes stale past the
    /// 1 s gap), and when the ray clears the seeker re-acquires through the existing
    /// stale-track reset (the L15 mechanism - one policy source, the B1 lesson) and guidance
    /// resumes. Pinned by tracing the missile's own track freshness every tick: the seeker
    /// tracks (fresh) -- the band blinds it (stale) -- the clear ray re-acquires it (fresh
    /// again, sustained over a window, not a one-tick fluke).
    ///
    /// <para>The outcome after re-acquisition is deliberately <b>not</b> pinned: whether the
    /// re-acquired shot still fuzes depends on the band's placement - at this placement the
    /// missile re-enters the cloud while turning onto the terminal leg and goes blind again
    /// (a realistic outcome, but a geometry artifact, and the canary philosophy says never
    /// pin an artifact). The mechanism is the pin; the band cell is a mid-course obstacle,
    /// and the trace proves the guidance survives it.</para>
    /// </summary>
    [Fact]
    public void Blocked_Seeker_Goes_Stale_Then_Reacquires_When_The_Ray_Clears()
    {
        // A band cell on the missile's mid-course corridor: the early ray (the target still
        // far north-east) passes clear of it, the mid-course ray clips it, and the late ray
        // (the missile closed, the ray flattened above the band) is clear again - a bounded
        // block window around mid-course, not the whole engagement. (The trace starts with
        // no-track: the missile's first ~1.3 s is the arming coast - the seeker activates
        // after the boost phase, the existing behaviour.)
        var band = new CloudCell(201_000, 194_200, 700, 3_000, 10_000);

        var trace = new List<(double Time, double StaleGap)>();
        var (sim, blue, type) = BuildCrossing("AIM-9X", cells: [band], maxTicks: 2000, onTick: (s, t) =>
        {
            var m = s.Missiles.FirstOrDefault(x => x.State != MissileState.Dead);
            if (m is null) return;
            var gap = m.SeekerTrack is { } tr && m.Age >= tr.LastTime
                ? m.Age - tr.LastTime
                : double.PositiveInfinity; // no track yet (arming coast or pre-acquisition)
            trace.Add((t, gap));
        });

        SingleShot(sim, blue, type); // the shot resolves - the fixture runs to a conclusion

        var freshEarly = trace.Any(x => x.StaleGap < 1.0);
        var staleMid = trace.Any(x => x.StaleGap > 1.0);
        var firstStale = trace.FindIndex(x => x.StaleGap > 1.0);
        var sustainedFresh = false;
        if (firstStale >= 0)
        {
            var streak = 0;
            for (var i = firstStale + 1; i < trace.Count; i++)
            {
                streak = trace[i].StaleGap < 1.0 ? streak + 1 : 0;
                if (streak >= 10) { sustainedFresh = true; break; }
            }
        }
        Assert.True(freshEarly,
            "the seeker must acquire and track before the band (the early ray is clear)");
        Assert.True(staleMid,
            $"the band must blind the seeker mid-course (the track's last fix must go stale " +
            $"past the 1 s gap); trace: {DescribeRuns(trace)}");
        Assert.True(sustainedFresh,
            $"the seeker must re-acquire when the ray clears and guidance must resume " +
            $"(fresh measurements over a sustained window); trace: {DescribeRuns(trace)}");
    }

    /// <summary>
    /// The determinism twin: the same cloud-blocked fixture run twice at the same seed
    /// resolves identically - the new gate consumes no RNG (the occlusion predicate is pure
    /// geometry) and the coast/re-acquire path it opens is the existing deterministic one.
    /// </summary>
    [Fact]
    public void Cloud_Blocking_Is_Deterministic()
    {
        var (simA, blueA, typeA) = BuildCrossing("AIM-9X", cells: [FullCell], maxTicks: 2000);
        var (simB, blueB, typeB) = BuildCrossing("AIM-9X", cells: [FullCell], maxTicks: 2000);
        var a = SingleShot(simA, blueA, typeA);
        var b = SingleShot(simB, blueB, typeB);
        Assert.True(a.Outcome == b.Outcome,
            $"twin runs must resolve identically, got {a.Outcome} vs {b.Outcome}");
        Assert.True(a.ClosestApproach == b.ClosestApproach,
            $"twin runs must fly identically (closest approach {a.ClosestApproach:0.#} vs " +
            $"{b.ClosestApproach:0.#} m)");
    }

    // --- the fixture (mirrors WeaponCanaryTests' harness) -------------------------

    private static (BattleSimulation Sim, Aircraft Blue, MissileType Type) BuildCrossing(
        string weapon, IReadOnlyList<CloudCell>? cells = null, int seed = 1003, int maxTicks = 600,
        Action<BattleSimulation, double>? onTick = null)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var f16 = roster["F-16 Fighting Falcon"];
        var mig = roster["MiG-29 Fulcrum"];
        var type = catalog.Find(weapon) ?? throw new InvalidOperationException($"{weapon} not in the catalog");

        var weather = Weather.Clear();
        if (cells is not null)
            foreach (var cell in cells)
                weather.CloudCells.Add(cell);

        var scenario = new Scenario
        {
            Name = $"seeker-weather-{weapon}",
            Era = Era.Modern,
            Weather = weather,
            Seed = seed,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Blue", Faction = Faction.Blue, Model = f16,
                    Start = BlueStart,
                    // Engage a point far along the flight path so the AI launcher keeps
                    // flying straight (the canary convention).
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = BlueStart + Vec3.FromHeading(BlueHeading) * 100_000 },
                    Skill = 0.55, Count = 1,
                    // Both jets carry empty loadouts: the launcher cannot fire (the shot is
                    // scripted), the target carries no return shot and no flares/chaff -
                    // the fixture isolates the one scripted shot.
                    Loadout = new Loadout(0, 0, 0),
                },
                new()
                {
                    Name = "Red", Faction = Faction.Red, Model = mig,
                    Start = RedStart,
                    Order = new SquadronOrder { Kind = OrderKind.Engage,
                        Point = RedStart + Vec3.FromHeading(RedHeading) * 100_000 },
                    Skill = 0.55, Count = 1,
                    Loadout = new Loadout(0, 0, 0),
                },
            },
        }.WithMissileCatalog(catalog);

        var sim = scenario.Build();
        var blue = sim.Aircraft.Single(a => a.Faction == Faction.Blue);
        var red = sim.Aircraft.Single(a => a.Faction == Faction.Red);

        SetStraight(blue, BlueStart, BlueHeading, Speed);
        SetStraight(red, RedStart, RedHeading, Speed);

        Assert.True(sim.Weapons.LaunchMissile(blue, red, type),
            $"the {weapon} failed to launch (both aircraft must be alive, opposing factions, >100 m apart)");

        for (var i = 0; i < maxTicks && !sim.BattleOver; i++)
        {
            sim.Tick(Tick);
            // Non-maneuvering: the pin restores the exact straight line each tick (the
            // canary convention), so the seeker's picture is a straight target to within
            // one tick.
            PinStraight(blue, BlueStart, BlueHeading, Speed, sim.Time);
            PinStraight(red, RedStart, RedHeading, Speed, sim.Time);
            onTick?.Invoke(sim, sim.Time);
        }

        return (sim, blue, type);
    }

    private static Shot SingleShot(BattleSimulation sim, Aircraft blue, MissileType type)
    {
        var shots = sim.ShotRecords.Where(s => s.WeaponName == type.Name && s.LauncherId == blue.Id).ToList();
        Assert.True(shots.Count == 1,
            $"expected exactly one {type.Name} shot from the fixture launcher, got {shots.Count}");
        return shots[0];
    }

    private static string DescribeRuns(List<(double Time, double StaleGap)> trace)
    {
        // The trace grouped into runs by seeker state (no-track / fresh / stale) with time
        // ranges - the compact form that reads in an assertion message.
        if (trace.Count == 0) return "(empty)";
        var runs = new List<string>();
        var runStart = trace[0].Time;
        var runState = State(trace[0].StaleGap);
        for (var i = 1; i < trace.Count; i++)
        {
            var s = State(trace[i].StaleGap);
            if (s != runState)
            {
                runs.Add($"{runState} [{runStart:0.0}--{trace[i - 1].Time:0.0}s]");
                runStart = trace[i].Time;
                runState = s;
            }
        }
        runs.Add($"{runState} [{runStart:0.0}--{trace[^1].Time:0.0}s]");
        return string.Join(", ", runs);

        static string State(double gap) => gap > 1000 ? "no-track" : gap > 1.0 ? "stale" : "fresh";
    }

    // --- the non-maneuvering pin (mirrors the canary) ------------------------------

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