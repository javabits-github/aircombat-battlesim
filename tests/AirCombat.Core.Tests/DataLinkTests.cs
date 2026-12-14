using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Core.Tests;

/// <summary>
/// T3.2(e): the datalink is not ideal. A shared picture arrives
/// <see cref="DatalinkPhysics.Latency"/> seconds late (a shared track's position is stale
/// by that much), and each shared contact's quality is degraded by the range from the
/// receiver to the target (a far track is a faint one). The pre-T3.2(e) link was ideal:
/// instant, full quality, from any distance.
/// </summary>
public class DataLinkTests
{
    private const double Tick = 0.1; // sim seconds per tick, matches the terminal

    // --- The link-quality curve ----------------------------------------------------

    [Fact]
    public void Link_Quality_Is_Full_At_Zero_And_Falls_With_Range()
    {
        Assert.Equal(1.0, DatalinkPhysics.QualityFactor(0), 9);
        Assert.Equal(0.5, DatalinkPhysics.QualityFactor(DatalinkPhysics.HalfRange), 9);

        // Monotone decreasing, bounded in (0, 1].
        var last = double.PositiveInfinity;
        for (var d = 0.0; d <= 500_000; d += 10_000)
        {
            var q = DatalinkPhysics.QualityFactor(d);
            Assert.InRange(q, 0.0, 1.0);
            Assert.True(q < last, $"QualityFactor must fall with range (d={d} m)");
            last = q;
        }
    }

    // --- The shared picture ----------------------------------------------------------

    /// <summary>
    /// A blue observer (10 km radar) and a blue ally (45 km radar) with a red target
    /// between them: the ally detects, the observer does not, and the link carries the
    /// ally's track to the observer.
    /// </summary>
    private static (BattleSimulation Sim, Aircraft Observer, Aircraft Ally, Aircraft Target) ShareGeometry()
    {
        var sim = NewSim(width: 100_000, depth: 40_000);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 8_000), model: ConvModel(radarRange: 10_000));
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(15_000, 20_000, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer);
        sim.Aircraft.Add(ally);
        sim.Aircraft.Add(target);
        return (sim, observer, ally, target);
    }

    [Fact]
    public void No_Data_Link_No_Shared_Picture()
    {
        var sim = NewSim(width: 100_000, depth: 40_000);
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(5_000, 20_000, 8_000),
            model: ConvModel(radarRange: 10_000, dataLink: false));
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(15_000, 20_000, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000), model: ConvModel());
        sim.Aircraft.Add(observer);
        sim.Aircraft.Add(ally);
        sim.Aircraft.Add(target);

        sim.Sensors.UpdateContacts();
        sim.DataLink.Update(); // at t=0 the link's buffer holds only the current picture

        // The observer's own sensors do not reach the target, and with no data link there
        // is nothing to share: its picture is empty.
        Assert.Empty(observer.Contacts);
    }

    [Fact]
    public void Shared_Contact_Quality_Falls_With_Range()
    {
        // A wide box so one receiver sits ~199 km from the target: far enough that the
        // link degrades the track strongly, while a second receiver sits 10 km out (nearly
        // full quality). The sharer's contact is fabricated at full quality, so the
        // received quality is exactly the link factor - no sensor noise to argue about.
        var sim = NewSim(width: 500_000, depth: 400_000);
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(195_000, 200_000, 8_000));
        var near = NewAircraft(sim, Faction.Blue, new Vec3(190_000, 200_000, 8_000), model: ConvModel(radarRange: 5_000));
        var far = NewAircraft(sim, Faction.Blue, new Vec3(1_000, 200_000, 8_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(200_000, 200_000, 8_000));
        sim.Aircraft.Add(ally);
        sim.Aircraft.Add(near);
        sim.Aircraft.Add(far);
        sim.Aircraft.Add(target);

        ally.OwnContacts.Add(ContactOn(target, ally.Pos)); // a full-quality track on the target

        sim.DataLink.Update(); // at t=0 the link's buffer holds only the current picture

        var nearQuality = near.Contacts.Single(c => c.TargetId == target.Id).Quality;
        var farQuality = far.Contacts.Single(c => c.TargetId == target.Id).Quality;

        // The received quality is exactly the sharer's quality (1.0) times the link factor
        // at the receiver->target range...
        Assert.Equal(DatalinkPhysics.QualityFactor((near.Pos - target.Pos).Length), nearQuality, 9);
        Assert.Equal(DatalinkPhysics.QualityFactor((far.Pos - target.Pos).Length), farQuality, 9);

        // ...so the near receiver gets (nearly) the sharer's full quality, and the far one a
        // strongly degraded track (below the default-skill pilot's 0.45 launch bar).
        Assert.True(nearQuality > 0.98, $"near: {nearQuality}");
        Assert.True(farQuality < 0.6, $"far: {farQuality}");
    }

    [Fact]
    public void Shared_Contacts_Are_Delayed_By_The_Latency()
    {
        var (sim, observer, ally, target) = ShareGeometry();
        target.Heading = 90; // east
        target.Speed = 500;  // m/s

        for (var i = 0; i < 30; i++)
            sim.Tick(Tick); // 3 s of flight

        var own = ally.OwnContacts.Single(c => c.TargetId == target.Id);
        var shared = observer.Contacts.Single(c => c.TargetId == target.Id);

        // The sharer's fresh track is close to the truth (sensor error + smoothing lag)...
        var ownError = (own.EstimatedPosition - target.Pos).Length;
        Assert.True(ownError < 450, $"the sharer's own track is {ownError} m from the truth");

        // ...while the receiver's shared track is the picture from Latency seconds ago: the
        // target has moved on by v*Latency since, so the shared estimate sits ~that far
        // behind the truth (+/- the sensor error). A current-quality track would sit within
        // the ownError bound above, so this window is unambiguously "stale".
        var staleness = (shared.EstimatedPosition - target.Pos).Length;
        var expected = target.Speed * DatalinkPhysics.Latency; // ~ 500 m
        Assert.InRange(staleness, expected * 0.3, expected * 1.7);
    }

    // --- Jamming (the degraded picture under jamming) -------------------------------

    /// <summary>
    /// The observer's 5 km radar does not reach the target, so the observer relies on the
    /// shared picture; the ally (45 km radar) detects it and shares it. The target carries
    /// a 10 km jammer envelope (the standard 3 kW jammer). <paramref name="targetX"/>
    /// places the target along the x axis (the observer sits at x=0, the ally at x=20 km);
    /// <paramref name="targetJams"/> toggles the jammer. Returns the quality of the
    /// target's contact in the observer's picture. The subsystems are driven in the tick
    /// order (sensors -> EW -> datalink) rather than with a full tick, so the geometry is
    /// exactly as placed (no flight) and the jammer state has propagated (X12).
    /// </summary>
    private static double ObserverSharedQuality(bool targetJams, double targetX)
    {
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 20_000, 8_000), model: ConvModel(radarRange: 5_000));
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(20_000, 20_000, 8_000), model: ConvModel(radarRange: 45_000));
        var target = NewAircraft(sim, Faction.Red, new Vec3(targetX, 20_000, 8_000), model: ConvModel(jammerRange: 10_000));
        sim.Aircraft.Add(observer);
        sim.Aircraft.Add(ally);
        sim.Aircraft.Add(target);
        target.JammerOn = targetJams;
        sim.AddEwSuite(new ElectronicWarfareSuite { Aircraft = target });

        sim.Sensors.UpdateContacts();          // the ally detects the target; the observer does not
        sim.GetEwSuite(target.Id)!.Update(sim); // the pilot's intent -> the jammer transmits
        sim.DataLink.Update();                 // the observer merges the shared picture
        return observer.Contacts.Single(c => c.TargetId == target.Id).Quality;
    }

    [Fact]
    public void Jamming_Near_The_Receiver_Degrades_The_Shared_Picture()
    {
        // Target 8 km from the observer: inside the observer's 10 km jammer envelope (so
        // its jamming loads the observer's link) but outside the ally's 10 km envelope
        // (12 km), so the ally's own track quality is unaffected. The range factor and the
        // sharer's quality are identical in both cases, so the only difference - and the
        // ratio of the two received qualities - is the link's jamming factor.
        var control = ObserverSharedQuality(targetJams: false, targetX: 8_000);
        var jammed = ObserverSharedQuality(targetJams: true, targetX: 8_000);

        Assert.True(jammed < control, $"jammed {jammed} should be < unjammed {control}");

        var expected = JammingPhysics.QualityFactor(
            JammingPhysics.Load(8_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity));
        Assert.Equal(expected, jammed / control, 2); // ~ 15% of the unjammed quality
    }

    [Fact]
    public void Jammer_Out_Of_The_Receiver_Envelope_Does_Not_Degrade_The_Link()
    {
        // Target 15 km from the observer: outside the 10 km jammer envelope, so its
        // jamming does not reach the observer's link - the shared picture is undegraded.
        var control = ObserverSharedQuality(targetJams: false, targetX: 15_000);
        var jammed = ObserverSharedQuality(targetJams: true, targetX: 15_000);
        Assert.Equal(control, jammed, 2); // no degradation: the jammer is out of range
    }

    // --- Explicit ordering (T3.4) ----------------------------------------------------

    [Fact]
    public void Contact_Pictures_Are_Sorted_By_Target_Id()
    {
        // The merge is a "best quality per target" reduction, so the *contact a target
        // has* is order-independent; but the *order of the list* is a contract - consumers
        // break ties by list position (a pilot's first head-on threat, a SAM's nearest-
        // target tie). T3.4 makes that order explicit: sorted by target id, not whatever
        // the backing Dictionary happened to enumerate. Fabricate the sharer's contacts in
        // a deliberately non-id order (ids are assigned in creation order, so this is
        // [4, 2, 3]) and check the receiver's picture comes out sorted ([2, 3, 4]). On the
        // pre-T3.4 code this list came out in insertion order and the assertion would fail.
        var sim = NewSim();
        var observer = NewAircraft(sim, Faction.Blue, new Vec3(0, 20_000, 8_000),
            model: ConvModel(radarRange: 1_000)); // its own radar reaches nothing
        var ally = NewAircraft(sim, Faction.Blue, new Vec3(10_000, 20_000, 8_000));
        var t0 = NewAircraft(sim, Faction.Red, new Vec3(20_000, 20_000, 8_000));
        var t1 = NewAircraft(sim, Faction.Red, new Vec3(25_000, 20_000, 8_000));
        var t2 = NewAircraft(sim, Faction.Red, new Vec3(30_000, 20_000, 8_000));
        sim.Aircraft.Add(observer);
        sim.Aircraft.Add(ally);
        sim.Aircraft.Add(t0);
        sim.Aircraft.Add(t1);
        sim.Aircraft.Add(t2);

        // The sharer's own picture, highest id first (the observer's 1 km radar sees none
        // of them, so the observer's picture is purely the shared one).
        ally.OwnContacts.Add(ContactOn(t2, ally.Pos));
        ally.OwnContacts.Add(ContactOn(t0, ally.Pos));
        ally.OwnContacts.Add(ContactOn(t1, ally.Pos));

        sim.DataLink.Update(); // at t=0 the buffer holds only the current picture

        var ids = observer.Contacts.Select(c => c.TargetId).ToList();
        Assert.Equal(new[] { t0.Id, t1.Id, t2.Id }, ids); // sorted ascending, not [t2, t0, t1]
    }
}
