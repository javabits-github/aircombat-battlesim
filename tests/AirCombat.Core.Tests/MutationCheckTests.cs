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
/// <para><b>A zero motor, not a halved one.</b> A 50% motor cut is *absorbed* by the
/// current band headroom: measured over the 100-seed baseline, halving every missile's
/// thrust leaves every check in band (F16vMig29 kills 21→20, the Pk shifts stay within
/// the ~2–3× headroom, no weapon drops to zero kills). The bands are deliberately wide to
/// absorb legitimate model evolution, so a halved motor reads as evolution, not
/// regression. A dead motor is unambiguous: both BVR engagements end 0-0 (the missiles
/// can no longer complete an intercept), which fails the kill-rate bands, the kill-ratio
/// pin, the time-to-kill band, and the dead-weapon guard at once. (Narrowing the headroom
/// so that even a halved motor fails is unit (e)'s external-anchor work; see
/// <c>docs/validation.md</c>.)</para>
///
/// <para><b>100 seeds, not fewer.</b> At a small seed count the *unmutated* matrix can
/// fail on sampling noise (a low-kill weapon dropping to zero kills trips the dead-weapon
/// guard), so "the matrix fails" would not be a discriminating assertion. At the documented
/// 100-seed baseline the unmutated matrix passes every check (the
/// <c>OutcomeDistributionTests</c> canary), so a failure of the mutated run is attributable
/// to the mutation.</para>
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

        // The acceptance: the matrix FAILS. A dead motor erases the F-16's lethality edge
        // (the missiles can no longer complete an intercept), so the kill-rate band, the
        // kill-ratio pin, and the time-to-kill band all fail — and every missile that
        // fired without killing trips the dead-weapon guard.
        Assert.True(failed.Count > 0,
            "zeroing every missile's motor left the F16vMig29 matrix in band — the harness " +
            $"cannot detect a regression that kills missile performance (kills {aggregate.BlueKills} vs " +
            $"{aggregate.RedKills}, ratio {aggregate.KillRatio:0.##})");

        Assert.True(checks.Any(c => !c.Pass && c.Check == "Blue kill rate"),
            "the F-16's kill rate must fall out of its band when its missiles cannot fly");
        Assert.True(checks.Any(c => !c.Pass && c.Check.StartsWith("Dead weapon")),
            "missiles that fired without killing must trip the dead-weapon guard");
    }

    /// <summary>
    /// A copy of the type with no motor at all: <c>BoostThrust</c> and <c>SustainThrust</c>
    /// zeroed, every other property verbatim (<see cref="MissileType"/> is init-only, so
    /// the clone is by hand). The energy model stays active (mass/area/cd are unchanged),
    /// so the missile leaves the rail at its inherited speed and then decays under drag —
    /// a catastrophic range collapse.
    /// </summary>
    private static MissileType ZeroThrust(MissileType t) => new()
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
        BoostThrust = 0,
        BoostTime = t.BoostTime,
        SustainThrust = 0,
        SustainTime = t.SustainTime,
        ReferenceArea = t.ReferenceArea,
        Cd0 = t.Cd0,
        ClMax = t.ClMax,
        LoftAngle = t.LoftAngle,
    };
}
