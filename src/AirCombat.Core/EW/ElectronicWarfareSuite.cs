using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.EW;

/// <summary>
/// A per-aircraft electronic-warfare / self-protection suite, combining:
///  - <b>RWR</b> (radar warning receiver): passive warning when an enemy radar has a track on us.
///  - <b>MAW</b> (missile approach warning): passive warning of an inbound missile.
///  - <b>Countermeasures</b>: flares (vs IR) and chaff (vs radar), deployed automatically.
///  - <b>Jammer</b>: active ECM that degrades enemy radar sensors (and radar-guided missiles).
///
/// The suite manages its own jammer and countermeasures; the pilot reads the warnings to
/// decide tactics (e.g. evade on MAW).
/// </summary>
public sealed class ElectronicWarfareSuite
{
    /// <summary>The aircraft this suite is fitted to.</summary>
    public required Aircraft Aircraft { get; init; }

    /// <summary>RWR: we are currently being tracked by an enemy *air* radar.</summary>
    public bool RwrAlert { get; private set; }

    /// <summary>The id of the aircraft whose radar is tracking us (if any).</summary>
    public int? RwrTrackerId { get; private set; }

    /// <summary>RWR: we are currently being tracked by an enemy *ground* radar.</summary>
    public bool GroundRwrAlert { get; private set; }

    /// <summary>The id of the ground unit whose radar is tracking us (if any).</summary>
    public int? GroundRwrTrackerId { get; private set; }

    /// <summary>MAW: an inbound missile, if any (the true missile - used for its seeker type).</summary>
    public Missile? InboundMissile { get; private set; }

    /// <summary>
    /// MAW: the *estimated* position of the inbound missile (X10). A real MAW is a passive
    /// sensor: it measures a bearing + rough range to the missile, not its exact position.
    /// The pilot evades on this estimate (smoothed into a track), not on the missile's true
    /// position - so the evasion is honest and carries the MAW's bearing/range error.
    /// </summary>
    public Vec3? InboundMissileEstimate { get; private set; }

    /// <summary>
    /// MAW: the *estimated* velocity of the inbound missile (X10) - the smoothed track
    /// velocity, not the missile's true velocity. The pilot uses it to estimate the
    /// missile's speed, hence its turn capability (the F-pole: a faster missile turns
    /// through a smaller angle per second), so the evasion is honest (T2.1c). The setter is
    /// internal (a testability seam): a focused unit test can drive the F-pole with a known
    /// MAW velocity instead of running the noisy track to convergence.
    /// </summary>
    public Vec3? InboundMissileVelocity { get; internal set; }

    /// <summary>
    /// RWR: the *estimated* position of the enemy ground radar tracking us (X10). A real
    /// RWR measures a bearing + rough range to the emitter, not its exact position. The
    /// pilot's SAM-site avoidance uses this estimate, not the site's true position.
    /// </summary>
    public Vec3? GroundRwrEstimate { get; private set; }

    /// <summary>Whether the jammer is currently transmitting.</summary>
    public bool Jamming { get; private set; }

    // Tracks that smooth the MAW / RWR bearing+range measurements into stable position
    // estimates (X10). Reset when the tracked object disappears, so a new threat starts
    // from a fresh fix rather than coasting from a stale one.
    private Sensors.Track? _mawTrack;
    private Sensors.Track? _rwrTrack;

    // The passive-estimate trackers keep their pre-P1 filter behavior: P1 retuned the
    // sensor air tracks (Tuning.Tracking), not these cueing estimators - the MAW feeds
    // the pilot's missile-evasion geometry and the RWR the SAM-site avoidance, and both
    // want the fast, lightly-smoothed solution a closing threat needs. The old per-update
    // gains (position α = 0.5, velocity β = 0.3) translate to these first-order time
    // constants at the 0.1 s tick - τ = gap·(1 − gain)/gain: 0.1·0.5/0.5 = 0.1 s and
    // 0.1·0.7/0.3 = 7/30 s - so at the tick cadence the filter's per-fix gains are
    // exactly what they were before the retune. Internal so the test suite pins the
    // translation itself (TrackFilterTests), not a copy of the literals.
    internal const double PassiveEstimatePositionTau = 0.1;
    internal const double PassiveEstimateVelocityTau = 7.0 / 30.0;

    /// <summary>
    /// Countermeasures per burst. A real dispenser pops a small burst of flares/chaff, not
    /// a single round, so a burst is a few countermeasures. Internal so the test suite can
    /// pin the burst-count response against the full-burst size.
    /// </summary>
    internal const int BurstSize = 3;

    // Missile ids this aircraft has already bursted at. A missile is bursted at most once:
    // the old model rolled a decoy every tick a missile sat inside the 1 km shell, which at
    // a ~55% per-tick rate made a successful decoy nearly certain. A single burst per
    // missile keeps the decoy probability realistic, and (crucially) prevents an endless
    // decoy -> re-acquire -> re-decoy loop once seekers can re-acquire their target. Missile
    // ids are never reused, so the set is bounded by the number of missiles in the battle.
    private readonly HashSet<int> _bursted = new();

    /// <summary>Update warnings and run active defenses for one tick.</summary>
    public void Update(BattleSimulation sim)
    {
        var a = Aircraft;
        if (!a.Alive)
        {
            RwrAlert = false;
            RwrTrackerId = null;
            GroundRwrAlert = false;
            GroundRwrTrackerId = null;
            InboundMissile = null;
            InboundMissileEstimate = null;
            InboundMissileVelocity = null;
            GroundRwrEstimate = null;
            _mawTrack = null;
            _rwrTrack = null;
            _bursted.Clear();
            Jamming = false;
            return;
        }

        // MAW: any live, non-decoyed missile inbound on us.
        InboundMissile = sim.IncomingMissileOn(a.Id);

        // MAW estimate (X10): a passive MAW measures a bearing + rough range to the
        // missile, not its exact position. Smooth the noisy fix into a track so the
        // pilot's evade is stable; reset the track when the missile is gone so a new
        // threat starts from a fresh fix.
        if (InboundMissile is { } inbound)
        {
            _mawTrack ??= new Track(PassiveEstimatePositionTau, PassiveEstimateVelocityTau);
            _mawTrack.Update(EstimateInboundMissile(sim, inbound, a), sim.Time);
            InboundMissileEstimate = _mawTrack.Position;
            InboundMissileVelocity = _mawTrack.Velocity;
        }
        else
        {
            _mawTrack = null;
            InboundMissileEstimate = null;
            InboundMissileVelocity = null;
        }

        // Make sure the shared RWR tracking maps reflect the latest sensor pictures.
        // Built once per sensor generation (shared by every suite), so this is a cheap
        // check here and an O(1) lookup below instead of scanning every enemy's contact
        // list (D3). It also covers direct Update() calls (as in the unit tests), where
        // the tick's explicit build does not run.
        if (sim.RwrBuiltForGen != sim.SensorGen)
            sim.BuildRwrPictures();

        // RWR: are we present in any enemy's *own* radar picture? (The RWR hears the
        // enemy's radar emissions, not their data link - so it uses OwnContacts.)
        var airTracker = sim.GetAirRwrTracker(a.Id);
        RwrAlert = airTracker != null;
        RwrTrackerId = airTracker;

        // RWR: enemy *ground* radars (early warning + SAM fire control) tracking us.
        var groundTracker = sim.GetGroundRwrTracker(a.Id);
        GroundRwrAlert = groundTracker != null;
        GroundRwrTrackerId = groundTracker;

        // RWR estimate (X10): a passive RWR measures a bearing + rough range to the
        // tracking ground radar, not its exact position. The pilot's SAM-site avoidance
        // uses this estimate. Reset the track when the emitter disappears.
        if (groundTracker is { } gtId)
        {
            var emitter = sim.GetGroundUnit(gtId);
            if (emitter is { Alive: true })
            {
                _rwrTrack ??= new Track(PassiveEstimatePositionTau, PassiveEstimateVelocityTau);
                _rwrTrack.Update(EstimateGroundEmitter(sim, emitter, a), sim.Time);
                GroundRwrEstimate = _rwrTrack.Position;
            }
            else
            {
                _rwrTrack = null;
                GroundRwrEstimate = null;
            }
        }
        else
        {
            _rwrTrack = null;
            GroundRwrEstimate = null;
        }

        // Jammer (T3.2(b)): the pilot schedules the jammer - <c>a.JammerOn</c> is set by
        // the pilot each tick (transmit while a radar threat is present, plus a quiet
        // window after the last warning; dark for an airframe without a jammer). We run
        // before the pilots in the tick, so we read the *previous* tick's decision - the
        // same deliberate-lag pattern as <c>RadarOn</c>.
        //
        // Emission control (T2.4b) still applies on top: a stealth airframe flying silent
        // (radar off) keeps its jammer dark - jamming is an active emission, and a pilot
        // who went silent to stay undetected does not switch on a louder transmitter than
        // the radar. The one exception is a life-threatening inbound missile: self-
        // protection beats stealth, so a silent jet still jams when attacked. For
        // non-stealth airframes (RadarOn always true) the extra term is a no-op.
        Jamming = a.Model.JammerRange > 0 && a.JammerOn && (a.RadarOn || InboundMissile != null);

        // Countermeasures: deploy when a missile is close.
        DeployCountermeasures(sim);
    }

    private void DeployCountermeasures(BattleSimulation sim)
    {
        var a = Aircraft;
        foreach (var m in sim.Missiles)
        {
            if (m.State == MissileState.Dead || m.Decoyed || m.TargetId != a.Id) continue;
            // Q2: gate on the MAW's *estimated* range (a passive bearing+range measurement
            // with sensor error), not the missile's true position - the trigger is honest,
            // consistent with the rest of the suite (X10).
            var est = EstimateInboundMissile(sim, m, a);
            if ((est - a.Pos).Length > 1_000) continue;

            // One burst per missile (see _bursted). The first time a missile enters the
            // 1 km shell we pop a burst; we do not re-burst it on later ticks (or after it
            // re-acquires its target), which is what made the old per-tick model decoy
            // almost every inbound missile.
            if (!_bursted.Add(m.Id)) continue;

            var isIr = !m.Type.IsRadarGuided;
            var cm = isIr ? a.Loadout.Flares : a.Loadout.Chaff;
            if (cm <= 0) continue;

            // Pop a burst of up to BurstSize countermeasures; one success roll for the burst.
            // The burst size (what the loadout could supply, capped) feeds the F4
            // discrimination model: a bigger burst presents more competing sources (flares) or
            // a brighter cloud (chaff), and a depleted loadout presents a weaker burst.
            var count = Math.Min(BurstSize, cm);
            if (isIr) a.Loadout.Flares -= count; else a.Loadout.Chaff -= count;
            if (sim.Rng.NextDouble() < DecoyProbability(m, a, est, count))
            {
                m.Decoyed = true;
                m.TargetId = null;
                m.DecoyAge = m.Age;
                sim.RaiseEvent(SimEventType.Decoy, $"{a.Callsign} decoys {m.Type.Name} with {(isIr ? "flares" : "chaff")}");
            }
        }
    }

    /// <summary>
    /// Manual countermeasure deployment (M1 - the player's defensive-suite command on the
    /// manual-flight seam): one burst against the <b>nearest</b> inbound missile on this
    /// jet, read on the MAW's honest estimate (the same picture the automatic deploy uses -
    /// a bearing + rough range, never the missile's true position), the type the threat
    /// calls for (an IR missile -> flares, a radar missile -> chaff), and the same
    /// geometry/seeker decoy model as the automatic burst. Two deliberate differences from
    /// the automatic deploy: <b>no range gate</b> (the player decides when to dispense - the
    /// decoy model judges the outcome, so a long-range burst is a weak burst, not a banned
    /// one) and <b>no one-burst-per-missile latch</b> (the player may burst a missile whose
    /// first burst failed - that retry is the point of the manual command; the automatic
    /// deploy's latch is untouched, so it still gets its own burst at the 1 km shell). With
    /// no missile inbound, or no countermeasures of the needed type left, nothing is
    /// dispensed (the command is a no-op).
    /// </summary>
    /// <param name="sim">The battle (the missile list + the decoy roll's RNG).</param>
    /// <returns>Whether a burst was dispensed (the decoy outcome rides the roll; a success
    /// raises the same <see cref="SimEventType.Decoy"/> event the automatic path does).</returns>
    public bool TryDeployCountermeasuresManual(BattleSimulation sim)
    {
        var a = Aircraft;
        // The nearest inbound missile on the MAW's estimate (the honest picture).
        Missile? nearest = null;
        var nearestDist = double.MaxValue;
        var nearestEst = default(Vec3);
        foreach (var m in sim.Missiles)
        {
            if (m.State == MissileState.Dead || m.Decoyed || m.TargetId != a.Id) continue;
            var est = EstimateInboundMissile(sim, m, a);
            var d = (est - a.Pos).Length;
            if (d < nearestDist)
            {
                nearestDist = d;
                nearest = m;
                nearestEst = est;
            }
        }
        if (nearest is null) return false; // nothing inbound - no defensive dispense

        var isIr = !nearest.Type.IsRadarGuided;
        var cm = isIr ? a.Loadout.Flares : a.Loadout.Chaff;
        if (cm <= 0) return false; // the needed countermeasure is spent

        // Same burst + roll model as the automatic deploy (the burst size feeds the F4
        // discrimination model: a depleted loadout presents a weaker burst).
        var count = Math.Min(BurstSize, cm);
        if (isIr) a.Loadout.Flares -= count; else a.Loadout.Chaff -= count;
        if (sim.Rng.NextDouble() < DecoyProbability(nearest, a, nearestEst, count))
        {
            nearest.Decoyed = true;
            nearest.TargetId = null;
            nearest.DecoyAge = nearest.Age;
            sim.RaiseEvent(SimEventType.Decoy, $"{a.Callsign} decoys {nearest.Type.Name} with {(isIr ? "flares" : "chaff")}");
        }
        return true;
    }

    /// <summary>
    /// The probability that a countermeasure burst decoys an inbound missile (T2.2b, F4): a
    /// function of the engagement <b>geometry</b> and the <b>seeker type</b>, not a flat
    /// skill roll. The geometry factors are shared; the seeker-type term is what F4 adds -
    /// flare seduction for an IR seeker, a chaff-cloud centroid competition for a radar
    /// seeker, each read from what the suite can know (the MAW estimate <paramref name="est"/>,
    /// the missile's flight direction, the defender's flight state, and its loadout's burst
    /// size <paramref name="burstCount"/>).
    ///
    /// <para><b>Shared geometry (T2.2b):</b></para>
    /// <list type="bullet">
    /// <item><b>Aspect</b> - where the missile is relative to the aircraft's nose. Flares
    /// work best from <i>behind</i> (the seeker sees the bright flare ahead of the
    /// target's engines); chaff works best from <i>ahead</i> (the cloud sits between the
    /// seeker and the target). x1.5 in the favorable hemisphere, x0.5 in the other.</item>
    /// <item><b>Angle-off</b> - how directly the missile is closing. A head-on missile
    /// leaves the least time for the decoy to separate from the target (x0.75); a crossing
    /// missile gets no penalty.</item>
    /// <item><b>Range</b> - the closer the missile, the less time the seeker has to re-lock
    /// onto the decoy (x1.0 at >= 500 m, falling to 0 as it closes to zero).</item>
    /// </list>
    ///
    /// <para><b>IR seeker (Fox 1) - flare seduction (F4):</b> the geometry above modulated by
    /// <list type="bullet">
    /// <item><b>Altitude</b> - a cold, clean sky background lets the flare stand out as a hot
    /// point source (<see cref="Tuning.Countermeasures.FlareAltitudeGain"/>, ramping to
    /// <see cref="Tuning.Countermeasures.FlareAltRefAlt"/>).</item>
    /// <item><b>Thrust</b> - an afterburning plume outshines the flare, so seduction of an
    /// afterburning jet is harder (<see cref="Tuning.Countermeasures.FlareAfterburnerMask"/>).</item>
    /// <item><b>Burst count</b> - more flares in the burst, more competing IR sources for the
    /// seeker to discriminate (<see cref="Tuning.Countermeasures.FlareBurstFloor"/>, ramping to
    /// 1.0 at a full burst); this is also how depletion bites.</item>
    /// </list></para>
    ///
    /// <para><b>Radar seeker (Fox 2 SARH / Fox 3 ARH / Fox 0 command SAM) - chaff (F4):</b> the
    /// geometry above modulated by the <b>centroid-vs-range-gate competition</b>: the burst forms
    /// a dipole cloud whose effective RCS (<see cref="Tuning.Countermeasures.ChaffCloudRcsPerStrip"/>
    /// per countermeasure) competes with the target's own aspect-aware RCS (G1) for the seeker's
    /// centroid - the cloud's share of the return, <c>σ_cloud / (σ_cloud + σ_target)</c>, pulls
    /// the track off the target. A radar seeker's discrimination on top: an <b>active</b> seeker
    /// (fire-and-forget, Fox 3) carries ECCM - Doppler separates the decelerating, wind-drifting
    /// cloud from the flying target (the ARH chaff-discrimination constant below); a
    /// <b>semi-active</b> seeker (Fox 2, riding the launcher's illumination) and a <b>command-guided
    /// SAM</b> (Fox 0, its fire-control track) lack it and are fully pulled (x1.0).</para>
    ///
    /// The base burst success rate is 0.55 and skill multiplies the result modestly
    /// (x1.0...1.2): a good pilot times the burst better, but geometry and the seeker type
    /// dominate. The result is clamped to [0, 1]. No RNG here - the one success roll stays
    /// where it was, so the determinism contract (fixed RNG stream) is preserved.
    /// <paramref name="burstCount"/> is the countermeasures actually in the burst (the
    /// loadout's supply, capped at <see cref="BurstSize"/>); it is >= 1 on the deployment path.
    /// </summary>
    internal static double DecoyProbability(Missile m, Aircraft a, Vec3 est, int burstCount)
    {
        var toMissile = est - a.Pos;
        if (toMissile.Length < 1e-6) return 0.0;
        var los = toMissile.Normalized;

        // Aspect: where the missile is relative to the aircraft's nose (+1 dead ahead).
        var cosAspect = MathUtil.Clamp(Vec3.Dot(Vec3.FromHeading(a.Heading), los), -1, 1);

        // Angle-off: how directly the missile is closing (1 = dead ahead, 0 = crossing).
        var closing = Math.Max(0.0, -MathUtil.Clamp(Vec3.Dot(m.Vel.Normalized, los), -1, 1));

        // Flares prefer the rear hemisphere; chaff prefers the front. +1 = fully favorable.
        var aspectPref = m.Type.IsRadarGuided ? cosAspect : -cosAspect;
        var aspectFactor = 1.0 + 0.5 * aspectPref;                  // 0.5 .. 1.5
        var angleOffFactor = 1.0 - 0.25 * closing;                  // 0.75 .. 1.0
        var rangeFactor = Math.Min(1.0, toMissile.Length / 500.0);  // 0 .. 1
        var skillFactor = 1.0 + 0.2 * a.Skill;                      // 1.0 .. 1.2
        var geometry = 0.55 * aspectFactor * angleOffFactor * rangeFactor * skillFactor;

        if (!m.Type.IsRadarGuided)
        {
            // IR seeker (Fox 1): flare seduction. Altitude (cold background), thrust (an
            // afterburning plume outshines the flare), and the burst's flare count (more
            // competing sources, harder discrimination - and depletion weakens the burst).
            var altitudeFactor = 1.0 + Tuning.Countermeasures.FlareAltitudeGain
                * Math.Min(1.0, a.Altitude / Tuning.Countermeasures.FlareAltRefAlt);
            var thrustFactor = a.Afterburner ? Tuning.Countermeasures.FlareAfterburnerMask : 1.0;
            var burstFraction = (burstCount - 1) / (double)(BurstSize - 1); // 0 at one flare, 1 at a full burst
            var burstFactor = Tuning.Countermeasures.FlareBurstFloor
                + (1.0 - Tuning.Countermeasures.FlareBurstFloor) * burstFraction;
            return MathUtil.Clamp(geometry * altitudeFactor * thrustFactor * burstFactor, 0.0, 1.0);
        }

        // Radar seeker (Fox 2/3/0): the chaff cloud's centroid competition. The cloud's RCS
        // share of the total return (cloud + the target's own aspect-aware RCS) pulls the
        // seeker's centroid off the target; an active seeker's ECCM discriminates the cloud.
        var sigmaCloud = burstCount * Tuning.Countermeasures.ChaffCloudRcsPerStrip;
        var sigmaTarget = a.Model.RcsAt(Math.Acos(cosAspect)); // 0 = nose-on, π = astern (the missile's aspect)
        var cloudShare = sigmaCloud / (sigmaCloud + sigmaTarget);
        var seekerFactor = m.Type.IsFireAndForget ? Tuning.Countermeasures.ArhChaffDiscrimination : 1.0;
        return MathUtil.Clamp(geometry * cloudShare * seekerFactor, 0.0, 1.0);
    }

    /// <summary>
    /// The MAW's *estimated* position of an inbound missile (X10): a bearing + rough range
    /// measurement with sensor error, not the missile's true position. A real MAW is a
    /// passive receiver - it can tell you a missile is coming from roughly this direction at
    /// roughly this range, but not its exact location. The bearing error is a few degrees and
    /// the range error grows with range; the vertical is the least well-known.
    /// </summary>
    private Vec3 EstimateInboundMissile(BattleSimulation sim, Missile m, Aircraft a)
    {
        var toMissile = m.Pos - a.Pos;
        var dist = Math.Max(1.0, toMissile.Length);
        var bearing = Vec3.HeadingOf(toMissile) + (sim.Rng.NextDouble() * 2 - 1) * 0.06; // +/-~3.4°
        var range = Math.Max(0.0, dist + (sim.Rng.NextDouble() * 2 - 1) * (100 + dist * 0.05));
        var est = a.Pos + Vec3.FromHeading(bearing) * range;
        est = new Vec3(est.X, est.Y, a.Pos.Z + toMissile.Z + (sim.Rng.NextDouble() * 2 - 1) * (50 + dist * 0.05));
        return est;
    }

    /// <summary>
    /// The RWR's *estimated* position of a tracking ground emitter (X10): a bearing + rough
    /// range measurement with sensor error, not the site's true position. The emitter sits on
    /// the ground, so its elevation is taken from the site (the RWR's range is horizontal).
    /// </summary>
    private Vec3 EstimateGroundEmitter(BattleSimulation sim, GroundUnit site, Aircraft a)
    {
        var toSite = site.Position - a.Pos;
        var dist = Math.Max(1.0, toSite.Length);
        var bearing = Vec3.HeadingOf(toSite) + (sim.Rng.NextDouble() * 2 - 1) * 0.05; // +/-~2.9°
        var range = Math.Max(0.0, dist + (sim.Rng.NextDouble() * 2 - 1) * (100 + dist * 0.03));
        var est = a.Pos + Vec3.FromHeading(bearing) * range;
        return new Vec3(est.X, est.Y, site.Position.Z);
    }
}
