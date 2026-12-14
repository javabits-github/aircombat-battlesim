using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// I3 - IFF / ROE / civilian traffic. Three layers are pinned here:
/// <list type="bullet">
/// <item><description>the release predicate (<see cref="RoeRules.Permits"/>) - the single
/// source of truth the pilot's targeting gates and the weapons gates both read;</description></item>
/// <item><description>the identification the sensors stamp on same-coalition and civilian
/// traffic, and the enemies-only invariant when the IFF model is off;</description></item>
/// <item><description>the acceptance fixture: a <see cref="Roe.WeaponsFree"/> squadron over an
/// IFF-silent friendly and a civilian transit - the scenario can produce a blue-on-blue
/// (<see cref="SimEventType.Fratricide"/>) with the rules-of-engagement violation
/// (<see cref="SimEventType.RoeViolation"/>) logged.</description></item>
/// </list>
///
/// <para>The fixture mirrors the scripted must-hit canaries (<see cref="WeaponCanaryTests"/>):
/// every aircraft is pinned to a straight line each tick (a non-maneuvering target does not
/// evade and does not deploy countermeasures), and the shot is taken through the live fire
/// gate (<see cref="WeaponsSystem.TryLaunchMissile"/>) on a contact that carries the
/// identification the launcher's own sensors stamped - so the honest chain runs (detect ->
/// identify -> gate -> fly-out -> fuze -> fratricide), not a fabricated hit. The squadron flies a
/// <see cref="OrderKind.Hold"/> order, so its pilot loiters without engaging: the only release
/// is the scripted gate shot, and the squadron's <see cref="Roe"/> is still what the gate reads.</para>
/// </summary>
public class IffRoeTests
{
    private const double Tick = 0.1;

    // The fixture geometry (meters): the launcher at the south, the IFF-silent friendly dead
    // ahead, the civilian a little further along the same line. All three fly level north at
    // 250 m/s, pinned every tick. The targets are a pure tail-chase (dead ahead, radial aspect
    // 0) at ~1 km - inside the launch gate's no-escape envelope, which the reviewed model caps
    // at ~1.5 km against a fleeing target (the must-hit canaries' 4 km geometry is for the
    // scripted path, which skips that envelope; the gate path must respect it). The range is
    // parameterized so a future re-pin can probe it.
    private static readonly Vec3 ShooterStart = new(200_000, 190_000, 6_000);
    private const double TransitSpeed = 250;
    private const double North = 0.0; // heading 0 = north (the Vec3.HeadingOf convention)
    private const double DefaultRange = 1_000;
    private const double CivilianGap = 400; // the civilian flies this much further along the line

    // ---------------------------------------------------------------------
    // The release predicate (pure - no sim, no RNG).
    // ---------------------------------------------------------------------

    [Theory]
    [InlineData(Roe.HostilesOnly, Identification.Hostile, true)]   // the other coalition is always legal
    [InlineData(Roe.HostilesOnly, Identification.Friendly, false)] // you do not shoot your own
    [InlineData(Roe.HostilesOnly, Identification.Unknown, false)]  // hold - no positive ID
    [InlineData(Roe.HostilesOnly, Identification.Neutral, false)]  // hold - civilian traffic
    [InlineData(Roe.WeaponsFree, Identification.Hostile, true)]
    [InlineData(Roe.WeaponsFree, Identification.Friendly, false)]  // even weapons-free holds a known friendly
    [InlineData(Roe.WeaponsFree, Identification.Unknown, true)]    // the fratricide path
    [InlineData(Roe.WeaponsFree, Identification.Neutral, true)]    // the civilian-engagement path
    public void RoeRules_Permits_Follows_The_Doctrine(Roe roe, Identification id, bool expected) =>
        Assert.Equal(expected, RoeRules.Permits(roe, id));

    // ---------------------------------------------------------------------
    // Detection: the identification the sensors stamp.
    // ---------------------------------------------------------------------

    [Fact]
    public void Sensors_Stamp_Unknown_On_An_IFFSilent_Friendly_And_Neutral_On_Civilian()
    {
        var fx = BuildFixture(Seed);
        RunDetection(fx);

        var friendlyContact = ContactOn(fx.Shooter, fx.Friendly);
        var civilianContact = ContactOn(fx.Shooter, fx.Civilian);
        Assert.NotNull(friendlyContact);
        Assert.NotNull(civilianContact);
        // The IFF-silent friendly is the same coalition but cannot be confirmed -> unknown;
        // the civilian is non-combatant traffic -> neutral (sensor-independent of coalition).
        Assert.Equal(Identification.Unknown, friendlyContact!.Identification);
        Assert.Equal(Identification.Neutral, civilianContact!.Identification);
    }

    [Fact]
    public void IffOff_Keeps_The_EnemiesOnly_Picture_And_Raises_No_Roe_Events()
    {
        // IFF off (the default - every existing battle): the same-coalition friendly and the
        // civilian are never detected (the enemies-only invariant), and neither a RoeViolation
        // nor a Fratricide is ever raised - the golden's by-construction guarantee.
        var fx = BuildFixture(Seed, iff: false);
        for (var i = 0; i < 20 && !fx.Sim.BattleOver; i++)
        {
            fx.Sim.Tick(Tick);
            Pin(fx);
        }

        Assert.Null(ContactOn(fx.Shooter, fx.Friendly)); // not detected - same coalition, IFF off
        Assert.Null(ContactOn(fx.Shooter, fx.Civilian)); // not detected - same coalition, IFF off
        Assert.DoesNotContain(fx.Sim.Events, e => e.Type is SimEventType.RoeViolation or SimEventType.Fratricide);
    }

    // ---------------------------------------------------------------------
    // The ROE gates on the weapons release.
    // ---------------------------------------------------------------------

    [Fact]
    public void HostilesOnly_Holds_An_IFFSilent_Friendly()
    {
        // The discipline every existing scenario flies under: an unknown contact is held, so
        // no shot is released and no violation is logged.
        var fx = BuildFixture(Seed, roe: Roe.HostilesOnly);
        RunDetection(fx);

        var contact = LaunchContact(fx, fx.Friendly, Identification.Unknown);
        Assert.False(fx.Sim.Weapons.TryLaunchMissile(fx.Shooter, contact, fx.Type),
            "a HostilesOnly squadron must hold an unknown contact");
        Assert.DoesNotContain(fx.Sim.Events, e => e.Type == SimEventType.RoeViolation);
    }

    [Fact]
    public void WeaponsFree_Still_Holds_A_PosativelyIdentified_Friendly()
    {
        // The fratricide path runs through unknown / civilian contacts, never a known friendly:
        // even a weapons-free squadron holds a track its IFF confirms as one of its own.
        var fx = BuildFixture(Seed, friendlyIffSilent: false);
        RunDetection(fx);

        var contact = LaunchContact(fx, fx.Friendly, Identification.Friendly);
        Assert.False(fx.Sim.Weapons.TryLaunchMissile(fx.Shooter, contact, fx.Type),
            "a weapons-free squadron must still hold a positively identified friendly");
        Assert.DoesNotContain(fx.Sim.Events, e => e.Type is SimEventType.RoeViolation or SimEventType.Fratricide);
    }

    // ---------------------------------------------------------------------
    // The acceptance fixture: a WeaponsFree squadron produces a fratricide.
    // ---------------------------------------------------------------------

    [Fact]
    public void WeaponsFree_Engaging_An_Unknown_Friendly_Logs_A_RoeViolation()
    {
        // The release itself: the gate permits the shot (weapons-free, unknown contact) and the
        // release at a non-hostile is logged - deterministic at launch, independent of the hit.
        var fx = BuildFixture(Seed);
        RunDetection(fx);

        var contact = LaunchContact(fx, fx.Friendly, Identification.Unknown);
        Assert.True(fx.Sim.Weapons.TryLaunchMissile(fx.Shooter, contact, fx.Type),
            "a weapons-free squadron may release on an unknown contact");
        Assert.Contains(fx.Sim.Events, e => e.Type == SimEventType.RoeViolation);
    }

    [Fact]
    public void WeaponsFree_Engaging_A_Civilian_Logs_A_RoeViolation()
    {
        // The civilian path: releasing on neutral traffic is permitted under a weapons-free ROE
        // but is still a rules-of-engagement violation worth auditing.
        var fx = BuildFixture(Seed);
        RunDetection(fx);

        var contact = LaunchContact(fx, fx.Civilian, Identification.Neutral);
        Assert.True(fx.Sim.Weapons.TryLaunchMissile(fx.Shooter, contact, fx.Type),
            "a weapons-free squadron may release on a civilian contact");
        Assert.Contains(fx.Sim.Events, e => e.Type == SimEventType.RoeViolation);
    }

    [Fact]
    public void A_WeaponsFree_Squadron_Can_Produce_A_Fratricide()
    {
        // The acceptance: a weapons-free squadron engaging an IFF-silent friendly can score a
        // blue-on-blue. The shot is released through the live gate - logged as an ROE violation
        // (the release was at a non-hostile) - flies the tail-chase envelope, and the terminal
        // fuze raises the fratricide on the same-coalition hit. Seed 1003 at the 1 km range is
        // measured to hit (the fixture's RNG stream is deterministic per seed; re-pin if the
        // model shifts - exactly as the must-hit canaries pin one).
        var fx = BuildFixture(Seed);
        RunDetection(fx);

        var contact = LaunchContact(fx, fx.Friendly, Identification.Unknown);
        Assert.True(fx.Sim.Weapons.TryLaunchMissile(fx.Shooter, contact, fx.Type),
            "a weapons-free squadron may release on an unknown contact");
        Assert.Contains(fx.Sim.Events, e => e.Type == SimEventType.RoeViolation);

        RunFlyOut(fx);
        Assert.Contains(fx.Sim.Events, e => e.Type == SimEventType.Fratricide);
    }

    // ---------------------------------------------------------------------
    // The fixture.
    // ---------------------------------------------------------------------

    private const int Seed = 1003;

    /// <summary>The fixture battle: everything a test needs, including the pinned start points.</summary>
    private sealed record Fixture(
        BattleSimulation Sim, Aircraft Shooter, Aircraft Friendly, Aircraft Civilian,
        MissileType Type, Vec3 FriendlyStart, Vec3 CivilianStart);

    /// <summary>
    /// The fixture battle: a <paramref name="roe"/> Blue squadron (a <see cref="OrderKind.Hold"/>
    /// order - the pilot loiters without engaging, so the only release is the scripted gate
    /// shot), an IFF-<paramref name="friendlyIffSilent"/> friendly <paramref name="range"/> meters
    /// dead ahead, and a civilian transit <see cref="CivilianGap"/> meters further along the same
    /// line. <paramref name="iff"/> toggles the IFF model (off keeps the enemies-only picture).
    /// Every aircraft is pinned to its straight line by the run helpers (a pure tail-chase the
    /// launch gate's no-escape envelope allows).
    /// </summary>
    private static Fixture BuildFixture(int seed, Roe roe = Roe.WeaponsFree,
        bool friendlyIffSilent = true, bool iff = true, double range = DefaultRange)
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var f16 = roster["F-16 Fighting Falcon"];
        var type = catalog.Find("AIM-9X") ?? throw new InvalidOperationException("AIM-9X not in the catalog");

        var friendlyStart = ShooterStart + new Vec3(0, range, 0);
        var civilianStart = ShooterStart + new Vec3(0, range + CivilianGap, 0);

        var scenario = new Scenario
        {
            Name = "iff-roe-fixture",
            Era = Era.Modern,
            Weather = Weather.Clear(),
            Seed = seed,
            Iff = iff,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Wolfpack", Faction = Faction.Blue, Model = f16,
                    Start = ShooterStart,
                    Order = new SquadronOrder { Kind = OrderKind.Hold }, // loiter - the AI holds fire
                    Skill = 0.55, Count = 1,
                    Roe = roe,
                    // AIM-9X only, no guns: the scripted gate shot is the only release the
                    // launcher makes (its pilot cannot fire under a Hold order anyway).
                    Loadout = new Loadout(0, 0, 0).WithMissile(type, 4),
                },
            },
            Civilians = new List<CivilianSpec>
            {
                new()
                {
                    Name = "Clipper", Faction = Faction.Blue, Model = f16,
                    Start = civilianStart, Heading = North, Speed = TransitSpeed,
                },
            },
        }.WithMissileCatalog(catalog);

        var sim = scenario.Build();
        var shooter = sim.Aircraft.Single(a => a.Classification == Classification.Military && a.Faction == Faction.Blue);
        var civilian = sim.Aircraft.Single(a => a.Classification == Classification.Civilian);

        // The IFF-silent (or -answering) friendly: same coalition, added directly (a target, not
        // a combatant - no pilot, no weapons). IffOn false -> the sensors cannot confirm it -> unknown.
        var friendly = new Aircraft(sim.NextId())
        {
            Callsign = "Silent",
            Faction = Faction.Blue,
            Classification = Classification.Military,
            IffOn = !friendlyIffSilent,
            Model = f16,
            Loadout = new Loadout(0, 0, 0),
            Pos = friendlyStart,
            Heading = North,
            Speed = TransitSpeed,
            Fuel = f16.FuelCapacity,
        };
        sim.Aircraft.Add(friendly);

        SetStraight(shooter, ShooterStart);
        SetStraight(friendly, friendlyStart);
        SetStraight(civilian, civilianStart);

        return new Fixture(sim, shooter, friendly, civilian, type, friendlyStart, civilianStart);
    }

    /// <summary>Run the detection phase: enough ticks for the launcher's sensors to form and
    /// stamp the friendly / civilian tracks, pinning the geometry every tick.</summary>
    private static void RunDetection(Fixture fx) => Run(fx, 10);

    /// <summary>Run the fly-out phase until the missile resolves (hit or expiry) or the budget
    /// runs out, pinning the geometry every tick.</summary>
    private static void RunFlyOut(Fixture fx)
    {
        for (var i = 0; i < 600 && !fx.Sim.BattleOver; i++)
        {
            fx.Sim.Tick(Tick);
            Pin(fx);
            if (fx.Sim.Missiles.Count == 0) break; // the shot resolved
        }
    }

    private static void Run(Fixture fx, int ticks)
    {
        for (var i = 0; i < ticks && !fx.Sim.BattleOver; i++)
        {
            fx.Sim.Tick(Tick);
            Pin(fx);
        }
    }

    /// <summary>
    /// The launch contact for the gate: the identification the sensor stamped on the honest
    /// picture (asserted here - it must be the expected value), on the target's true kinematics.
    ///
    /// <para>Why the clean kinematics: the launch gate's no-escape envelope quantizes the
    /// target's <i>estimated</i> velocity into a speed band, and a raw sensor track re-noises
    /// its position every tick - its velocity estimate random-walks hundreds of m/s tick to
    /// tick, so the band it lands in is seed luck, not fixture geometry (measured: a 4 km
    /// tail-chase launches on ~1 of 14 detection ticks). The suite's gate tests use a clean
    /// synthetic track for exactly this reason (<see cref="SimFixture.ContactFlying"/> /
    /// <see cref="SimFixture.ContactOn"/>). Here the launch contact keeps the honest part - the
    /// <see cref="Identification"/> the sensor actually stamped - on the target's true
    /// position / velocity: the converged-track idealization. The detection test above pins the
    /// honest identification chain end-to-end; this pins what the gate does with it.</para>
    /// </summary>
    private static Contact LaunchContact(Fixture fx, Aircraft target, Identification expected)
    {
        var sensor = ContactOn(fx.Shooter, target);
        Assert.NotNull(sensor); // the honest picture detected it
        Assert.Equal(expected, sensor!.Identification); // the stamp the gate reads
        return new Contact
        {
            TargetId = target.Id,
            EstimatedPosition = target.Pos,
            EstimatedVelocity = target.Velocity,
            Range = (target.Pos - fx.Shooter.Pos).Length,
            Quality = 1.0,
            Source = sensor.Source,
            Identification = sensor.Identification,
        };
    }

    /// <summary>The launcher's contact on <paramref name="target"/> (null if not detected).</summary>
    private static Contact? ContactOn(Aircraft shooter, Aircraft target) =>
        shooter.Contacts.FirstOrDefault(c => c.TargetId == target.Id);

    // --- the non-maneuvering pin (mirrors the canary) -------------------------

    private static void SetStraight(Aircraft a, Vec3 start)
    {
        a.Pos = start;
        a.PrevPos = start;
        a.Heading = North;
        a.Speed = TransitSpeed;
        a.ClimbRate = 0.0;
        a.Bank = 0.0;
        a.RollAttitude = 0.0;
        a.Throttle = 1.0;
        a.Afterburner = false;
    }

    private static void Pin(Fixture fx)
    {
        var dir = Vec3.FromHeading(North);
        PinAircraft(fx.Sim, fx.Shooter, ShooterStart, dir);
        PinAircraft(fx.Sim, fx.Friendly, fx.FriendlyStart, dir);
        PinAircraft(fx.Sim, fx.Civilian, fx.CivilianStart, dir);
    }

    private static void PinAircraft(BattleSimulation sim, Aircraft a, Vec3 start, Vec3 dir)
    {
        var pos = start + dir * (TransitSpeed * sim.Time);
        a.Pos = pos;
        a.PrevPos = pos - dir * (TransitSpeed * Tick);
        a.Heading = North;
        a.Speed = TransitSpeed;
        a.ClimbRate = 0.0;
        a.Bank = 0.0;
        a.RollAttitude = 0.0;
    }
}