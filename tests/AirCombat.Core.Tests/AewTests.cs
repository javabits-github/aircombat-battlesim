using AirCombat.Core;
using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// K1 — the AWACS: a role-tagged airframe whose big radar extends the faction picture
/// through the existing sensor/data-link machinery (decision 7: no new entity kind, no
/// new C2 system — an AWACS is an aircraft with a long-range radar and a data link).
///
/// <para>The acceptance claim is measurability: with the E-3 fielded, the faction's
/// fighters hold a track on a target far beyond their own sensors' reach from the very
/// first ticks (the data link shares the current-tick picture — zero latency at the
/// cold start, ramping to its 1 s figure); without it, the same fighters hold nothing.
/// The contrast pair below pins both halves on identical geometry and seed, and the
/// discipline half pins that the AWACS crew takes no targets under an Engage order
/// (the acquisition gate in <c>AcquireTarget</c>): it holds its station instead of
/// charging into a fight it cannot — or should not — fight.</para>
///
/// <para><b>The pins are contact-presence and quality, not engagement outcomes.</b> At
/// 200 km the fighter intercepts without latching a target (the weapon envelope is far
/// shorter), so <c>TargetId</c> stays null — the picture is the measurable, and the
/// terminal-Pk roll is a stochastic draw that must not be pinned (the canary
/// convention). Quality pins are the measured figures (E-3's own track ~0.75 at 250 km;
/// the shared track arrives degraded by the data link's quality factor, ~0.38).</para>
///
/// <para><b>The golden is untouched:</b> no canonical scenario fields an AWACS (K1
/// adds the airframe data, not the fielding — a deliberate follow-up unit), so the
/// golden canary in the Slow gate is inert to these tests.</para>
/// </summary>
public class AewTests
{
    private const double Tick = 0.1;

    // The measured fixture (seed 1003, 500 km box): the F-16 CAP flies north from
    // (250, 200) km under an Engage order; the MiG-29 sweep flies south from (250, 400)
    // km — 200 km apart, far beyond the F-16's own radar, so only the E-3's 450 km
    // radar can see the sweep. The E-3 orbits its station at (250, 150) km under the
    // same Engage order — the discipline test rides the same fixture.
    private static readonly Vec3 F16Start = new(250_000, 200_000, 8_000);
    private static readonly Vec3 MigStart = new(250_000, 400_000, 8_000);
    private static readonly Vec3 AewStart = new(250_000, 150_000, 8_000);
    private const int Seed = 1003;
    private const int WindowTicks = 200; // 20 s — the closing geometry stays far out of weapon range

    private static readonly Lazy<IReadOnlyDictionary<string, AircraftModel>> Roster = new(
        () => AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir()));

    /// <summary>
    /// The picture, with the E-3: it detects the MiG sweep on the first tick (250 km,
    /// its own radar's reach) and the data link shares the track with the F-16 on that
    /// same first tick — degraded by the link's quality factor, but a track. The F-16
    /// never latches a target (the envelope is far shorter than 200 km — the picture is
    /// the point, not the shot), and the E-3's own crew takes nothing: it holds its
    /// station (Loiter) under the Engage order for the whole window.
    /// </summary>
    [Fact]
    public void Aew_Extends_The_Faction_Picture_From_The_First_Tick()
    {
        var (sim, f16, mig, aewOpt, pilotF16, pilotAewOpt) = Build(withAew: true);
        Assert.NotNull(aewOpt);
        Assert.NotNull(pilotAewOpt);
        var aew = aewOpt!;
        var pilotAew = pilotAewOpt!;

        double? e3Quality = null;
        double? sharedQuality = null;
        var aewStates = new HashSet<PilotState>();
        for (var i = 0; i < WindowTicks; i++)
        {
            sim.Tick(Tick);
            var e3Track = aew.OwnContacts.FirstOrDefault(c => c.TargetId == mig.Id);
            if (e3Track is not null && e3Quality is null) e3Quality = e3Track.Quality;
            var shared = f16.Contacts.FirstOrDefault(c => c.TargetId == mig.Id);
            if (shared is not null && sharedQuality is null) sharedQuality = shared.Quality;
            aewStates.Add(pilotAew.State);
        }

        // The E-3 sees the sweep on the very first tick — its 450 km radar reaches the
        // 250 km geometry immediately (measured: tick 0, quality 0.752).
        Assert.NotNull(e3Quality);
        Assert.Equal(0.75, e3Quality.Value, 2);

        // The F-16 holds the shared track from the first tick too (measured: tick 0,
        // quality 0.38 — the data link's range-degraded share of the E-3's picture).
        Assert.NotNull(sharedQuality);
        Assert.Equal(0.38, sharedQuality.Value, 2);

        // No god view either way: the fighter never latches what it cannot shoot (the
        // weapon envelope is far inside 200 km), and the AWACS crew takes no targets —
        // the acquisition discipline gate holds it in Loiter under the Engage order.
        Assert.Null(pilotF16.TargetId);
        Assert.Null(pilotAew.TargetId);
        Assert.Equal(new[] { PilotState.Loiter }, aewStates);
    }

    /// <summary>
    /// The contrast half: the same geometry and seed without the E-3. The F-16's own
    /// radar cannot reach the 200 km sweep and there is no other picture source, so the
    /// fighter holds nothing for the whole window — the AWACS is what extends the
    /// faction's reach, measured as the presence (or absence) of the track.
    /// </summary>
    [Fact]
    public void Without_Aew_The_Fighter_Holds_No_Long_Range_Picture()
    {
        var (sim, f16, mig, aew, pilotF16, _) = Build(withAew: false);
        Assert.Null(aew); // the fixture fielded no AWACS

        for (var i = 0; i < WindowTicks; i++)
        {
            sim.Tick(Tick);
            Assert.DoesNotContain(f16.Contacts, c => c.TargetId == mig.Id);
        }

        // The MiG is symmetric — neither side sees the other without the E-3.
        Assert.Empty(mig.Contacts);
        Assert.Null(pilotF16.TargetId);
    }

    /// <summary>
    /// The determinism twin: two independent builds of the AWACS fixture (same seed)
    /// produce the same picture tick for tick — the data-link share of an AWACS track
    /// is a pure function of the battle state (the determinism claim applied to the
    /// C2 path K1 exercises).
    /// </summary>
    [Fact]
    public void Aew_Picture_Is_Deterministic()
    {
        List<string> Snapshot()
        {
            var (sim, f16, _, aewOpt, _, _) = Build(withAew: true);
            var aew = aewOpt!;
            var lines = new List<string>();
            for (var i = 0; i < WindowTicks; i++)
            {
                sim.Tick(Tick);
                lines.Add($"{sim.Time:0.0}|{f16.Contacts.Count}|{aew.OwnContacts.Count}|" +
                    $"{f16.Fuel:0.0}|{f16.Pos.X:0.0},{f16.Pos.Y:0.0},{f16.Pos.Z:0.0}");
            }
            return lines;
        }

        Assert.Equal(Snapshot(), Snapshot());
    }

    /// <summary>
    /// Builds the measured fixture: F-16 CAP + MiG-29 sweep (+ optionally the E-3),
    /// seed 1003, 500 km box, all under Engage orders on the north-south axis.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft F16, Aircraft Mig, Aircraft? Aew,
        Pilot PilotF16, Pilot? PilotAew) Build(bool withAew)
    {
        var roster = Roster.Value;
        var squadrons = new List<SquadronSpec>
        {
            new()
            {
                Name = "BlueCap", Faction = Faction.Blue, Model = roster["F-16 Fighting Falcon"],
                Start = F16Start, Count = 1,
                Order = new SquadronOrder { Kind = OrderKind.Engage, Point = new Vec3(250_000, 450_000, 8_000) },
            },
            new()
            {
                Name = "RedSweep", Faction = Faction.Red, Model = roster["MiG-29 Fulcrum"],
                Start = MigStart, Count = 1,
                Order = new SquadronOrder { Kind = OrderKind.Engage, Point = new Vec3(250_000, 150_000, 8_000) },
            },
        };
        if (withAew)
        {
            squadrons.Add(new()
            {
                Name = "BlueAew", Faction = Faction.Blue, Model = roster["E-3 Sentry"],
                Start = AewStart, Count = 1,
                Order = new SquadronOrder { Kind = OrderKind.Engage, Point = new Vec3(250_000, 450_000, 8_000) },
            });
        }

        var sim = new Scenario
        {
            Name = withAew ? "aew-on" : "aew-off",
            Era = Era.Modern,
            Area = BattleArea.ForEra(Era.Modern, 500_000),
            Seed = Seed,
            Squadrons = squadrons,
        }.WithMissileCatalog(TestData.MissileCatalog()).Build();

        var f16 = sim.Aircraft.Single(x => x.Model.Name == "F-16 Fighting Falcon");
        var mig = sim.Aircraft.Single(x => x.Model.Name == "MiG-29 Fulcrum");
        var aew = sim.Aircraft.FirstOrDefault(x => x.Model.Name == "E-3 Sentry");
        return (sim, f16, mig, aew, sim.GetPilot(f16.Id)!,
            aew is null ? null : sim.GetPilot(aew.Id));
    }
}