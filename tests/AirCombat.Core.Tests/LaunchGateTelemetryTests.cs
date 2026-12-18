using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using Xunit;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// F1 (2026-12-15 TacView diagnosis): the launch-gate telemetry. The tally names the
/// first gate that refuses every launch attempt, so "why does the battle shoot at 6 km
/// when the catalog says 90?" is answered with data instead of speculation. These tests
/// pin (a) the tally mechanism, (b) that each weapons-layer gate records under its own
/// name, (c) that the tally is a deterministic side-channel (same seed, same counts -
/// the golden fingerprint hashes events and state only, and the telemetry touches
/// neither), and (d) the no-escape probe: the canonical BVR geometry the gate actually
/// faces, measured against the real AIM-120D catalog entry.
/// </summary>
public class LaunchGateTelemetryTests
{
    // --- The tally mechanism ---------------------------------------------------------

    [Fact]
    public void LaunchGateStats_Tallies_By_Reason()
    {
        var stats = new LaunchGateStats();
        Assert.Equal(0, stats.Total);
        Assert.Empty(stats.Counts);

        stats.Record(LaunchGateRejection.NoEscape);
        stats.Record(LaunchGateRejection.NoEscape);
        stats.Record(LaunchGateRejection.AlreadyEngaged);

        Assert.Equal(3, stats.Total);
        Assert.Equal(2, stats.Counts[LaunchGateRejection.NoEscape]);
        Assert.Equal(1, stats.Counts[LaunchGateRejection.AlreadyEngaged]);
        Assert.False(stats.Counts.ContainsKey(LaunchGateRejection.TrackQuality));
    }

    // --- Weapons layer: each refused gate is named ------------------------------------

    [Theory]
    [InlineData(10_000, LaunchGateRejection.LaunchRangeCap)]  // beyond the 8 km design range
    [InlineData(50, LaunchGateRejection.TooClose)]            // inside the 100 m launch floor
    public void Weapons_Gate_Records_The_Refusing_Gate_Range_Family(double dist, LaunchGateRejection expected)
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, Vec3.Zero, new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, dist, 0));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Equal(1, sim.LaunchGate.Counts.GetValueOrDefault(expected));
        Assert.Equal(1, sim.LaunchGate.Total); // exactly one gate named for this attempt
    }

    [Fact]
    public void Weapons_Gate_Records_Friendly_Force()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, Vec3.Zero, new Loadout().WithMissile(MissileTypes.Ir, 4));
        var friendly = NewAircraft(sim, Faction.Blue, new Vec3(0, 2_000, 0)); // same faction, in range
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(friendly);

        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(friendly, launcher.Pos), MissileTypes.Ir));
        Assert.Equal(1, sim.LaunchGate.Counts.GetValueOrDefault(LaunchGateRejection.FriendlyForce));
    }

    [Fact]
    public void Weapons_Gate_Records_Aspect()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, Vec3.Zero, new Loadout().WithMissile(MissileTypes.Ir, 4));
        launcher.Heading = 0; // facing north
        var target = NewAircraft(sim, Faction.Red, new Vec3(2_000, 0, 0)); // due east -> 90° off the nose
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        // 90° (1.57 rad) exceeds the IR missile's 1.2 rad aspect limit.
        Assert.False(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Equal(1, sim.LaunchGate.Counts.GetValueOrDefault(LaunchGateRejection.Aspect));
    }

    [Fact]
    public void Successful_Launch_Records_Nothing()
    {
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(0, 0, 8_000), new Loadout().WithMissile(MissileTypes.Ir, 4));
        var target = NewAircraft(sim, Faction.Red, new Vec3(0, 2_500, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);

        Assert.True(sim.Weapons.TryLaunchMissile(launcher, ContactOn(target, launcher.Pos), MissileTypes.Ir));
        Assert.Equal(0, sim.LaunchGate.Total); // the tally is refusals only - observer discipline
    }

    // --- The pilot layer: the tally names the loaded weapon's gate, not the loadout state ---
    //
    // Both tests drive a real pilot through its public surface (the PilotWeaponEmploymentTests
    // idiom): a gun solution at 1.2 km dead ahead keeps the pilot in Attack (InWeaponEnvelope's
    // gun clause) regardless of the missile geometry, so DoAttack's firing decision runs every
    // tick. The loadout carries an *empty* SARH entry (a type spent to zero - Consume decrements
    // Count but the entry stays enumerated) as the longest-range candidate.

    /// <summary>Builds the engagement: launcher + target + the pilot on an Engage order, then
    /// ticks until the tally lands (or gives up).</summary>
    private static void DriveFiringDecision(BattleSimulation sim, Aircraft launcher, Aircraft target)
    {
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(launcher);
        var pilot = new Pilot { Aircraft = launcher, Squadron = sq };
        sim.AddPilot(pilot);
        launcher.Contacts.Add(ContactOn(target, launcher.Pos));
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        for (var i = 0; i < 100 && sim.LaunchGate.Total == 0; i++)
            pilot.Update(sim, 0.1);
    }

    [Fact]
    public void Fully_Dry_Jet_Records_NotCarried()
    {
        // A jet whose only missile entry is spent (SARH x 0) and which fights on its gun:
        // the firing decision walks the candidate list, finds nothing loaded, and the loadout
        // IS the binding constraint - NotCarried, honestly.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout(gunAmmo: 480).WithMissile(MissileTypes.Sarh, 0));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_200, 8_000)); // 1.2 km dead ahead
        DriveFiringDecision(sim, launcher, target);

        Assert.Equal(1, sim.LaunchGate.Counts.GetValueOrDefault(LaunchGateRejection.NotCarried));
        Assert.Equal(1, sim.LaunchGate.Total); // one decision, one record - observer discipline
    }

    [Fact]
    public void Spent_LongRange_Entry_Does_Not_Mask_The_Loaded_Weapon_s_Gate()
    {
        // The masking case (the measured 6,707 NotCarried tallies of the first F1 run): a jet
        // carrying a spent SARH entry (longest range) + two loaded IRs, considering a shot at a
        // low-quality track. The empty entry must not record its NotCarried over the loaded
        // weapon's real gate - the IR's binding refusal here is the track-quality bar (0.1 < the
        // 0.45 skill bar), which is what the tally must name.
        var sim = NewSim();
        var launcher = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000),
            new Loadout(gunAmmo: 480).WithMissile(MissileTypes.Sarh, 0).WithMissile(MissileTypes.Ir, 2));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 21_200, 8_000));
        sim.Aircraft.Add(launcher); sim.Aircraft.Add(target);
        // A degraded track: 0.1 quality is below the 0.45 bar a skill-0.5 pilot holds fire on
        // (Contact.MinQualityForSkill) - and the IR is not fire-and-forget, so no exemption.
        launcher.Contacts.Add(new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            Range = 1_200,
            Quality = 0.1,
            Source = SensorType.Radar,
        });
        var sq = new Squadron { Name = "Test", Faction = Faction.Blue };
        sq.Members.Add(launcher);
        var pilot = new Pilot { Aircraft = launcher, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        for (var i = 0; i < 100 && sim.LaunchGate.Total == 0; i++)
            pilot.Update(sim, 0.1);

        Assert.True(sim.LaunchGate.Counts.GetValueOrDefault(LaunchGateRejection.TrackQuality) >= 1,
            "the loaded IR's track-quality refusal must be tallied");
        Assert.False(sim.LaunchGate.Counts.ContainsKey(LaunchGateRejection.NotCarried),
            "the spent SARH entry must not mask the loaded weapon's gate");
    }

    // --- The side-channel is deterministic ---------------------------------------------

    [Fact]
    public void LaunchGate_Tally_Is_Deterministic_Across_RunS()
    {
        // Same seed twice -> an identical tally (the side-channel is a pure function of
        // the battle: it reads the gate decisions and nothing else). 300 s of the modern
        // scenario - enough for the first engagements (and their refusals) to land.
        static Dictionary<LaunchGateRejection, long> Run()
        {
            var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
            var sim = Scenarios.ModernBattle(roster, seed: 18)
                .WithMissileCatalog(TestData.MissileCatalog()).Build();
            for (var i = 0; i < 3_000 && !sim.BattleOver; i++)
                sim.Tick(0.1);
            return new Dictionary<LaunchGateRejection, long>(sim.LaunchGate.Counts);
        }

        Assert.Equal(Run(), Run());
    }

    // --- The no-escape probe: the canonical BVR geometry, measured ----------------------

    [Fact]
    public void NoEscapeProbe_Canonical_Bvr_Geometry_Shrinks_The_Envelope()
    {
        // F1's geometry question: the measured battle fires its ARH shots at a ~6 km
        // median against a 90 km catalog entry. The gate's binding term is
        // min(LaunchRange, noEscape) - so what does the no-escape envelope actually say
        // at the canonical BVR geometry? This is the pure measurement (no battle, no
        // pilot): a fast jet at 11 km, 500 m/s, and a merge target 30 km ahead.
        var arh = TestData.MissileCatalog().Find("AIM-120D")!;
        var weather = Weather.Clear();
        var launchPos = new Vec3(0, 0, 11_000);
        var launchVel = new Vec3(0, 500, 0); // the missile inherits the launcher's state

        // Head-on: the target closes at 300 m/s (the classic BVR merge geometry).
        var rneHeadOn = MissileKinematics.NoEscapeRange(arh, launchPos, launchVel,
            new Vec3(0, 30_000, 11_000), new Vec3(0, -300, 0),
            MissileKinematics.EvadeReactionTime, weather);
        // Fleeing: the same target flying away (the missile must chase and turn to track).
        var rneFlee = MissileKinematics.NoEscapeRange(arh, launchPos, launchVel,
            new Vec3(0, 30_000, 11_000), new Vec3(0, 300, 0),
            MissileKinematics.EvadeReactionTime, weather);

        // Structural (the invariants the gate's semantics rest on - these fail loudly
        // if the envelope model degrades, without pinning a band that moves with every
        // model change):
        Assert.True(rneHeadOn > 0, $"head-on no-escape must be positive (got {rneHeadOn})");
        Assert.True(rneHeadOn < arh.LaunchRange,
            $"an evading target must shrink the design launch range (rne={rneHeadOn}, LaunchRange={arh.LaunchRange})");
        Assert.True(rneFlee < rneHeadOn,
            $"a chasing geometry must be tighter than a meeting one (flee={rneFlee}, head-on={rneHeadOn})");
        // The reach floor: a modern ARH against a fighter must retain a meaningful BVR
        // no-escape reach - if the envelope ever collapses toward the guns range, the
        // battle's short shots are the model's doing and this fails loudly first.
        Assert.True(rneHeadOn > 10_000,
            $"the AIM-120D's no-escape reach against an evading fighter must stay BVR-scale (got {rneHeadOn})");
    }

    [Fact]
    public void NoEscapeProbe_Does_Not_Collapse_Across_The_Modern_Bvr_Speed_Bands()
    {
        // Regression: the coarse 8-point no-escape scan could step over every hit band
        // (the intercept verdict is not monotone in range), collapsing the AIM-120D
        // envelope to a sub-kilometre value - at 11 km / 500 m/s it returned ~754 m instead
        // of the ~22 km band, so the modern battle's jets held fire until the merge.
        var arh = TestData.MissileCatalog().Find("AIM-120D")!;
        var weather = Weather.Clear();
        foreach (var alt in new[] { 8_000.0, 11_000.0, 15_000.0 })
        foreach (var speed in new[] { 300.0, 500.0, 650.0, 800.0 })
        {
            var rne = MissileKinematics.NoEscapeRange(arh, new Vec3(0, 0, alt), new Vec3(0, speed, 0),
                new Vec3(0, 30_000, alt), new Vec3(0, -speed, 0),
                MissileKinematics.EvadeReactionTime, weather);
            Assert.True(rne > 10_000,
                $"the AIM-120D no-escape must stay BVR-scale at alt={alt}, speed={speed} (got {rne:F0} m)");
        }
    }
}