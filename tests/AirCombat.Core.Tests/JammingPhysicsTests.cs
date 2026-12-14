using AirCombat.Core.EW;

namespace AirCombat.Core.Tests;

/// <summary>
/// Tests for the jamming physics (T3.2(a)): the jammer's load on a radar (1/R^2),
/// the burn-through radius it imposes, and the quality factor it applies to tracks.
/// All three are pure functions, so the tests pin their anchors and asymptotes.
/// </summary>
public class JammingPhysicsTests
{
    // --- Load --------------------------------------------------------------------

    [Fact]
    public void The_Reference_Jammer_Imposes_A_Unit_Load_At_The_Reference_Range()
    {
        Assert.Equal(1.0, JammingPhysics.Load(JammingPhysics.ReferenceRange, JammingPhysics.ReferencePower, 1.0), 9);
    }

    [Fact]
    public void The_Load_Falls_As_The_Square_Of_The_Range()
    {
        // The jammer's signal decays as 1/R^2: doubling the range quarters the load,
        // halving it quadruples it.
        Assert.Equal(0.25, JammingPhysics.Load(60_000, JammingPhysics.ReferencePower, 1.0), 9);
        Assert.Equal(4.0, JammingPhysics.Load(15_000, JammingPhysics.ReferencePower, 1.0), 9);
    }

    [Fact]
    public void The_Load_Scales_With_Power_And_Sensitivity()
    {
        // A 3 kW jammer is three times the reference; a ground radar (sensitivity 2)
        // gathers twice as much of the noise.
        Assert.Equal(3.0, JammingPhysics.Load(JammingPhysics.ReferenceRange, JammingPhysics.StandardPower, 1.0), 9);
        Assert.Equal(6.0, JammingPhysics.Load(JammingPhysics.ReferenceRange, JammingPhysics.StandardPower, JammingPhysics.GroundSensitivity), 9);
    }

    [Fact]
    public void A_Jammer_With_No_Power_Imposes_No_Load()
    {
        Assert.Equal(0.0, JammingPhysics.Load(30_000, 0, 1.0));
        Assert.Equal(0.0, JammingPhysics.Load(30_000, 3_000, 0.0));
        Assert.Equal(0.0, JammingPhysics.Load(0, 3_000, 1.0)); // zero range: no signal at all
    }

    // --- Burn-through radius -------------------------------------------------------

    [Fact]
    public void Without_A_Jammer_The_BurnThrough_Is_The_Unjammed_Range()
    {
        Assert.Equal(45_000, JammingPhysics.BurnThroughRange(45_000, 0, JammingPhysics.AirSensitivity), 9);
        Assert.Equal(120_000, JammingPhysics.BurnThroughRange(120_000, 0, JammingPhysics.GroundSensitivity), 9);
    }

    [Fact]
    public void The_BurnThrough_Is_Below_The_Unjammed_Range_And_Falls_As_The_Jammer_Grows()
    {
        const double r0 = 45_000;
        var prev = double.MaxValue;
        for (var power = 1_000.0; power <= 100_000; power *= 2)
        {
            var rbt = JammingPhysics.BurnThroughRange(r0, power, JammingPhysics.AirSensitivity);
            Assert.True(rbt < r0, $"burn-through {rbt:F0} must be below the unjammed range {r0:F0}");
            Assert.True(rbt < prev, $"the radius must shrink as the jammer grows (power {power:F0}: {rbt:F0} ≥ {prev:F0})");
            prev = rbt;
        }
    }

    [Fact]
    public void In_The_Strong_Jamming_Limit_The_BurnThrough_Is_R0_Over_Sqrt_C()
    {
        // As the load c -> ∞, x = (c + √(c^2+4))/2 -> c, so R_bt -> R_0/√c. At c = 100 the
        // approximation is within 0.01%.
        const double r0 = 30_000;
        var c = JammingPhysics.Load(r0, 100_000, JammingPhysics.AirSensitivity); // = 100
        var rbt = JammingPhysics.BurnThroughRange(r0, 100_000, JammingPhysics.AirSensitivity);
        var asymptote = r0 / Math.Sqrt(c);
        Assert.True(Math.Abs(rbt - asymptote) / asymptote < 1e-4,
            $"R_bt {rbt:F3} should approach R₀/√c {asymptote:F3} in the strong-jamming limit");
    }

    [Fact]
    public void The_Standard_Jammer_On_A_45Km_Radar_BurnsThrough_At_About_33Km()
    {
        // Calibration anchor: a standard 3 kW airborne jammer on a conventional (1 m^2)
        // target against a 45 km air radar. c = 3*(30/45)^2 = 1.33, so the radius is
        // 45/√1.87 ~ 32.9 km - about a fifth off, the same order as the old flat x0.5.
        var rbt = JammingPhysics.BurnThroughRange(45_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        Assert.InRange(rbt, 32_000, 34_000);
    }

    [Fact]
    public void A_Ground_Radar_BurnsThrough_Closer_Than_An_Air_Radar()
    {
        // The ground sensitivity (2) doubles the load, so the same jammer cuts a ground
        // radar's range more deeply than an air radar's.
        const double r0 = 45_000;
        var air = JammingPhysics.BurnThroughRange(r0, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        var ground = JammingPhysics.BurnThroughRange(r0, JammingPhysics.StandardPower, JammingPhysics.GroundSensitivity);
        Assert.True(ground < air, $"ground {ground:F0} should be below air {air:F0}");
    }

    // --- Quality factor ------------------------------------------------------------

    [Fact]
    public void Without_Jamming_The_Quality_Factor_Is_One()
    {
        Assert.Equal(1.0, JammingPhysics.QualityFactor(30_000, 0, JammingPhysics.AirSensitivity), 9);
        Assert.Equal(1.0, JammingPhysics.QualityFactor(30_000, 3_000, 0.0), 9);
    }

    [Fact]
    public void The_Standard_Jammer_At_30Km_Halves_The_Track_Quality()
    {
        // At the reference range a 3 kW jammer imposes a load of 3; the quality factor
        // is 1/√(1+3) = 0.5 - the same magnitude as the pre-T3.2 flat factor, which is
        // why the calibration was chosen.
        Assert.Equal(0.5, JammingPhysics.QualityFactor(30_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity), 9);
    }

    [Fact]
    public void The_Quality_Factor_Is_Worst_Close_In_And_Recovers_With_Range()
    {
        // The load falls as 1/R^2, so the same jammer degrades a close track harder than
        // a far one: the picture of a jamming target is worst where the jammer is strongest.
        var near = JammingPhysics.QualityFactor(15_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        var mid = JammingPhysics.QualityFactor(30_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        var far = JammingPhysics.QualityFactor(60_000, JammingPhysics.StandardPower, JammingPhysics.AirSensitivity);
        Assert.True(near < mid && mid < far, $"expected {near:F3} < {mid:F3} < {far:F3}");
        Assert.InRange(near, 0.0, 1.0);
    }
}
