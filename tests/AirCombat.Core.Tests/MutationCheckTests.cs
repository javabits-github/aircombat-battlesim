using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Validation;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// T4.1(f): the mutation check — proof that the validation harness can detect a real
/// regression, not just a changed number. The model is deliberately degraded (a missile
/// with no motor: <c>BoostThrust</c> + <c>SustainThrust</c> zeroed on every catalog
/// missile), the canonical matrix is run against it, and the matrix must FAIL.
///
/// <para><b>Data-level mutation.</b> The test builds a mutated copy of the catalog and
/// passes it to <see cref="ValidationMatrix.Run"/> — the same seam the terminal's
/// <c>--validate</c> uses for the <c>data/</c> catalog. No production code, no JSON file,
/// and no <c>pk</c> value is touched: the degradation is a physical one (the motor),
/// exactly what a real regression looks like, and it propagates through both halves of the
/// T4.1 unification (the gate's no-escape integration and the flyout use the same
/// <c>MissileKinematics</c>, so a dead motor shrinks the launch envelope and collapses
/// every flight — the missile leaves the rail at its inherited speed and then decays under
/// drag).</para>
///
/// <para><b>A zero motor and a halved one.</b> A dead motor is unambiguous: the gate's
/// no-escape integration shrinks the envelope to almost nothing and every flight collapses
/// under drag, so the missiles that still fire (point-blank, on the launcher's inherited
/// speed) cannot damage a defending target — the dead-weapon guard fires for every missile
/// that shot and never damaged anything (all four in the T4.2(b) measurement: 1 / 4 / 7 /
/// 15 shots), and the Blue kill rate (2.95 &lt; 3.736), the ratio (1.43 &lt; 2.0), the
/// three missile Pk floors, and the gun Pk (0.00488 &lt; 0.00507) fall out too — 10
/// failing checks; only the Red kill rate (2.07), the direction, the time-to-kill
/// (436.6 s in [335.84, 503.76]), and the R-27 Pk (0 in [0, 0.02]) stay in band.
/// A 50% motor cut is subtler: the missiles still fly (slower, shorter), so the
/// dead-weapon guard stays silent (every missile that fires still damages something).
/// T4.1e narrowed the guard headroom to ±20% precisely so this case is no longer absorbed:
/// measured over the T4.2(b) 100-seed baseline, halving every missile's thrust fails two
/// checks in F16vMig29 (the AIM-120D Pk 0.02768 &gt; 0.02339, the R-73 Pk 0 &lt; 0.00547)
/// and three in F22vSu35 (the R-77 Pk 0.00811 &lt; 0.00822, the R-73 Pk 0 &lt; 0.0057,
/// the AIM-9X Pk 0.00212 &lt; 0.007). <see
/// cref="Halved_Missile_Motor_Fails_The_Matrix"/> pins the F-16vMiG-29 leg: the Pk /
/// kill-rate bands, not the guard, are its detectors. (See <c>docs/validation.md</c>.)
/// </para>
///
/// <para><b>Why the aggregate kill rate is not the assertion.</b> Under the T4.1(b) gate a
/// dead-motor missile is still *launched* at close range (the gate's envelope is small, not
/// zero) and inherits the launcher's speed, so it can score point-blank; the gun is
/// unaffected. An aggregate kill rate can therefore stay inside its band even though every
/// missile is broken — in the T4.2(b) measurement the Red rate does (2.07 against the
/// 2.508 ceiling; the gun does the killing) — but that is a coincidence of how far the
/// mutation moves the aggregate, not a guarantee: the Blue rate (2.95 against the 3.736
/// floor) happens to fall out in this measurement, and a slightly different mutation size
/// would not. The unambiguous detector is the dead-weapon guard
/// (a weapon that fired but never produced a <c>Kill</c> or <c>Hit</c>), which the test
/// asserts alongside the general failure.</para>
///
/// <para><b>100 seeds, not fewer.</b> At a small seed count the *unmutated* matrix can
/// fail on sampling noise (a low-kill weapon dropping to zero kills trips the dead-weapon
/// guard), so "the matrix fails" would not be a discriminating assertion. At the documented
/// 100-seed baseline the unmutated matrix passes every check *except* the one pinned dead
/// weapon (the F16vMig29 R-27 — the gun kills first; the <c>OutcomeDistributionTests</c>
/// canary accounts for it), so a failure of the mutated run is attributable to the
/// mutation.</para>
///
/// <para><b>Only the missile-dependent engagements move.</b> The WWII dogfight is guns-only
/// (no missiles in the era), so its aggregate is byte-identical under the mutation and
/// stays in band: the harness flags exactly what the regression touched, and nothing else.
/// The test runs the F-16vMiG-29 engagement — the most heavily banded of the three — and
/// asserts the matrix fails.</para>
/// </summary>
public class MutationCheckTests
{
    [Fact, Trait("Category", "Slow")]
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
        // degraded missiles — a weapon that fired but never damaged a target (no Kill,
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

    [Fact, Trait("Category", "Slow")]
    public void Halved_Missile_Motor_Fails_The_Matrix()
    {
        // The T4.1e sensitivity reference: a 50% motor cut is no longer absorbed by the
        // guard headroom (±20%). The dead-weapon guard stays silent here (the halved
        // missiles still damage something), so the detectors are the Pk / kill-rate
        // bands: assert at least one of them fails, not an exact set (the set sits
        // knife-edge on the time-to-kill band and will move with the model).
        var roster = AircraftModelLoader.LoadDirectory(TestData.AircraftDataDir());
        var catalog = TestData.MissileCatalog();
        var mutated = new MissileCatalog(catalog.Missiles.Select(HalveThrust));

        var aggregate = ValidationMatrix.Run(
            CanonicalEngagements.F16vMig29, roster, mutated, ValidationMatrix.DefaultSeeds);
        var failed = ValidationMatrix.Check(aggregate).Where(c => !c.Pass).Select(c => c.Describe()).ToList();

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
        SeekerRange = t.SeekerRange,
        SeekerError = t.SeekerError,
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
    /// under drag — a catastrophic range collapse.
    /// </summary>
    private static MissileType ZeroThrust(MissileType t) => CloneWith(t, 0, 0);

    /// <summary>
    /// A copy of the type with a halved motor: <c>BoostThrust</c> and <c>SustainThrust</c>
    /// at 50%, every other property verbatim. The missile still flies — slower and shorter
    /// than the design profile: a 50% regression in missile performance, the sensitivity
    /// reference the T4.1e guard headroom must catch.
    /// </summary>
    private static MissileType HalveThrust(MissileType t) => CloneWith(t, t.BoostThrust / 2, t.SustainThrust / 2);
}
