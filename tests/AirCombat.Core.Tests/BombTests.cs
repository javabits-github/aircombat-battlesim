using System.IO;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// C5 (DEAD): unguided bombs - the gravity-delivered area weapons (the CBU-87 cluster and
/// the Mk-82 general-purpose bomb on the F-15EX) that complete the named-weapon content
/// alongside the AGM-88 family / Kh-31P. The mechanism has three layers, each pinned here
/// in isolation:
/// <list type="bullet">
/// <item><b>The data</b>: a bomb file is minimal - name, <c>isBomb</c>, <c>pk</c> (the area
/// lethality), <c>lethalRadius</c> (the blast radius). The loader exempts the missile-only
/// fields (speed, ranges, proximity fuse, guidance limit, seeker) and requires the blast
/// radius instead.</item>
/// <item><b>The fly-out</b>: <c>WeaponsSystem.StepBomb</c> flies a gravity-only parabola
/// (the trapezoidal update - exact for constant acceleration, so it matches the pilot's
/// closed-form release solution to the metre) and detonates on terrain impact; the
/// detonation sprays the blast over the enemy ground units within the radius, on the same
/// miss-distance lethality model as a direct hit.</item>
/// <item><b>The release</b>: <c>PilotWeaponEmployment.TryBomb</c> is a side action (like
/// SEAD): it computes the ballistic release solution from the aircraft's current state and
/// releases only when the predicted impact lands within a carried bomb's blast radius - a
/// CCIP-style gate with a per-target cooldown. A target that drives out of the solution
/// between release and impact is a real-world miss, not a model bug.</item>
/// </list>
/// The tests share one release geometry: 500 m above flat ground at 100 m/s north, the
/// fall takes √(2*500/9.81) ~ 10.1 s and lands ~1010 m downrange - at tick alignment
/// (dt = 0.1 s) the impact point is (20_000, 11_010), so a target placed there sits on
/// the impact point.
/// </summary>
public class BombTests
{
    // --- helpers ----------------------------------------------------------------------

    /// <summary>The shipped bomb types from <c>data/missiles/</c> (the data files are the source of truth).</summary>
    private static MissileType Mk82() =>
        MissileTypeLoader.Load(Path.Combine(TestData.MissilesDataDir(), "mk82.json"));

    private static MissileType Cbu87() =>
        MissileTypeLoader.Load(Path.Combine(TestData.MissilesDataDir(), "cbu87.json"));

    private static MissileType HarmC() =>
        MissileTypeLoader.Load(Path.Combine(TestData.MissilesDataDir(), "agm88c.json"));

    /// <summary>
    /// A Blue strike jet at the shared release geometry: (20_000, 10_000, 500 m), heading
    /// north at 100 m/s level - <see cref="Aircraft.Velocity"/> is (0, 100, 0), the velocity
    /// a released bomb inherits.
    /// </summary>
    private static Aircraft BomberJet(BattleSimulation sim, Loadout loadout)
    {
        var a = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 10_000, 500), loadout, heading: 0);
        a.Speed = 100;
        sim.Aircraft.Add(a);
        return a;
    }

    /// <summary>A radiating Red SAM site (a fixed ground station - the bomb's real target).</summary>
    private static SamSite NewSamSite(BattleSimulation sim, Faction faction, Vec3 pos)
    {
        var site = new SamSite(sim.NextId(), MissileTypes.Sam, 8)
        {
            Name = faction.ToString() + " SAM",
            Faction = faction,
            Position = pos,
        };
        site.RadarState = RadarState.Search;
        sim.AddGroundUnit(site);
        return site;
    }

    /// <summary>
    /// Fabricate the radar's ground picture: a fresh, high-quality contact on
    /// <paramref name="g"/> at its true position (the unit test pins the release logic, not
    /// the ground-sensor detection that feeds it).
    /// </summary>
    private static void RadarSight(Aircraft a, GroundUnit g) =>
        a.GroundContacts.Add(new Contact
        {
            TargetId = g.Id,
            EstimatedPosition = g.Position,
            Range = (g.Position - a.Pos).Length,
            Quality = 1.0,
            Source = SensorType.Radar,
        });

    /// <summary>Register a pilot on <paramref name="a"/> (the side actions run inside its tick).</summary>
    private static Pilot RegisterPilot(BattleSimulation sim, Aircraft a)
    {
        var sq = new Squadron { Name = "Test", Faction = a.Faction };
        sq.Members.Add(a);
        var pilot = new Pilot { Aircraft = a, Squadron = sq };
        sim.AddPilot(pilot);
        sq.SetOrder(sim, new SquadronOrder { Kind = OrderKind.Engage });
        return pilot;
    }

    /// <summary>Step the weapons system until the missile resolves (or the cap is hit).</summary>
    private static void StepUntilResolved(BattleSimulation sim, Missile m, int maxTicks = 400)
    {
        for (var i = 0; i < maxTicks && m.State != MissileState.Dead; i++)
            sim.Weapons.StepMissiles(0.1);
    }

    // --- the data: bomb files load as unguided area weapons ---------------------------

    [Fact]
    public void Bomb_Files_Load_As_Unguided_Area_Weapons()
    {
        var mk = Mk82();
        Assert.True(mk.IsBomb);
        Assert.False(mk.IsRadarGuided, "a bomb has no seeker — it is not radar-guided");
        Assert.False(mk.IsAntiRadiation);
        Assert.Equal(0.85, mk.Pk, 6);
        Assert.Equal(15, mk.LethalRadius, 6); // the blast radius

        // The missile-only fields are absent: no motor speed, no range envelope, no
        // proximity fuse, no guidance limit (the loader exempts them for a bomb).
        Assert.Equal(0, mk.Speed, 6);
        Assert.Equal(0, mk.MaxRange, 6);
        Assert.Equal(0, mk.LaunchRange, 6);
        Assert.Equal(0, mk.Proximity, 6);
        Assert.Equal(0, mk.MaxTurnG, 6);

        var cbu = Cbu87();
        Assert.True(cbu.IsBomb);
        Assert.Equal(0.6, cbu.Pk, 6);
        Assert.Equal(60, cbu.LethalRadius, 6); // the cluster's wide pattern
    }

    [Fact]
    public void ABomb_Without_A_BlastRadius_Is_Rejected()
    {
        // An area weapon without an area is inert - the loader requires the blast radius.
        Assert.Throws<InvalidDataException>(() => MissileTypeLoader.LoadJson(
            """{ "name": "TestBomb", "isBomb": true, "pk": 0.5 }"""));

        // With the blast radius it loads - and the missile-only fields stay exempt (no
        // guidance limit, no speed, no fuse: a bomb file is the minimal file).
        var t = MissileTypeLoader.LoadJson(
            """{ "name": "TestBomb", "isBomb": true, "pk": 0.5, "lethalRadius": 10 }""");
        Assert.True(t.IsBomb);
        Assert.Equal(10, t.LethalRadius, 6);
    }

    // --- the delivery: TryDropBomb + the ballistic fly-out ----------------------------

    [Fact]
    public void TryDropBomb_Drops_A_Bomb_Inheriting_The_Carriers_Velocity()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 2));
        var site = NewSamSite(sim, Faction.Red, new Vec3(20_000, 39_000, 0)); // far past the fall

        Assert.True(sim.Weapons.TryDropBomb(jet, site.Id, bomb));
        Assert.Equal(1, jet.Loadout.Count(bomb)); // the store is consumed
        var m = Assert.Single(sim.Missiles);
        Assert.Equal(jet.Velocity, m.Vel); // a gravity-delivered store: no motor of its own
        Assert.Equal(site.Id, m.TargetId); // bookkeeping only - the bomb does not home on it
        Assert.Equal(Faction.Blue, m.Faction);

        // The second drop spends the last bomb; an empty loadout drops nothing.
        Assert.True(sim.Weapons.TryDropBomb(jet, site.Id, bomb));
        Assert.Equal(0, jet.Loadout.Count(bomb));
        Assert.False(sim.Weapons.TryDropBomb(jet, site.Id, bomb));
        Assert.Equal(2, sim.Missiles.Count);
    }

    [Fact]
    public void TryDropBomb_Rejects_Non_Bombs_And_Unusable_Targets()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 1));
        var enemy = NewSamSite(sim, Faction.Red, new Vec3(20_000, 30_000, 0));
        var friendly = NewSamSite(sim, Faction.Blue, new Vec3(20_000, 31_000, 0));
        var dead = NewSamSite(sim, Faction.Red, new Vec3(20_000, 32_000, 0));
        dead.Alive = false;

        // A guided missile is not a bomb (only a bomb type is a bomb).
        Assert.False(sim.Weapons.TryDropBomb(jet, enemy.Id, HarmC()));
        // Not the launcher's own side, and not a already-destroyed unit.
        Assert.False(sim.Weapons.TryDropBomb(jet, friendly.Id, bomb));
        Assert.False(sim.Weapons.TryDropBomb(jet, dead.Id, bomb));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void StepBomb_Flies_The_Exact_Ballistic_Parabola()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 1));
        var dummy = NewSamSite(sim, Faction.Red, new Vec3(20_000, 39_000, 0)); // never reached
        sim.Weapons.TryDropBomb(jet, dummy.Id, bomb);
        var m = Assert.Single(sim.Missiles);

        var p0 = m.Pos;
        var v0 = m.Vel;
        for (var i = 0; i < 50; i++)
            sim.Weapons.StepMissiles(0.1); // 5 s - well short of the ~10 s fall

        // The trapezoidal update is exact for constant acceleration: after t the bomb is
        // exactly on the closed-form parabola (the same one the release solution solves).
        const double t = 5.0;
        Assert.Equal(p0.X, m.Pos.X, 6); // nothing steers it - the downrange axis is untouched
        Assert.Equal(p0.Y + v0.Y * t, m.Pos.Y, 6);
        Assert.Equal(p0.Z + v0.Z * t - 0.5 * FlightModel.G * t * t, m.Pos.Z, 6);
        Assert.Equal(v0.Z - FlightModel.G * t, m.Vel.Z, 6);

        // And it is a pure ballistic fall: no guidance re-targets it, no mid-air resolution.
        Assert.Equal(dummy.Id, m.TargetId);
        Assert.NotEqual(MissileState.Dead, m.State);
    }

    [Fact]
    public void ABomb_Detonates_On_Impact_And_Kills_A_Target_In_The_Blast()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 1));
        // The shared geometry's impact point (tick-aligned): a site placed here sits on it.
        var site = NewSamSite(sim, Faction.Red, new Vec3(20_000, 11_010, 0));
        sim.Weapons.TryDropBomb(jet, site.Id, bomb);
        var m = Assert.Single(sim.Missiles);

        StepUntilResolved(sim, m);

        Assert.Equal(MissileState.Dead, m.State); // the impact fuze detonated it
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Hit && e.Message.StartsWith("Mk-82 detonated"));

        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal("Mk-82", shot.WeaponName);
        Assert.Equal(ShotOutcome.Kill, shot.Outcome); // the seed-1234 roll landed (pk 0.85 at point-blank)
        Assert.False(site.Alive);
        // The closest-approach field carries the release's delivery error - the impact-to-
        // target distance (here ~0: the site sits on the impact point).
        Assert.NotNull(shot.ClosestApproach);
        Assert.True(shot.ClosestApproach < 1, $"delivery error was {shot.ClosestApproach}");
    }

    [Fact]
    public void ABomb_Detonating_Clear_Of_Everything_Records_A_Miss()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 1));
        var dummy = NewSamSite(sim, Faction.Red, new Vec3(20_000, 39_000, 0)); // 28 km past the fall
        sim.Weapons.TryDropBomb(jet, dummy.Id, bomb);
        var m = Assert.Single(sim.Missiles);

        StepUntilResolved(sim, m);

        Assert.True(dummy.Alive); // nothing was in the blast - untouched
        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal(ShotOutcome.Miss, shot.Outcome); // the honest outcome: it detonated where nothing could be hurt
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Miss && e.Message.Contains("nothing in the blast"));
        // The delivery error is the impact-to-target distance (~28 km): the release's diagnosis.
        Assert.NotNull(shot.ClosestApproach);
        Assert.True(shot.ClosestApproach > 27_000);
    }

    [Fact]
    public void The_Blast_Hurts_Enemies_Only_Within_The_Radius()
    {
        var sim = NewSim();
        var cbu = Cbu87(); // the 60 m cluster pattern
        var jet = BomberJet(sim, new Loadout().WithMissile(cbu, 1));
        // The shared geometry's impact point: (20_000, 11_010).
        var onTarget = NewSamSite(sim, Faction.Red, new Vec3(20_000, 11_010, 0));   // on the impact point
        var neighbour = NewSamSite(sim, Faction.Red, new Vec3(20_050, 11_010, 0));  // 50 m east - inside the 60 m blast
        var friendly = NewSamSite(sim, Faction.Blue, new Vec3(20_000, 11_005, 0));  // ~5 m south - inside, but Blue
        var far = NewSamSite(sim, Faction.Red, new Vec3(20_000, 11_120, 0));        // 110 m north - outside the blast
        sim.Weapons.TryDropBomb(jet, onTarget.Id, cbu);
        var m = Assert.Single(sim.Missiles);

        StepUntilResolved(sim, m);

        // The deterministic assertions: the faction filter and the radius edge cannot
        // depend on the damage roll.
        Assert.True(friendly.Alive, "the blast never touches the launcher's own side");
        Assert.True(far.Alive, "a unit outside the blast radius is untouched");

        // The two Red units inside the blast took the TerminalPkStatic roll (the record
        // proves the detonation reached them); consistency with the unit states:
        var shot = Assert.Single(sim.ShotRecords);
        Assert.Equal("CBU-87", shot.WeaponName);
        var wounded = new[] { onTarget, neighbour }.Any(g => !g.Alive || g.Integrity < 1.0);
        switch (shot.Outcome)
        {
            case ShotOutcome.Kill:
                Assert.Contains(new[] { onTarget, neighbour }, g => !g.Alive);
                break;
            case ShotOutcome.Hit:
                Assert.True(wounded);
                break;
            case ShotOutcome.Miss:
                Assert.All(new[] { onTarget, neighbour }, g => Assert.Equal(1.0, g.Integrity, 6));
                break;
        }
    }

    // --- the release: the CCIP-style gate in the pilot's weapon layer ------------------

    [Fact]
    public void TryBomb_Releases_Only_When_The_Solution_Lands_On_The_Target()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 2));
        // The target sits on the shared geometry's impact point - the solution lands on it.
        var site = NewSamSite(sim, Faction.Red, new Vec3(20_000, 11_010, 0));
        RadarSight(jet, site);
        var pilot = RegisterPilot(sim, jet);

        pilot.Update(sim, 0.1);

        Assert.Equal(1, jet.Loadout.Count(bomb)); // one released
        var m = Assert.Single(sim.Missiles);
        Assert.True(m.Type.IsBomb);
        Assert.Contains(sim.Events, e =>
            e.Type == SimEventType.Launch && e.Message.Contains("releases Mk-82"));

        // The per-target cooldown: the same target is not re-attacked while it runs.
        pilot.Update(sim, 0.1);
        Assert.Equal(1, jet.Loadout.Count(bomb));
        Assert.Single(sim.Missiles);
    }

    [Fact]
    public void TryBomb_Holds_When_The_Target_Is_Out_Of_The_Solution()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 2));
        // ~990 m past the impact point: a Mk-82 (15 m blast) released here would fall
        // long - the honest unguided-bombing discipline holds fire.
        var site = NewSamSite(sim, Faction.Red, new Vec3(20_000, 12_000, 0));
        RadarSight(jet, site);
        var pilot = RegisterPilot(sim, jet);

        pilot.Update(sim, 0.1);

        Assert.Equal(2, jet.Loadout.Count(bomb));
        Assert.Empty(sim.Missiles);
    }

    [Fact]
    public void TryBomb_Releases_One_Bomb_Per_Target()
    {
        var sim = NewSim();
        var bomb = Mk82();
        var jet = BomberJet(sim, new Loadout().WithMissile(bomb, 2));
        // Both sites sit within the Mk-82's 15 m blast of the impact point; the cooldown
        // is keyed per target, so the second tick releases at the second site.
        var s1 = NewSamSite(sim, Faction.Red, new Vec3(20_000, 11_010, 0));
        var s2 = NewSamSite(sim, Faction.Red, new Vec3(20_006, 11_012, 0)); // ~6 m from the impact
        RadarSight(jet, s1);
        RadarSight(jet, s2);
        var pilot = RegisterPilot(sim, jet);

        pilot.Update(sim, 0.1); // releases at s1 (the first contact with a valid solution)
        pilot.Update(sim, 0.1); // s1 is cooling down -> releases at s2

        Assert.Equal(0, jet.Loadout.Count(bomb));
        Assert.Equal(2, sim.Missiles.Count);
    }

    [Fact]
    public void GetBombs_Filters_The_Bombs_And_Bombs_Are_Not_Air_To_Air_Weapons()
    {
        var bomb = Mk82();
        var arm = HarmC();
        var loadout = new Loadout().WithMissile(arm, 2).WithMissile(bomb, 2);

        // SEAD + area weapons: a jet carrying only these has no air fight left (C1's
        // weapons-expended RTB trigger reads this) - the same filter the envelope applies.
        Assert.False(loadout.HasAirToAirWeapons);
        Assert.Same(arm, loadout.GetAntiRadiation());

        var bombs = loadout.GetBombs();
        Assert.Single(bombs);
        Assert.Same(bomb, bombs[0]);

        // A real air-to-air missile makes the jet an air fighter again - alongside the bombs.
        Assert.True(new Loadout().WithMissile(MissileTypes.Arh, 2).WithMissile(bomb, 2)
            .HasAirToAirWeapons);

        // Spent bombs leave the picture.
        loadout.Consume(bomb);
        loadout.Consume(bomb);
        Assert.Empty(loadout.GetBombs());
    }
}