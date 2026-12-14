using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// T4.1(f): the mutation check - proof that the validation harness can detect a real
/// regression, not just a changed number. The model is deliberately degraded (a missile
/// with no motor: <c>BoostThrust</c> + <c>SustainThrust</c> zeroed on every catalog
/// missile), the canonical matrix is run against it, and the matrix must FAIL.
///
/// <para><b>Data-level mutation.</b> The test builds a mutated copy of the catalog and
/// passes it to <see cref="ValidationMatrix.Run"/> - the same seam the terminal's
/// <c>--validate</c> uses for the <c>data/</c> catalog. No production code, no JSON file,
/// and no <c>pk</c> value is touched: the degradation is a physical one (the motor),
/// exactly what a real regression looks like, and it propagates through both halves of the
/// T4.1 unification (the gate's no-escape integration and the flyout share the same
/// `MissileKinematics` energy model, so a dead motor shrinks the launch envelope and
/// collapses every flight - the missile leaves the rail at its inherited speed and then
/// decays under drag).</para>
///
/// <para><b>A zero motor and a halved one.</b> A dead motor is unambiguous: the gate's
/// no-escape integration shrinks the envelope to almost nothing and every flight collapses
/// under drag, so the missiles that still fire (point-blank, on the launcher's inherited
/// speed) cannot damage a defending target - the dead-weapon guard fires for every missile
/// that shot and never damaged anything (all four in the T4.3(d) measurement: 2 / 17 / 3 /
/// 29 shots in F16vMig29), and the Blue kill rate (1.97 &lt; 2.048), the kill ratio (1.36
/// &lt; 1.5), the three missile Pk floors (AIM-120D 0/2, R-73
/// 0/29, AIM-9X 0/17), and the gun Pk (0.00392 &lt; 0.00394) fall out too - 10 failing
/// checks; only the Red kill rate (1.45 against the 1.5 ceiling), the direction, the
/// time-to-kill (480 s in [351.68, 527.52]), and the R-27 Pk (0 in [0, 0.02]) stay in
/// band. The F22vSu35 leg is the same shape (187/32: 10 failures - the Blue rate 1.87
/// &lt; 2.288, the four Pk floors, all four guards - the R-73's single reaching shot is
/// a Miss, not a damaging hit, so its guard fires there too - and the gun 0.00254 &lt; 0.00292;
/// the time-to-kill (581.8 s in [408.24, 612.36]) stays in band this time: the (d)
/// baseline's later first kill pulled the ceiling up).
/// A 50% motor cut is subtler: the missiles still fly (slower, shorter), so the
/// dead-weapon guard stays silent (every missile that fires still damages something).
/// T4.1e narrowed the guard
/// headroom to +/-20% precisely so this case is no longer absorbed: measured over the
/// T4.3(d) 100-seed baseline, halving every missile's thrust fails three checks in
/// F16vMig29 - one Pk *ceiling* and two *floors* (the AIM-120D 0.03058 &gt; 0.01654
/// ceiling; the R-73 0.00325 &lt; 0.00538 floor; the AIM-9X 0 &lt; 0.00478 floor: the
/// gate's shrunken envelope admits fewer launches - 654 / 308 / 244 against the
/// 798 / 893 / 669 baseline - and the shorter terminal flight loses less energy to
/// seeker noise, so the AIM-120D's Pk rises out of the band while the IR Pks fall -
/// the R-73 to 0.00325, under its floor; the AIM-9X to zero (five damaging Hits, no
/// kills); the AIM-9X flipped from *inside* its band on the T4.3(b) re-derivation to a
/// ceiling failure on the T4.3(c) one, and back to a floor failure here - the
/// T4.3(d) baseline's IR Pk rose 0.00376->0.00598, dragging its floor up to 0.00478,
/// and the Blue rate (2.51 in [2.048, 3.072]) and the gun (0.00447 in [0.00394,
/// 0.00591]) pass where the (c) bands failed them) -
/// and three in F22vSu35 (the AIM-120D 0.04988 (43/862) overshoots the 0.0309
/// ceiling, the AIM-9X 0.0056 (2/357) overshoots the 0.00412 ceiling, the R-73
/// 0.00422 (1/237) undershoots the 0.00446 floor - the (d) baseline's radar/IR Pks
/// fell (the AIM-120D 0.04307->0.02575, the AIM-9X 0.00706->0.00343 - the notch),
/// dragging their ceilings down with them (0.05168->0.0309, 0.00847->0.00412), and the
/// leg's own Pks moved with the re-shaped dynamics; the R-77's 0.0101 (5/495) and the
/// gun's 0.00334 (327/97 809) stay inside their bands). <see
/// cref="Halved_Missile_Motor_Fails_The_Matrix"/> pins the F-16vMiG-29 leg: the Pk /
/// kill-rate bands, not the guard, are its detectors. (See <c>docs/validation.md</c>.)
/// </para>
///
/// <para><b>Why the aggregate kill rate is not the assertion.</b> Under the T4.1(b) gate a
/// dead-motor missile is still *launched* at close range (the gate's envelope is small, not
/// zero) and inherits the launcher's speed, so it can score point-blank; the gun is
/// unaffected. An aggregate kill rate can therefore stay inside its band even though every
/// missile is broken - in the T4.3(d) measurement the Red rate does (1.45 against the
/// 1.5 ceiling; the gun does all 342 kills, both sides') - but that is a coincidence of how far the
/// mutation moves the aggregate, not a guarantee: the Blue rate (1.97 against the 2.048
/// floor) happens to fall out in this measurement, and a slightly different mutation size
/// would not. The unambiguous detector is the dead-weapon guard
/// (a weapon that fired but never produced a <c>Kill</c> or <c>Hit</c>), which the test
/// asserts alongside the general failure.</para>
///
/// <para><b>100 seeds, not fewer - hence nightly (J5).</b> At a small seed count the
/// *unmutated* matrix can fail on sampling noise (a low-kill weapon dropping to zero kills
/// trips the dead-weapon guard), so "the matrix fails" would not be a discriminating
/// assertion. At the documented 100-seed baseline the only failing check is the R-27
/// dead-weapon guard (C2's re-shaped dynamics put the R-27 back to a dead weapon - 641
/// shots, 0 damaging hits; pinned by the <c>OutcomeDistributionTests</c> canary), and the
/// zero-motor mutation trips that same guard on *every* missile it fires, so a failure of
/// the mutated run is still attributable to the mutation. These two checks are therefore
/// tagged <c>Nightly</c>: the PR gate runs the 20-seed subset (a cheaper signal), while
/// the full 100-seed mutation check runs nightly and before a release, where its
/// discriminating power is what matters.</para>
///
/// <para><b>Only the missile-dependent engagements move.</b> The WWII dogfight is guns-only
/// (no missiles in the era), so its aggregate is byte-identical under the mutation and
/// stays in band: the harness flags exactly what the regression touched, and nothing else.
/// The test runs the F-16vMiG-29 engagement - the most heavily banded of the three - and
/// asserts the matrix fails.</para>
/// </summary>
public class MutationCheckTests
{
    [Fact, Trait("Category", "Slow"), Trait("Category", "Nightly")]
    public void Dead_Missile_Motor_Fails_The_Matrix()
    {
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var mutated = new MissileCatalog(catalog.Missiles.Select(ZeroThrust));

        var aggregate = ValidationMatrix.Run(
            CanonicalEngagements.F16vMig29, roster, mutated, ValidationMatrix.DefaultSeeds);
        var checks = ValidationMatrix.Check(aggregate).ToList();
        var failed = checks.Where(c => !c.Pass).Select(c => c.Describe()).ToList();

        // The acceptance: the matrix FAILS, and the failure is attributable to the
        // degraded missiles - a weapon that fired but never damaged a target (no Kill,
        // no Hit) trips the dead-weapon guard. Under the honest gate the dead missiles can
        // still score point-blank, so the aggregate kill-rate band is not a reliable
        // detector; the guard is.
        Assert.True(failed.Count > 0,
            "zeroing every missile's motor left the F16vMig29 matrix in band — the harness " +
            $"cannot detect a regression that kills missile performance (kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##})");

        Assert.True(checks.Any(c => !c.Pass && c.Check.StartsWith("Dead weapon")),
            "missiles that fired without damaging a target must trip the dead-weapon guard");
    }

    [Fact, Trait("Category", "Slow"), Trait("Category", "Nightly")]
    public void Halved_Missile_Motor_Fails_The_Matrix()
    {
        // The T4.1e sensitivity reference: a 50% motor cut is no longer absorbed by the
        // guard headroom (+/-20%). The dead-weapon guard stays silent here (the halved
        // missiles still damage something), so the detectors are the Pk / kill-rate
        // bands: assert at least one of them fails, not an exact set - in the T4.3(d)
        // measurement it is one Pk ceiling and two floors (the AIM-120D ceiling; the
        // R-73 and the AIM-9X floors - the latter flipped from a ceiling failure on the
        // T4.3(c) re-derivation), and the set will move with the model.
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var mutated = new MissileCatalog(catalog.Missiles.Select(HalveThrust));

        var aggregate = ValidationMatrix.Run(
            CanonicalEngagements.F16vMig29, roster, mutated, ValidationMatrix.DefaultSeeds);
        var checks = ValidationMatrix.Check(aggregate).ToList();
        var failed = checks.Where(c => !c.Pass).Select(c => c.Describe()).ToList();

        Assert.True(failed.Count > 0,
            $"halving every missile's motor left the F16vMig29 matrix in band — the harness " +
            $"cannot detect a 50% regression in missile performance (kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##})");
        Assert.True(failed.Any(f => f.Contains("Pk (") || f.Contains("kill rate")),
            "a halved motor must fail at least one Pk or kill-rate band: " + string.Join("; ", failed));
    }

    /// <summary>
    /// A hand clone of the type with the motor replaced (<see cref="MissileType"/> is
    /// init-only, so there is no shallow-copy shortcut): <paramref name="boostThrust"/> /
    /// <paramref name="sustainThrust"/> set, every other property verbatim. The energy
    /// model stays active (mass/area/cd unchanged), so the missile leaves the rail at its
    /// inherited speed and then flies the modified thrust profile under drag.
    /// </summary>
    private static MissileType CloneWith(MissileType t, double boostThrust, double sustainThrust) => new()
    {
        Name = t.Name,
        FoxNumber = t.FoxNumber,
        IsRadarGuided = t.IsRadarGuided,
        IsAntiRadiation = t.IsAntiRadiation,
        Speed = t.Speed,
        MaxRange = t.MaxRange,
        LaunchRange = t.LaunchRange,
        LockRange = t.LockRange,
        MaxAspect = t.MaxAspect,
        MaxTurnG = t.MaxTurnG,
        Pk = t.Pk,
        Proximity = t.Proximity,
        LethalRadius = t.LethalRadius,
        WarheadClass = t.WarheadClass, // F3: the mutation is physical (the motor) only - the
        FuzeArmTime = t.FuzeArmTime,   // warhead class/fuze stay verbatim with the source type
        SeekerRange = t.SeekerRange,
        SeekerError = t.SeekerError,
        MinLaunchRange = t.MinLaunchRange,
        ReacquireDelay = t.ReacquireDelay,
        LaunchMass = t.LaunchMass,
        PropellantMass = t.PropellantMass,
        BoostThrust = boostThrust,
        BoostTime = t.BoostTime,
        SustainThrust = sustainThrust,
        SustainTime = t.SustainTime,
        ReferenceArea = t.ReferenceArea,
        Cd0 = t.Cd0,
        ClMax = t.ClMax,
        LoftAngle = t.LoftAngle,
    };

    /// <summary>
    /// A copy of the type with no motor at all: <c>BoostThrust</c> and <c>SustainThrust</c>
    /// zeroed, every other property verbatim. The energy model stays active (mass/area/cd
    /// unchanged), so the missile leaves the rail at its inherited speed and then decays
    /// under drag - a catastrophic range collapse.
    /// </summary>
    private static MissileType ZeroThrust(MissileType t) => CloneWith(t, 0, 0);

    /// <summary>
    /// A copy of the type with a halved motor: <c>BoostThrust</c> and <c>SustainThrust</c>
    /// at 50%, every other property verbatim. The missile still flies - slower and shorter
    /// than the design profile: a 50% regression in missile performance, the sensitivity
    /// reference the T4.1e guard headroom must catch.
    /// </summary>
    private static MissileType HalveThrust(MissileType t) => CloneWith(t, t.BoostThrust / 2, t.SustainThrust / 2);
}
