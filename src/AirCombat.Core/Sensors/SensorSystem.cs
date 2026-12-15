using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Sensors;

/// <summary>The kinds of onboard sensor an aircraft can use to detect targets.</summary>
public enum SensorType
{
    /// <summary>Active/passive radar - long range, affected by stealth and jamming.</summary>
    Radar,
    /// <summary>Visual (pilot's eyes) - short range, affected by weather.</summary>
    Visual,
    /// <summary>Infrared (heat-seeking) - detects engine heat, unaffected by stealth.</summary>
    Infrared,
    /// <summary>
    /// Infrared search (IRST) - passive engine-heat detection at medium range. Scales with
    /// the target's aspect (rear = plume, hottest) and altitude, and with weather; unlike
    /// radar it is independent of RCS, so a stealth target is visible to it. Being passive,
    /// it never appears on the target's RWR.
    /// </summary>
    InfraredSearch,
}

/// <summary>
/// What the observing sensor <i>knows</i> about a contact's identity (I3) - the honest
/// identification a pilot acts on, not the contact's true faction. It is stamped at
/// detection from the target's <see cref="Air.Classification"/> and IFF state, and it rides
/// the data link like every other contact field. A contact that never went through the IFF
/// path - every existing battle, and every enemy contact - stays <see cref="Hostile"/>, so
/// the enemies-only invariant ("a contact I hold is hostile") is preserved by construction.
/// </summary>
public enum Identification
{
    /// <summary>A confirmed hostile (the other coalition). The default - pre-IFF contacts.</summary>
    Hostile,
    /// <summary>A confirmed friendly: same coalition with its IFF transponder answering.</summary>
    Friendly,
    /// <summary>Not positively identified: same coalition but IFF silent, or no positive ID.</summary>
    Unknown,
    /// <summary>Non-combatant: civilian traffic.</summary>
    Neutral,
}

/// <summary>
/// A detected enemy as seen through one sensor. The position is an *estimate* (with
/// sensor error), not the true position - this is what makes the simulation honest:
/// a pilot can only act on what its sensors report.
/// </summary>
public sealed class Contact
{
    /// <summary>The id of the target this contact is on.</summary>
    public required int TargetId { get; init; }
    /// <summary>The sensor's *estimated* position of the target (with error), not the truth.</summary>
    public required Vec3 EstimatedPosition { get; set; }
    /// <summary>Estimated range to the target (meters).</summary>
    public required double Range { get; init; }
    /// <summary>Confidence in the track, 0..1 (higher = more reliable). The radar
    /// contacts carry the C7 track-quality terms (the scan ripple and the held-track
    /// confirmation) on top of the range / jamming / skill base; settable because the
    /// sensor applies those terms after the per-target best-sensor selection.</summary>
    public required double Quality { get; set; }
    /// <summary>Which sensor produced this contact.</summary>
    public required SensorType Source { get; init; }

    /// <summary>
    /// The identification this contact carries (I3): what the observer knows about the
    /// target's identity. Defaults to <see cref="Identification.Hostile"/>, so every contact
    /// from a pre-IFF battle - and every enemy contact - is unchanged; the IFF detection
    /// path stamps <see cref="Identification.Friendly"/> / <see cref="Identification.Unknown"/>
    /// / <see cref="Identification.Neutral"/> on same-coalition and civilian detections, and
    /// the data link copies it across like every other field.
    /// </summary>
    public Identification Identification { get; set; } = Identification.Hostile;

    /// <summary>
    /// Whether this contact is a coasted (predicted) track - emitted while the target is
    /// temporarily masked - rather than a fresh sensor fix. A coasted contact is a pure
    /// extrapolation of the last track, so it is less trustworthy than a live fix; the
    /// launch gate refuses to fire a weapon on one. Defaults to false (a fresh fix).
    /// </summary>
    public bool IsCoasted { get; init; }

    /// <summary>
    /// Estimated target velocity (m/s) derived from the track - the honest stand-in for
    /// a radar's Doppler / track-velocity. Zero until the track has a second fix.
    /// </summary>
    public Vec3 EstimatedVelocity { get; set; }

    /// <summary>
    /// Whether this contact is trustworthy enough to launch a weapon at: a coasted (purely
    /// predicted) track never is; a fresh IR or visual lock always is (short-range, high
    /// confidence); a radar track must clear the <paramref name="minQuality"/> bar; an
    /// IRST track never is (it is a passive awareness picture - coarse and RCS-independent,
    /// so it tells the pilot a stealth target is out there, but it is not a fire-control
    /// solution; the pilot launches on its radar/IR/visual fix instead).
    ///
    /// <para><b>The fire-and-forget exemption.</b> An ARH missile (<see
    /// cref="MissileType.IsFireAndForget"/>) homes on its <i>own</i> seeker after launch -
    /// the launcher's track only cues it and feeds midcourse updates. A jamming-degraded
    /// but <i>fresh</i> radar fix is therefore launch-worthy for one even below the quality
    /// bar: the terminal acquisition does not ride the launcher's track the way a SARH's
    /// illumination does. A SARH (or anything else) keeps the full bar. The exemption
    /// relaxes the radar quality bar only - coasted tracks and IRST pictures stay
    /// never-launch-worthy for every weapon, and the IR/visual exception is unchanged.</para>
    /// </summary>
    /// <param name="minQuality">The skill-scaled quality bar for a radar track
    /// (<see cref="MinQualityForSkill"/>).</param>
    /// <param name="fireAndForget">The weapon being launched is fire-and-forget (an ARH):
    /// a fresh radar fix suffices, the quality bar does not apply. Default false - every
    /// existing caller and every non-ARH weapon is unchanged.</param>
    public bool IsLaunchWorthy(double minQuality, bool fireAndForget = false) =>
        !IsCoasted && Source is not SensorType.InfraredSearch &&
        (Source is SensorType.Infrared or SensorType.Visual
         || (fireAndForget && Source is SensorType.Radar)
         || Quality >= minQuality);

    /// <summary>
    /// The minimum track quality a pilot of the given skill will launch on (0..1). Shot
    /// discipline scales with skill (T3.1c): a poor pilot fires on whatever track it has
    /// (0.35 at skill 0), a top-skill pilot holds fire until the track is good (0.55 at
    /// skill 1; 0.45 at the default 0.5 skill - the same bar as before, so a
    /// default-skill pilot is unchanged).
    /// </summary>
    public static double MinQualityForSkill(double skill) =>
        MathUtil.Clamp(0.35 + 0.20 * skill, 0.0, 1.0);
}

/// <summary>
/// A per-observer, per-target track: the smoothed position and velocity estimate a
/// sensor reports. A real radar tracks a target over time rather than re-noising it
/// independently every tick; this lightweight constant-velocity tracker (a first-order
/// approximation of a Kalman filter) yields a stable position and a usable velocity
/// estimate.
/// <para><b>The P1 retune.</b> The filter is dt-aware: the position and velocity
/// <i>time constants</i> (<see cref="Tuning.Tracking"/>), not per-update gains, are the
/// model, so the same filter behaves the same at any fix cadence. The pre-P1 fixed gains
/// (position α = 0.5, velocity β = 0.2) were tuned for no particular cadence - at the
/// sim's 0.1 s tick they passed half of each fix's sensor noise straight into the
/// position estimate and chased the innovation-derived velocity at an effective ~0.4 s
/// loop, so at combat ranges the reported velocity was noise-dominated (the pilot
/// steered on a jumping setpoint - the twitch meter's lead jitter, 90 km/s RMS). The
/// retuned constants make the estimates motion-dominated. The EW passive-estimate
/// trackers (MAW/RWR) build their own time constants to keep their pre-P1 behavior -
/// they are cueing estimators, outside P1's sensor scope.</para>
/// </summary>
public sealed class Track
{
    /// <summary>
    /// The position filter's first-order time constant (s): each fix closes
    /// <c>gap/(PositionTau + gap)</c> of the innovation.
    /// </summary>
    private readonly double _positionTau;

    /// <summary>
    /// The velocity filter's first-order time constant (s): each fix chases the
    /// innovation-derived velocity at <c>gap/(VelocityTau + gap)</c>.
    /// </summary>
    private readonly double _velocityTau;

    /// <summary>Smoothed estimated target position (meters).</summary>
    public Vec3 Position;
    /// <summary>Smoothed estimated target velocity (m/s).</summary>
    public Vec3 Velocity;
    /// <summary>Whether the track has received at least one fix.</summary>
    public bool HasFix;
    /// <summary>Sim time (s) of the most recent fix.</summary>
    public double LastTime;

    /// <summary>
    /// The sensor type that last updated this track (X11). A coasted contact (emitted
    /// while the target is temporarily masked) is labelled with this source. Defaults to
    /// radar; the air sensor sets it to whichever sensor last produced the best fix. The
    /// missile seeker also uses this type but never emits contacts, so it leaves it unset.
    /// </summary>
    public SensorType Source = SensorType.Radar;

    /// <summary>
    /// The identification this track's contacts carry (I3). Set from the best fix's
    /// identification each tick, so a coasted contact (emitted while the target is masked)
    /// inherits it and a masked friendly stays identified instead of reverting to the
    /// Hostile default. Defaults to <see cref="Identification.Hostile"/> - the pre-IFF
    /// invariant (every existing battle).
    /// </summary>
    public Identification Identification = Identification.Hostile;

    /// <summary>
    /// The seconds this track has been held continuously (C7): accumulated per fix, and
    /// restarted from zero when a fix gap longer than <see cref="RadarPhysics.ConfirmHoldGap"/>
    /// means the target was lost and re-acquired. The radar contact quality scales with
    /// <see cref="RadarPhysics.ConfirmationFactor"/> - a long-held track is a better
    /// weapons-grade solution than a fresh acquisition. Only the radar paths read it; the
    /// other track consumers (the EW trackers) ignore it.
    /// </summary>
    public double HeldSeconds;

    /// <summary>
    /// Create a track with the given filter time constants (seconds). The defaults are
    /// the sensor track retune (<see cref="Tuning.Tracking"/>); a consumer with a
    /// deliberately different convergence (the EW passive-estimate trackers) passes its
    /// own.
    /// </summary>
    public Track(
        double positionTau = Tuning.Tracking.PositionTau,
        double velocityTau = Tuning.Tracking.VelocityTau)
    {
        _positionTau = positionTau;
        _velocityTau = velocityTau;
    }

    /// <summary>Fold a new raw measurement into the track (predict, then smooth).</summary>
    public void Update(Vec3 measurement, double time)
    {
        if (!HasFix)
        {
            Position = measurement;
            Velocity = Vec3.Zero;
            HasFix = true;
            LastTime = time;
            return;
        }

        var gap = Math.Max(1e-6, time - LastTime);
        LastTime = time;

        // C7: the held-time confirmation - accumulate while the target stays detected; a
        // gap longer than the hold window means the track was lost and re-acquired, so
        // the confirmation restarts (the position/velocity file survives a short mask -
        // only the confidence resets).
        HeldSeconds = gap > RadarPhysics.ConfirmHoldGap ? 0.0 : HeldSeconds + gap;

        var predicted = Position + Velocity * gap;
        var innovation = measurement - predicted;

        // P1: the dt-aware first-order gains - the time constants are the model. Each fix
        // closes gap/(tau + gap) of its innovation: at the 0.1 s tick the sensor defaults
        // resolve to position α ~ 0.2 and a velocity gain ~ 0.06 (the pre-P1 fixed 0.5 /
        // 0.2 were noise-dominated at combat ranges). A sparser fix cadence (a bigger
        // gap) closes proportionally more per fix, so convergence is cadence-independent.
        Position = predicted + innovation * (gap / (_positionTau + gap));
        Velocity = Velocity + (innovation / gap) * (gap / (_velocityTau + gap));
    }
}

/// <summary>
/// Models each aircraft's radar, visual, IR and IRST sensors. Every tick it rebuilds
/// each aircraft's <see cref="Aircraft.OwnContacts"/>, applying:
///  - range limits (radar / visual / IR lock / IRST),
///  - stealth (target RCS shrinks radar range by the 1/4 power; IRST is RCS-independent),
///  - jamming (a jamming target degrades our radar; IRST is unaffected),
///  - weather degradation (clouds, rain, low visibility),
///  - target aspect and altitude (the IRST infrared signature: rear = plume, hottest;
///    near-ground blends into the warm ground background),
///  - terrain masking (line-of-sight ray-march over the map),
///  - sensor position error (scaled by range).
/// </summary>
public sealed class SensorSystem
{
    /// <summary>
    /// Upper bound on the terrain ray-march samples for a single line-of-sight test (D2).
    /// At the base 500 m step this caps the march at ~64 km of range; beyond that the
    /// step grows with distance so a far pair never forces an unbounded number of samples.
    /// (A no-op on the 40 km modern map, where in-range pairs stay well under the cap.)
    /// </summary>
    private const int MaxLosSteps = 128;

    private readonly BattleSimulation _sim;

    /// <summary>Create the air sensor system for a battle.</summary>
    public SensorSystem(BattleSimulation sim) => _sim = sim;

    /// <summary>Rebuild the own-sensor contact picture for every surviving aircraft.</summary>
    public void UpdateContacts()
    {
        var time = _sim.Time;
        foreach (var a in _sim.Aircraft)
        {
            if (!a.Alive)
            {
                a.OwnContacts.Clear();
                a.GroundContacts.Clear();
                a.RadarState = RadarState.Off;
                continue;
            }

            var contacts = new List<Contact>(8);
            // T3.3: the sensor feels the weather at the observer's own position (the front's
            // cloud/rain/visibility band here). With no spatial variation this is the global
            // weather itself, so existing battles are bit-for-bit unchanged.
            var w = _sim.WeatherAt(a.Pos);

            // Emission control (T2.4b): an aircraft with its radar off (a silent stealth
            // jet) makes no radar fixes - the effective range is zero, so the radar branch
            // below never fires (the `dist < effectiveRadarRange` guard precedes the
            // quality formula, so nothing divides by zero). Visual / IR / IRST are
            // unaffected: they do not emit. Note the one-tick lag: this reads the RadarOn
            // the pilot set at the end of the *previous* tick (the sensors run before the
            // pilots in the tick), the same deliberate-lag pattern as the jammer read.
            // T4.3(c): airframe damage shrinks the sensor suite's reach - the linear
            // damage ramp with a 0.5 floor (Aircraft.EffectiveSensorFactor), the same
            // doctrine as EffectiveMaxG. It rides the radar range here, the IR lock and
            // IRST ranges below (the seeker/IRST are electronics too), and the SEAD
            // ground-radar range further down; visual range is the pilot's eyes and is
            // not damageable. At full integrity the factor is 1.0 - undamaged battles
            // are bit-for-bit unchanged. I1 adds the radar-only channel on top: the
            // radar subsystem's own health (Aircraft.EffectiveRadarFactor) scales the
            // two radar ranges (a wounded radar sees less, a lost one is dark - the
            // RadarOn gate zeroes it outright); the IR lock and IRST carry the structural
            // channel only (they are not radars).
            var radarRange = a.RadarOn
                ? a.Model.RadarRange * w.SensorFactor * a.EffectiveSensorFactor * a.EffectiveRadarFactor
                : 0;
            var visualRange = a.Model.VisualRange * w.Visibility * (1.0 - 0.5 * w.Precipitation);
            var ir = _sim.MissileCatalog.FindIr();
            var irLockRange = ir != null ? ir.LockRange * w.MissileFactor * a.EffectiveSensorFactor : 0;
            // IRST (T2.4): the observer's passive infrared search. Clouds and precipitation
            // absorb IR, so the weather factor applies up front; the target's aspect and
            // altitude factors are applied per target below (they are properties of the
            // target, like RCS). 0 = no IRST fitted (the pre-IRST eras).
            var irstRange = a.Model.IrstRange * w.IrFactor * a.EffectiveSensorFactor;

            // T3.1c: a better pilot gets a better track out of the same sensor - skill
            // scales the radar contact quality (0.85 at skill 0 .. 1.15 at skill 1, 1.0
            // at the default 0.5, so a default-skill pilot is unchanged). The quality is
            // the observer's *effective* track quality (sensor x pilot): what the launch
            // gate, the per-target best-contact selection, and the data-link merge consume.
            var skillFactor = 0.85 + 0.3 * a.Skill;

            foreach (var e in _sim.Aircraft)
            {
                if (!e.Alive || e.Id == a.Id) continue;
                // I3: with the IFF model off (the default - every existing battle) the
                // enemies-only invariant holds: a same-coalition aircraft is never detected,
                // so the picture, the RWR inversion, and every contact consumer stay
                // bit-for-bit the pre-I3 simulation. With it on, same-coalition and civilian
                // traffic are detected too, and stamped with an identification below (the
                // self-skip above replaces the same-faction skip that used to cover it).
                if (e.Faction == a.Faction && !_sim.IffEnabled) continue;

                var dist = a.DistanceTo(e);
                if (dist > radarRange && dist > visualRange && dist > irLockRange && dist > irstRange) continue;

                // H1: the radar horizon (Earth curvature) - the same geometry the ground
                // radars use (GroundSensorSystem.RadarHorizon), and a *horizontal*
                // distance (X4): compare it against the X-Y range, not the 3-D slant.
                // Past the mutual horizon the curvature bulge hides the target from every
                // line-of-sight sensor - radar, eye, IR, IRST alike - so the gate sits
                // here, beside the terrain march below (kept separate: the horizon is the
                // global curvature limit, the march is local obstruction). The altitudes
                // are MSL, the same convention the ground path uses. At radar/visual
                // ranges it binds only for very low pairs; the IR/IRST ranges are a few
                // km, where the horizon can never bind, but they are line-of-sight
                // sensors too, so they share the honest gate.
                var dx = a.Pos.X - e.Pos.X;
                var dy = a.Pos.Y - e.Pos.Y;
                var horiz = Math.Sqrt(dx * dx + dy * dy);
                if (horiz > GroundSensorSystem.RadarHorizon(a.Altitude, e.Altitude)) continue;

                if (!HasLineOfSight(a, e)) continue;

                // H2: cloud occlusion - the optical/IR sensors (visual, IR lock, IRST) cannot
                // see through a cloud cell (a discrete volume: base/top + horizontal extent).
                // Radar is all-weather and passes through (its range already rides SensorFactor).
                // The cells are static scenario data on the reference weather, and occlusion is
                // a property of the *ray*, not of a point, so this reads the global weather
                // rather than the observer's snapshot. A blocked pair yields no optical/IR
                // contact below - an existing track coasts exactly as it does for terrain
                // masking. (No cells - every existing battle - the predicate is a count check
                // and returns false: bit-for-bit the pre-H2 picture.)
                var cloudBlocked = _sim.Weather.OpticallyBlocked(a.Pos, e.Pos);

                // Stealth shrinks the range at which radar sees the target. The RCS is
                // aspect-dependent (T2.3): the angle between the target's nose and the
                // line from the target to us selects the front/side/rear lobe, so a
                // stealth airframe presents a very different cross-section nose-on than
                // broadside. The aspect uses the true geometry - like the jammer read,
                // RCS is a physical property of the target, not a measurement; what is
                // *reported* (the noisy position) stays honest. RcsAt clamps to >= 0, so
                // invalid data cannot make the 1/4-power scale NaN (X7).
                var aspect = MathUtil.WrapAngle(Vec3.HeadingOf(a.Pos - e.Pos) - e.Heading);
                var stealthFactor = Math.Pow(e.Model.RcsAt(aspect), 0.25);
                var effectiveRadarRange = radarRange * stealthFactor;

                // A jamming target degrades our radar (T3.2(a): the burn-through model).
                // (X12: this reads the *previous* tick's jammer state - the EW suites
                // that set it run later in the tick, and the suites themselves read the
                // pilot's previous-tick scheduling decision - so this is two ticks behind
                // the pilot. A deliberate lag, not a bug to "fix" by reordering: the RWR
                // depends on the sensor picture, which depends on the jamming, which
                // depends on the RWR.) The jammer's *power* sets how hard it loads the
                // radar; its envelope is the range within which it transmits.
                var ew = _sim.GetEwSuite(e.Id);
                var jammed = ew != null && ew.Jamming && dist < e.Model.JammerRange;
                var jamPower = jammed ? e.Model.JammerPower : 0.0;

                // T2.3(b): low-altitude clutter - a target close to the ground is masked
                // by ground clutter: the beam to it passes through the clutter region near
                // the surface, and the clutter/MTI processing that suppresses it shrinks
                // the detection range. The factor is a pure function of the target's AGL
                // (x 0.3 at the surface, ~ 1 above ~1 km) and applies unconditionally -
                // a low target sits in the clutter whether or not we also look down.
                var agl = e.Altitude - _sim.Area.Terrain.HeightAt(e.Pos.X, e.Pos.Y);
                effectiveRadarRange *= RadarPhysics.ClutterFactor(agl);

                // T2.3(b): Doppler notch - a target crossing the beam (|radial| <= 30 m/s)
                // while the radar looks down (the target below us, so the beam passes
                // through ground clutter) is rejected by the same clutter/MTI processing:
                // it cuts the detection range to a quarter. A target at or above our
                // altitude is out of the clutter region, so no notch. The radial velocity
                // is the true line-of-sight component of the target's velocity - a physical
                // property of the geometry, like the RCS aspect, not a measurement.
                var radial = Vec3.Dot(e.Velocity, (e.Pos - a.Pos).Normalized);
                if (e.Pos.Z < a.Pos.Z && RadarPhysics.InNotch(radial))
                    effectiveRadarRange *= RadarPhysics.NotchFactor;

                // T3.2(a): burn-through - the return must beat the combined floor
                // (noise + jamming), which shortens the effective range to the burn-
                // through radius. Applied after the clutter/notch factors so the
                // physics sees the radar's full unjammed range against this target.
                // (The load is a pure function of the geometry - no RNG, so the
                // determinism contract holds: same seed => same picture.)
                if (jamPower > 0)
                    effectiveRadarRange = JammingPhysics.BurnThroughRange(effectiveRadarRange, jamPower, JammingPhysics.AirSensitivity);

                // T2.4(a): IRST - the infrared signature scales with the target's aspect
                // (rear = exhaust plume, hottest; nose-on, coolest - the mirror image of
                // stealth shaping) and its altitude (near the ground it blends into the
                // warm ground background). Like the RCS aspect, these are properties of
                // the target: true geometry in, honest (noisy) estimate out.
                var effectiveIrstRange = irstRange * IrPhysics.AspectFactor(aspect) * IrPhysics.AltitudeFactor(agl);

                // Keep the best (highest quality) sensor contact for this target.
                Contact? best = null;

                // Radar contact (long range, coarser). The skill factor (T3.1c) scales the
                // quality: a better pilot works the radar better (0.85..1.15, 1.0 at the
                // default skill). The C7 terms (the scan ripple, the held-track confirmation)
                // are *not* folded in here: they modulate the *reported* fire-control
                // quality below, after the per-target best-sensor selection - which sensor
                // sees the target best is a stable physical fact (range and precision), not
                // something the beam's phase should flip tick to tick. The SEAD ground-
                // emitter picture is deliberately untouched: an awareness cue (no track
                // object, no launch gate), not a fire-control track.
                if (dist < effectiveRadarRange)
                    best = Better(best, MakeContact(a, e, dist, effectiveRadarRange, SensorType.Radar,
                        quality: (0.6 + 0.4 * (1 - dist / effectiveRadarRange)) * JammingPhysics.QualityFactor(dist, jamPower, JammingPhysics.AirSensitivity) * skillFactor,
                        error: 120 + dist * 0.012));

                // Visual contact (short range, sharp; stealth coatings barely matter). H2:
                // cloud cells block it - the eye cannot see through cloud.
                if (dist < visualRange && !cloudBlocked)
                    best = Better(best, MakeContact(a, e, dist, visualRange, SensorType.Visual,
                        quality: 0.85 + 0.15 * (1 - dist / visualRange),
                        error: 40 + dist * 0.004));

                // IR lock (aspect-limited, for the IR missile). H2: cloud cells block it -
                // the seeker cannot acquire through cloud.
                if (ir != null && dist < irLockRange && !cloudBlocked)
                {
                    // Q4: gate the aspect on the sensor's *estimated* position of the target
                    // (its current track), not the true position - a real IR seeker acquires
                    // on what it has measured. On the first tick there is no track yet, so the
                    // gate passes and the first fix establishes the track (a real seeker
                    // acquires on a rough first bearing).
                    var irTrack = PeekTrack(a.Id, e.Id);
                    if (irTrack == null || Math.Abs(a.AspectToPosition(irTrack.Position)) < ir.MaxAspect)
                        best = Better(best, MakeContact(a, e, dist, irLockRange, SensorType.Infrared,
                            quality: 0.7 + 0.3 * (1 - dist / irLockRange),
                            error: 60 + dist * 0.006));
                }

                // IRST (T2.4): passive infrared search of the engine plume. It sees heat,
                // not radar cross-section, so a stealth target is fully visible to it -
                // this is the sensor that "sees through" stealth. It is coarser and
                // lower-quality than radar (so where a live radar fix reaches, the radar
                // contact still wins the per-target best), and - being passive - it never
                // appears on the target's RWR.
                // H2: cloud cells block it too - IR cannot pass through cloud (the scalar
                // IrFactor already scales the range statistically; the cell is the volume).
                if (dist < effectiveIrstRange && !cloudBlocked)
                    best = Better(best, MakeContact(a, e, dist, effectiveIrstRange, SensorType.InfraredSearch,
                        quality: 0.5 + 0.3 * (1 - dist / effectiveIrstRange),
                        error: 150 + dist * 0.02));

                if (best == null) continue;

                // C7: the scan ripple and the held-track confirmation modulate the
                // *reported* fire-control quality of the selected radar contact - the
                // solution freshness the launch gate, the data-link merge, and the target
                // selection read. They are deliberately *not* part of the sensor selection
                // above (which sensor sees the target best is a stable physical fact -
                // range and precision - not something the beam's phase should flip tick to
                // tick), and the detection membership is unchanged either way: a radar
                // holds its track file between scans, it does not blink the target out of
                // the picture. The confirmation reads the track as of its last update
                // (PeekTrack, no ghost side effect; the track is folded below, so the
                // factor lags one tick - immaterial against the 6 s confirmation constant).
                if (best.Source == SensorType.Radar)
                {
                    var held = PeekTrack(a.Id, e.Id);
                    best.Quality = MathUtil.Clamp(best.Quality
                        * RadarPhysics.ScanFactor(time, a.Id, Vec3.HeadingOf(e.Pos - a.Pos))
                        * RadarPhysics.ConfirmationFactor(held?.HeldSeconds ?? 0.0), 0, 1);
                }

                // Smooth the track so the reported position and the derived velocity are
                // stable (a radar tracks; it does not re-noise the same target every tick).
                var track = GetTrack(a.Id, e.Id);
                track.Update(best.EstimatedPosition, time);
                track.Source = best.Source; // X11: remember the source for coasting
                best.EstimatedPosition = track.Position;
                best.EstimatedVelocity = track.Velocity;

                // I3: stamp the identification this contact carries, and remember it on the
                // track so a coasted contact (emitted while the target is masked) keeps it
                // instead of reverting to the Hostile default. Off (the default - every
                // existing battle) leaves both at Hostile, preserving the invariant.
                if (_sim.IffEnabled)
                    best.Identification = Identify(a, e);
                track.Identification = best.Identification;

                contacts.Add(best);
            }

            // X11: coast tracks that were not updated this tick, so a temporarily-masked
            // target stays in the picture for a short window instead of flickering out.
            CoastTracks(a, contacts, time);

            a.OwnContacts = contacts;

            // The aircraft's own radar state (T2.4b): off when the pilot has it off (a
            // silent stealth jet - a radar that is off is not searching or tracking),
            // searching otherwise, tracking if it holds a radar track.
            a.RadarState = !a.RadarOn ? RadarState.Off
                : a.OwnContacts.Any(c => c.Source == SensorType.Radar)
                    ? RadarState.Track
                    : RadarState.Search;

            // SEAD (T3.2(c)): the aircraft's own radar detects radiating ground emitters
            // (SAM sites, fire-control and early-warning radars) within range + line of
            // sight. This is a separate picture from the aircraft contacts: ground units
            // are not aircraft, so they never feed the air-to-air logic (target
            // acquisition, weapon selection) or the data link - only the SEAD trigger
            // reads GroundContacts. The detection is a pure function of geometry (range +
            // LOS; no sensor-noise draw), so it keeps the battle deterministic. A ground
            // unit is only detectable while it radiates (its radar is on): a silent or
            // destroyed emitter gives no return. Crucially this works even while the
            // aircraft is jamming - its jamming degrades how the GROUND radar sees IT, not
            // how IT sees the (non-jamming) ground emitters - which is what lets a SEAD
            // platform find the threat it is there to suppress.
            var groundContacts = new List<Contact>(4);
            if (a.RadarOn)
            {
                var groundRange = a.Model.RadarRange * w.SensorFactor * a.EffectiveSensorFactor * a.EffectiveRadarFactor; // T4.3(c): damage shrinks the suite's SEAD reach too; I1: the radar subsystem's health rides it as well
                foreach (var g in _sim.GroundUnits)
                {
                    if (!g.Alive || g.Faction == a.Faction) continue;
                    if (g.RadarState == RadarState.Off) continue; // not radiating: no return
                    var gdist = (g.Position - a.Pos).Length;
                    if (gdist > groundRange) continue;
                    if (!HasLineOfSight(a.Pos, g.Position)) continue;
                    groundContacts.Add(new Contact
                    {
                        TargetId = g.Id,
                        EstimatedPosition = g.Position, // stationary + fixed: the radar pins it (no noise draw)
                        Range = gdist,
                        Quality = 0.6 + 0.4 * (1 - gdist / groundRange),
                        Source = SensorType.Radar,
                    });
                }
            }
            a.GroundContacts = groundContacts;

            // I2 (the naval-strike picture): the aircraft's own radar also detects surface
            // ships - the return is off the <i>hull</i>, so a ship needs no radar of its
            // own to be seen (a dark ship is still detectable; the SEAD loop's radiating
            // gate has no naval counterpart). Same template as the ground loop: a separate
            // picture (ships are not aircraft - they never feed the air-to-air logic or the
            // data link; only the anti-ship side action reads SeaContacts), a pure function
            // of geometry (range + LOS, no sensor-noise draw -> deterministic). The range
            // carries the surface-return scaling: the detection range scales with the
            // clutter-scaled RCS to the 1/4 power (<see cref="Tuning.Naval.SurfaceRcsFactor"/>
            // folds the sea clutter into the effective return - the "the physics says, the
            // sensor says less" convention). The ship moves, so the contact carries its
            // exact velocity (the honest estimate a midcourse/seeker solution would use).
            var seaContacts = new List<Contact>(4);
            if (a.RadarOn)
            {
                var seaBase = a.Model.RadarRange * w.SensorFactor * a.EffectiveSensorFactor * a.EffectiveRadarFactor; // T4.3(c)/I1: weather + damage shrink the suite's reach, as in the ground loop
                foreach (var s in _sim.Ships)
                {
                    if (!s.Alive || s.Faction == a.Faction) continue;
                    var surfaceFactor = Math.Pow(s.Rcs * Tuning.Naval.SurfaceRcsFactor, 0.25);
                    var seaRange = seaBase * surfaceFactor;
                    var sdist = (s.Pos - a.Pos).Length;
                    if (sdist > seaRange) continue;
                    if (!HasLineOfSight(a.Pos, s.Pos)) continue;
                    seaContacts.Add(new Contact
                    {
                        TargetId = s.Id,
                        EstimatedPosition = s.Pos, // the surface return pins it (no noise draw)
                        EstimatedVelocity = s.Velocity, // exact: the ship's own velocity
                        Range = sdist,
                        Quality = 0.6 + 0.4 * (1 - sdist / seaRange),
                        Source = SensorType.Radar,
                    });
                }
            }
            a.SeaContacts = seaContacts;
        }

        // A new sensor picture is available; invalidate any cached RWR tracking maps.
        _sim.BumpSensorGeneration();
    }

    /// <summary>The higher-quality contact (the existing one wins ties).</summary>
    private static Contact? Better(Contact? existing, Contact candidate) =>
        existing == null || candidate.Quality > existing.Quality ? candidate : existing;

    /// <summary>Per-observer, per-target tracks (observer id -> target id -> track).</summary>
    private readonly Dictionary<int, Dictionary<int, Track>> _tracks = new();

    private Track GetTrack(int observerId, int targetId)
    {
        if (!_tracks.TryGetValue(observerId, out var byTarget))
        {
            byTarget = new Dictionary<int, Track>();
            _tracks[observerId] = byTarget;
        }
        if (!byTarget.TryGetValue(targetId, out var track))
        {
            track = new Track();
            byTarget[targetId] = track;
        }
        return track;
    }

    /// <summary>
    /// The existing track for a target, or null if none - without creating one. Used to read
    /// a track's current estimate (e.g. for the IR aspect gate) without the side effect of
    /// <see cref="GetTrack"/>, which would leave an un-updated (ghost) track for a target the
    /// sensors do not actually see.
    /// </summary>
    private Track? PeekTrack(int observerId, int targetId)
    {
        if (!_tracks.TryGetValue(observerId, out var byTarget)) return null;
        return byTarget.TryGetValue(targetId, out var track) ? track : null;
    }

    /// <summary>
    /// How long (s) a track coasts after its last fix before it is dropped (X11). A
    /// temporarily-masked target (behind terrain, briefly out of range) stays in the
    /// contact list for this window, predicted forward on its last velocity, so the
    /// picture does not flicker. Long enough to bridge a brief mask, short enough that a
    /// truly-gone target does not linger as a ghost.
    /// </summary>
    private const double CoastWindow = 3.0;

    /// <summary>
    /// X11: emit coasted contacts for this observer's tracks that were *not* updated this
    /// tick (the target is temporarily masked), and drop tracks that have coasted past the
    /// window or whose target is gone. Detected targets are already in <paramref name="contacts"/>
    /// (their track was updated this tick, so <c>LastTime == time</c>) and are skipped.
    /// Coasting is pure prediction (no RNG), so it keeps the sim deterministic.
    /// </summary>
    private void CoastTracks(Aircraft a, List<Contact> contacts, double time)
    {
        if (!_tracks.TryGetValue(a.Id, out var byTarget) || byTarget.Count == 0) return;

        var toRemove = new List<int>();
        var coasting = new List<(int TargetId, Track Track)>();
        foreach (var (targetId, track) in byTarget)
        {
            // Updated this tick -> already in the contact list; do not duplicate it.
            if (track.LastTime >= time) continue;

            // A destroyed (or vanished) target's track is dropped immediately: coasting it
            // would leave a ghost contact the pilot could waste a missile on.
            var target = _sim.GetAircraft(targetId);
            if (target == null || !target.Alive)
            {
                toRemove.Add(targetId);
                continue;
            }

            var gap = time - track.LastTime;
            if (gap > CoastWindow)
            {
                toRemove.Add(targetId); // coasted too long; the track is stale
                continue;
            }

            coasting.Add((targetId, track));
        }

        // Emit the coasted contacts in a stable, spec-defined order (by target id) rather
        // than the dictionary's enumeration order: after a remove + re-add, slot reuse can
        // reorder a Dictionary's enumeration, and that order feeds order-dependent pilot
        // decisions (first-match head-on, quality ties, first-new contact). The target id
        // is unique per track, so the sort is a total order - the picture becomes a pure
        // function of the set of coasting targets, independent of slot history or runtime.
        coasting.Sort((x, y) => x.TargetId.CompareTo(y.TargetId));
        foreach (var (targetId, track) in coasting)
        {
            var gap = time - track.LastTime;
            // Coast: predict the position forward on the last velocity. The quality decays
            // with the coast's age so a stale track is clearly less trustworthy than a live
            // fix (and loses any data-link tie to a fresher allied contact).
            var coasted = track.Position + track.Velocity * gap;
            contacts.Add(new Contact
            {
                TargetId = targetId,
                EstimatedPosition = coasted,
                EstimatedVelocity = track.Velocity,
                Range = (coasted - a.Pos).Length,
                Quality = 0.3 * (1.0 - gap / CoastWindow),
                Source = track.Source,
                IsCoasted = true, // a pure prediction, not a fresh fix - the launch gate refuses it
                Identification = track.Identification, // I3: a masked track keeps its identification
            });
        }

        foreach (var id in toRemove) byTarget.Remove(id);
    }

    /// <summary>
    /// The identification an observer derives for a detected target (I3) - a pure function
    /// of the target's classification, faction, and IFF state, with no RNG draw (so it never
    /// shifts the sensor noise stream). Civilian traffic is <see cref="Identification.Neutral"/>;
    /// the other coalition is <see cref="Identification.Hostile"/> (unchanged from the
    /// enemies-only invariant); a same-coalition military airframe is
    /// <see cref="Identification.Friendly"/> when its IFF transponder is answering (and the
    /// airframe is equipped) and <see cref="Identification.Unknown"/> when it is silent. It
    /// models the IFF answer as a fact rather than a probabilistic interrogation - the v1
    /// simplification - and is sensor-source independent (radar, visual, IR, and IRST fixes
    /// all resolve the same way).
    /// </summary>
    private static Identification Identify(Aircraft observer, Aircraft target)
    {
        if (target.Classification == Classification.Civilian)
            return Identification.Neutral;
        if (target.Faction != observer.Faction)
            return Identification.Hostile;
        return target.IffOn && target.Model.HasIff
            ? Identification.Friendly
            : Identification.Unknown;
    }

    private Contact MakeContact(Aircraft a, Aircraft e, double dist, double maxRange, SensorType source, double quality, double error)
    {
        // Add sensor position error (random offset, scaled by range). The Z error is
        // symmetric (not clamped to >= 0) so the altitude estimate has no one-sided bias:
        // a clamped error would always over-estimate altitude, and the pilot intercepts
        // toward the estimate.
        var errX = (_sim.Rng.NextDouble() * 2 - 1) * error;
        var errY = (_sim.Rng.NextDouble() * 2 - 1) * error;
        var errZ = (_sim.Rng.NextDouble() * 2 - 1) * error * 0.5;
        var est = e.Pos + new Vec3(errX, errY, errZ);
        return new Contact
        {
            TargetId = e.Id,
            EstimatedPosition = est,
            Range = dist,
            Quality = MathUtil.Clamp(quality, 0, 1),
            Source = source,
        };
    }

    /// <summary>
    /// Line-of-sight test between two points, ray-marched over the terrain. Radar and
    /// visual sensors are blocked by ground in the way.
    ///
    /// Two performance guards (D2) keep this O(1) in the common case instead of
    /// O(range/500m) per pair, which is what made the per-tick O(N^2) sensor pass the
    /// dominant cost at 100+ aircraft:
    ///  - A <see cref="FlatTerrain"/> map has no ground to block anything, and both
    ///    endpoints are airborne (a live aircraft is above the ground), so the line is
    ///    never occluded - return true without marching. This is exact, not an
    ///    approximation: on flat ground every interpolated point is above the terrain.
    ///  - On real (heightmap) terrain the march step is capped so a very distant pair
    ///    can't force hundreds of samples; the step grows with range to bound the work.
    /// </summary>
    private bool HasLineOfSight(Aircraft a, Aircraft e) => HasLineOfSight(a.Pos, e.Pos);

    /// <summary>
    /// Line-of-sight test between two points (see the aircraft overload for the terrain
    /// ray-march and its performance guards). Exposed on raw points so the SEAD ground-
    /// emitter detection (T3.2(c)) can test a line from the aircraft to a ground unit.
    /// </summary>
    private bool HasLineOfSight(Vec3 from, Vec3 to)
    {
        var dist = (to - from).Length;
        if (dist < 1) return true;

        var terrain = _sim.Area.Terrain;
        if (terrain is FlatTerrain) return true; // flat ground: unobstructed (see above)

        var steps = (int)(dist / 500.0) + 1;
        steps = Math.Min(steps, MaxLosSteps); // bound the sample count for distant pairs
        for (var i = 1; i < steps; i++)
        {
            var t = i / (double)steps;
            var p = from + (to - from) * t;
            if (p.Z < terrain.HeightAt(p.X, p.Y)) return false;
        }
        return true;
    }
}
