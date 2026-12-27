using AirCombat.Core;

namespace AirCombat.Core.Tests;

/// <summary>
/// Pins the central tuning registry's values (B3). The registry is a <i>same-valued</i>
/// move of constants that were scattered through the code (the review's finding), so
/// every pin here is the pre-B3 value: changing one is a deliberate model change -
/// update the pin, re-run the validation matrix, and re-pin the golden if the behavior
/// moves (Track-C territory, per the registry's own doc). The golden test is the
/// end-to-end net; these pins are the direct one.
/// </summary>
public class TuningRegistryTests
{
    [Fact]
    public void The_Ew_Values_Are_The_PreB3_Values()
    {
        Assert.Equal(7_000.0, Tuning.Ew.MawDetectionRange); // the MAW band (TODO N4)
    }

    [Fact]
    public void The_Tracking_Values_Are_The_P1_Model_Values()
    {
        // Pilot smoothing P1 (the track-filter retune): unlike the B3 move, these are
        // *new* model values - the dt-aware first-order time constants that replace the
        // fixed per-update gains (α = 0.5, β = 0.2). Editing one is a deliberate model
        // change: re-run the validation matrix and re-pin the golden (the registry's own
        // doc). The twitch meter's ceilings are the direct behavioral guard.
        Assert.Equal(0.4, Tuning.Tracking.PositionTau); // the position lag (α ~ 0.2 at the 0.1 s tick)
        Assert.Equal(1.5, Tuning.Tracking.VelocityTau); // the velocity lag (mid-band of the 1-2 s candidate range)
    }

    [Fact]
    public void The_Gate_Values_Are_The_PreB3_Values()
    {
        // The geometry-class quantization bands.
        Assert.Equal(1_000.0, Tuning.Gate.AltBand);
        Assert.Equal(0.2, Tuning.Gate.AspectBand);
        Assert.Equal(0.3, Tuning.Gate.LaunchAspectBand);
        Assert.Equal(100.0, Tuning.Gate.SpeedBand);
        Assert.Equal(0.001, Tuning.Gate.DensityBand);
        Assert.Equal(0.25, Tuning.Gate.ReactionBand);
        Assert.Equal(1_000.0, Tuning.Gate.CanonicalRange);
        // The two-body integration steps + the boundary search's resolution.
        Assert.Equal(0.25, Tuning.Gate.InterceptDt);
        Assert.Equal(0.5, Tuning.Gate.CoastDt);
        Assert.Equal(8, Tuning.Gate.ScanPoints);
    }

    [Fact]
    public void The_Pilot_Values_Are_The_PreB3_Values()
    {
        Assert.Equal(15.0, Tuning.Pilot.PostLaunchCrankDuration); // T2.1c
    }

    [Fact]
    public void The_Pilot_Shaping_Values_Are_The_P2_Model_Values()
    {
        // Pilot smoothing P2 (the control shaping): unlike the B3 move above, these are
        // *new* model values - the steering laws (deadband, P+D, slew) and the throttle /
        // afterburner latch bands that ride the navigation and evasion paths. Editing one
        // is a deliberate model change: re-run the validation matrix and re-pin the golden
        // (the registry's own doc). The twitch meter's ceilings are the direct behavioral
        // guard; PilotControlShaperTests pin the laws arithmetically.
        Assert.Equal(1.2, Tuning.Pilot.NavTurnGain);           // the nav P gain (1/s; was the inline 1.6)
        Assert.Equal(2.0, Tuning.Pilot.EvadeTurnGain);         // the evade P gain (1/s; was the inline 3.0)
        Assert.Equal(2.0 * Math.PI / 180.0, Tuning.Pilot.TurnDeadband); // the deadband (2 deg)
        Assert.Equal(0.25, Tuning.Pilot.TurnDerivative);       // the derivative gain (s)
        Assert.Equal(6.0, Tuning.Pilot.TurnSlewRate);          // the command slew cap (rad/s^2)
        Assert.Equal(2_400.0, Tuning.Pilot.FullPowerAbove);    // the full-power band's upper edge (m)
        Assert.Equal(1_600.0, Tuning.Pilot.FullPowerBelow);    // the full-power band's lower edge (m)
        Assert.Equal(2_000.0, Tuning.Pilot.FullPowerRange);    // the pre-P2 boundary (the first-call seed)
        Assert.Equal(10_500.0, Tuning.Pilot.AbAfterburnerAbove); // the AB band's upper edge (m)
        Assert.Equal(9_500.0, Tuning.Pilot.AbAfterburnerBelow);  // the AB band's lower edge (m)
        Assert.Equal(10_000.0, Tuning.Pilot.AbAfterburnerRange); // the pre-P2 boundary (the first-call seed)
    }

    [Fact]
    public void The_Intercept_LowPass_Value_Is_The_P3_Model_Value()
    {
        // Pilot smoothing P3 (the setpoint stabilization): the intercept solution's
        // first-order low-pass time constant (the plan's 0.5-1 s band, mid-band start -
        // the meter's setpoint-jitter metric re-decides it). A *new* model value: the
        // pre-P3 solution was the raw arithmetic, recomputed from the noisy estimates
        // every tick. Editing it re-runs the validation matrix and re-pins the golden.
        Assert.Equal(0.75, Tuning.Pilot.InterceptTau);
        // The L3 residual fix (2026-12-17): the second-stage target-velocity low-pass
        // (the lead's velocity input) - a new model value chosen from the residual-wag
        // sweep (tau 15-90). Editing it re-runs the validation matrix and re-pins.
        Assert.Equal(60.0, Tuning.Pilot.InterceptVelocityTau);
    }

    [Fact]
    public void The_Gloc_Awareness_Values_Are_The_P6_Model_Values()
    {
        // Pilot smoothing P6 (G-aware flight): the behavior constants that use the G-LOC
        // physiology's clocks - the moderation ramp's onset + floor, the headroom margin,
        // the maneuver gate, the deliberate-recovery trigger/resume, and the post-blackout
        // cautious window. All are *new* model values (the pre-P6 pilot had zero G-awareness).
        // Editing a value re-runs the validation matrix and re-pins the golden; the twitch
        // meter's G-LOC ceiling guards the behavior (the plan's verification: the counter
        // falls, the ceiling tightens in the same commit).
        Assert.Equal(0.70, Tuning.Pilot.GlocModerateOnset); // the moderation onset (fraction of the blackout clock)
        Assert.Equal(0.30, Tuning.Pilot.GlocModerateOnsetShift); // the skill shift of the onset
        Assert.Equal(3.5, Tuning.Pilot.GlocToleranceFloorG); // the ramp's floor (g)
        Assert.Equal(1.0, Tuning.Pilot.GlocHeadroomMarginG); // the headroom margin (g)
        Assert.Equal(0.50, Tuning.Pilot.GlocManeuverGate); // the sustained-commit gate (fraction)
        Assert.Equal(0.75, Tuning.Pilot.GlocRecoveryOnset); // the deliberate-recovery trigger (fraction)
        Assert.Equal(0.30, Tuning.Pilot.GlocRecoveryResume); // the deliberate-recovery resume (fraction)
        Assert.Equal(3.0, Tuning.Pilot.GlocCautiousWindow); // the post-blackout cautious window (s)
        Assert.Equal(1.5, Tuning.Pilot.GlocCautiousMarginG); // the cautious window's tolerance reduction (g)
    }

    [Fact]
    public void The_Guidance_Values_Are_The_F2_Model_Values()
    {
        // F2 (endgame guidance completion): unlike the B3 move above, these are *new* model
        // values - the augmented PN law's lead-bias constants (the starved-weighted lead
        // bias + the energy-aware turn budget). Editing one is a deliberate model change:
        // re-run the validation matrix and re-pin the golden (the registry's own doc).
        Assert.Equal(0.5, Tuning.Guidance.LeadBlendClosing); // the starve ramp's start (fraction of the missile's speed)
        Assert.Equal(1.0, Tuning.Guidance.LeadClosingFloor); // the lead point's time-to-go floor (fraction of speed)
        Assert.Equal(0.25, Tuning.Guidance.LeadGain); // the uncapped lead-bias commitment rate (1/s)
    }

    [Fact]
    public void The_Seeker_Lock_Values_Are_The_Lever_3_Model_Values()
    {
        // Lever 3 (decision point 9): the seeker-lock model - the notch closing (the radial-velocity
        // scale of the lock ramp; the radar Doppler notch threshold) and the IR seeker's residual
        // lock at the beam (its notch-resistant floor). *New* model values, like F2's: editing one is
        // a deliberate model change - re-run the validation matrix and re-pin the golden. The
        // calibration was measured, not hand-set: the 20-seed gate confirms the discrimination -
        // N5's scatter notches (~250 m/s residual closing) sit over the 120 m/s scale and hold
        // lock, the perfectly-notched tail starves (the golden + the F16 leg's fly-outs move),
        // and the 0.85 IR floor leaves the cross-check's IR rows near-identical (no outcome
        // flips). The nightly 100-seed baseline re-confirms at the epoch boundary.
        Assert.Equal(120.0, Tuning.Guidance.NotchClosing); // the lock ramp's radial-velocity scale (m/s)
        Assert.Equal(0.85, Tuning.Guidance.IrLockFloor);   // the IR seeker's beam-aspect lock floor
    }

    [Fact]
    public void The_Warhead_Values_Are_The_F3_Model_Values()
    {
        // F3 (warhead-class lethality): like F2, *new* model values - the class-dependent
        // geometry-term exponents (L^n/(L^n+d^n), which keeps L the half-Pk distance).
        // Fragmentation collapses cubic beyond L (a finite frag cloud disperses); the
        // continuous-rod and blast classes keep the historical inverse-square geometry
        // (their Pk - and the closed AIM-120D anchor and the SEAD leg - bit-identical).
        // Editing one is a deliberate model change: re-run the validation matrix and
        // re-pin the golden (the registry's own doc).
        Assert.Equal(3.0, Tuning.Warhead.FragmentationExponent);
        Assert.Equal(2.0, Tuning.Warhead.ContinuousRodExponent);
        Assert.Equal(2.0, Tuning.Warhead.BlastExponent);
    }

    [Fact]
    public void The_Subsystem_Values_Are_The_I1_Model_Values()
    {
        // I1 (subsystem damage): like F2/F3/F4, *new* model values - the location
        // model's weights (which subsystem a damaging hit strikes) and the engine-loss
        // glide reach. Editing one is a deliberate model change: re-run the validation
        // matrix and re-pin the golden (the registry's own doc).
        Assert.Equal(0.30, Tuning.Subsystems.EngineLocationWeight);
        Assert.Equal(0.20, Tuning.Subsystems.RadarLocationWeight);
        Assert.Equal(0.25, Tuning.Subsystems.FlightControlsLocationWeight);
        Assert.Equal(0.25, Tuning.Subsystems.PilotLocationWeight);
        Assert.Equal(1.0, Tuning.Subsystems.EngineLocationWeight
                       + Tuning.Subsystems.RadarLocationWeight
                       + Tuning.Subsystems.FlightControlsLocationWeight
                       + Tuning.Subsystems.PilotLocationWeight, 9); // the weights sum to 1.0
        Assert.Equal(10.0, Tuning.Subsystems.GlideRatio); // the glide-home decision's reach (m per m)
    }

    [Fact]
    public void The_Naval_Values_Are_The_I2_Model_Values()
    {
        // I2 (armed, damageable ships): like F2/F3/F4/I1, *new* model values - the
        // surface-return RCS scaling, the sea-skimmer launch floor, and the strike
        // discipline's ceiling. Editing one is a deliberate model change: re-run the
        // validation matrix and re-pin the golden (the registry's own doc).
        Assert.Equal(0.02, Tuning.Naval.SurfaceRcsFactor);      // the clutter-limited surface-return scaling
        Assert.Equal(300.0, Tuning.Naval.SeaSkimLaunchFloor);   // the AShM launch floor (m over target)
        Assert.Equal(9_000.0, Tuning.Naval.StrikeCeiling);      // the strike package's preferred band (m)
    }

    [Fact]
    public void The_Countermeasure_Values_Are_The_F4_Model_Values()
    {
        // F4 (countermeasure discrimination): like F2/F3, *new* model values - the
        // per-seeker-type flare-seduction / chaff-cloud constants (the EW suite's
        // DecoyProbability). Editing one is a deliberate model change: re-run the
        // validation matrix and re-pin the golden (the registry's own doc).
        Assert.Equal(0.25, Tuning.Countermeasures.FlareAltitudeGain);    // flare seduction's altitude gain (cold background)
        Assert.Equal(10_000.0, Tuning.Countermeasures.FlareAltRefAlt);   // the altitude at which that gain saturates (m)
        Assert.Equal(0.65, Tuning.Countermeasures.FlareAfterburnerMask); // an afterburning plume outshines the flare
        Assert.Equal(0.70, Tuning.Countermeasures.FlareBurstFloor);      // the one-flare burst's seduction multiplier
        Assert.Equal(8.0, Tuning.Countermeasures.ChaffCloudRcsPerStrip); // the chaff cloud's RCS per countermeasure (m^2)
        Assert.Equal(0.25, Tuning.Countermeasures.ArhChaffDiscrimination);   // the ARH seeker's ECCM discrimination
    }

    [Fact]
    public void The_Evasion_Realism_Values_Are_The_Model_Values()
    {
        // The flight-behavior arc (F2/F3 — the evasion-realism unit; NOT the endgame
        // program's F2/F3): like the units above, *new* model values — the
        // climb-authority floor on the energy-climb selections (the measured boundary:
        // 0.10 ≈ 6° sustained climb at the yo-yo family's up-leg power setting — no
        // catalog airframe reaches it in the merge-speed band, so the gate binds exactly
        // where the stub pathology lives) and the defensive-flap cooldown (the stub's
        // same-kind re-start refusal window). Editing one is a deliberate model change:
        // re-run the validation matrix and re-pin the golden (the registry's own doc).
        Assert.Equal(0.10, Tuning.Pilot.YoYoClimbAuthorityFloor);
        Assert.Equal(3.0, Tuning.Pilot.FlapCooldownSeconds);
    }

    [Fact]
    public void The_Break_Scatter_Values_Are_The_N5_Model_Values()
    {
        // N5 (the imperfect defender): the break scatter's two terms - the commit
        // latency's zero-skill maximum (s) and the reference error's zero-skill maximum
        // (rad, ~15 deg). Both scale by (1 - skill): a top-skill pilot draws nothing and
        // breaks perfectly. Like the units above, *new* model values: editing one is a
        // deliberate model change - re-run the validation matrix and re-pin the golden
        // (the registry's own doc).
        Assert.Equal(1.5, Tuning.Evasion.BreakCommitLatencyMax);
        Assert.Equal(15.0 * Math.PI / 180.0, Tuning.Evasion.BreakReferenceErrorMax);
    }

    [Fact]
    public void The_Refueling_Values_Are_The_K1_Model_Values()
    {
        // K1 (aerial refueling): like F2/F3/F4/I1/I2, *new* model values - the tanker's
        // offload geometry and rate, the diversion range within which a fuel-critical
        // fighter diverts to a tanker instead of returning to base, the approach law's
        // station-keeping figures (braking-curve deceleration, dash-margin cap, terminal
        // closure cap + gain, hold point), and the tanker's racetrack geometry (leg
        // length, turn rate). The envelope is a documented playability divergence (real
        // boom geometry is a ~10-30 m formation act; the in-sim navigation granularity is
        // hundreds of metres at combat speed). Editing one is a deliberate model change:
        // re-run the validation matrix and re-pin the golden (the registry's own doc).
        Assert.Equal(150.0, Tuning.Refueling.Envelope);            // the station-keeping radius (m)
        Assert.Equal(30.0, Tuning.Refueling.RateKgPerSecond);      // the offload rate (kg/s, shared between receivers)
        Assert.Equal(150_000.0, Tuning.Refueling.DiversionRange);  // the diversion range (m)
        Assert.Equal(0.9, Tuning.Refueling.BrakeDecel);            // the braking-curve deceleration (m/s^2, conservative vs the ~1.0-1.3 idle bleed)
        Assert.Equal(40.0, Tuning.Refueling.StationKeepSpeed);     // the dash-margin cap (m/s, over the tanker's speed)
        Assert.Equal(8.0, Tuning.Refueling.StationKeepClosure);    // the terminal closure cap (m/s; stops in ~32 m at idle bleed, inside the envelope's margin)
        Assert.Equal(0.02, Tuning.Refueling.StationKeepGain);      // the terminal P-loop range gain (1/s; proportional band ~ 400 m)
        Assert.Equal(80.0, Tuning.Refueling.HoldDistance);         // the hold point astern of the tanker (m, inside the envelope)
        Assert.Equal(40_000.0, Tuning.Refueling.TrackLegLength);   // the racetrack leg length (m)
        // π/75 (2.4°/s), re-derived from measurement - not the 3°/s standard rate: π/60 at
        // the tanker's cruise resolves to n = 1.46 sustained, above the KC-135's full-power
        // sustained limit (1.44), so the turn floor saturates and the tanker bleeds to a
        // stall (measured); π/75 needs n = 1.32 (floor ~ 0.92) and holds 198-200 m/s
        // through the whole 75 s turn (measured).
        Assert.Equal(Math.PI / 75.0, Tuning.Refueling.TrackTurnRate);
    }

    [Fact]
    public void The_Bfm_Values_Are_The_U12_Scaling_Constants()
    {
        // U12 (state-scaled laws): the merge/gain speed fractions and the partial-power
        // throttle are *moves* of the laws' existing trigger/exit/inline conventions
        // (the high yo-yo's 0.8*MaxSpeed line, the energy family's 1.5*StallSpeed gain
        // exit, the yo-yo/scissors' inline 0.5) into the registry - same-valued, so the
        // laws' intensity references and the triggers share one source. The intensity
        // floor is a *new* model value (a deliberate U12 change, labeled like F2/F3's).
        Assert.Equal(0.5, Tuning.Bfm.PartPowerThrottle);      // the bleed laws' part power (moved, same-valued)
        Assert.Equal(0.25, Tuning.Bfm.EnergyIntensityFloor);  // the climb/dive intensity floor (new model value)
        Assert.Equal(0.8, Tuning.Bfm.MergeSpeedFraction);     // the climb-intensity reference (moved from the HighYoYo trigger)
        Assert.Equal(1.5, Tuning.Bfm.GainSpeedFraction);      // the dive-intensity reference (moved from the ShouldExit gain exit)
    }
}
