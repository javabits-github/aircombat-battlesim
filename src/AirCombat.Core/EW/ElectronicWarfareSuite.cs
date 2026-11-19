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

    /// <summary>MAW: an inbound missile, if any (the true missile — used for its seeker type).</summary>
    public Missile? InboundMissile { get; private set; }

    /// <summary>
    /// MAW: the *estimated* position of the inbound missile (X10). A real MAW is a passive
    /// sensor: it measures a bearing + rough range to the missile, not its exact position.
    /// The pilot evades on this estimate (smoothed into a track), not on the missile's true
    /// position — so the evasion is honest and carries the MAW's bearing/range error.
    /// </summary>
    public Vec3? InboundMissileEstimate { get; private set; }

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
            GroundRwrEstimate = null;
            _mawTrack = null;
            _rwrTrack = null;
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
            _mawTrack ??= new Track(velocityGain: 0.3);
            _mawTrack.Update(EstimateInboundMissile(sim, inbound, a), sim.Time);
            InboundMissileEstimate = _mawTrack.Position;
        }
        else
        {
            _mawTrack = null;
            InboundMissileEstimate = null;
        }

        // Make sure the shared RWR tracking maps reflect the latest sensor pictures.
        // Built once per sensor generation (shared by every suite), so this is a cheap
        // check here and an O(1) lookup below instead of scanning every enemy's contact
        // list (D3). It also covers direct Update() calls (as in the unit tests), where
        // the tick's explicit build does not run.
        if (sim.RwrBuiltForGen != sim.SensorGen)
            sim.BuildRwrPictures();

        // RWR: are we present in any enemy's *own* radar picture? (The RWR hears the
        // enemy's radar emissions, not their data link — so it uses OwnContacts.)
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
                _rwrTrack ??= new Track(velocityGain: 0.3);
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

        // Jammer: transmit while there is a radar threat (tracked or missile inbound).
        Jamming = a.Model.JammerRange > 0 && (RwrAlert || GroundRwrAlert || InboundMissile != null);

        // Countermeasures: deploy when a missile is close.
        DeployCountermeasures(sim);
    }

    private void DeployCountermeasures(BattleSimulation sim)
    {
        var a = Aircraft;
        foreach (var m in sim.Missiles)
        {
            if (m.State == MissileState.Dead || m.Decoyed || m.TargetId != a.Id) continue;
            if ((m.Pos - a.Pos).Length > 1_000) continue;

            var isIr = m.Type.Kind == WeaponKind.IrMissile;
            var cm = isIr ? a.Loadout.Flares : a.Loadout.Chaff;
            if (cm <= 0) continue;

            if (isIr) a.Loadout.Flares--; else a.Loadout.Chaff--;
            if (sim.Rng.NextDouble() < 0.30 + 0.45 * a.Skill)
            {
                m.Decoyed = true;
                m.TargetId = null;
                sim.RaiseEvent(SimEventType.Decoy, $"{a.Callsign} decoys {m.Type.Name} with {(isIr ? "flares" : "chaff")}");
            }
        }
    }

    /// <summary>
    /// The MAW's *estimated* position of an inbound missile (X10): a bearing + rough range
    /// measurement with sensor error, not the missile's true position. A real MAW is a
    /// passive receiver — it can tell you a missile is coming from roughly this direction at
    /// roughly this range, but not its exact location. The bearing error is a few degrees and
    /// the range error grows with range; the vertical is the least well-known.
    /// </summary>
    private Vec3 EstimateInboundMissile(BattleSimulation sim, Missile m, Aircraft a)
    {
        var toMissile = m.Pos - a.Pos;
        var dist = Math.Max(1.0, toMissile.Length);
        var bearing = Vec3.HeadingOf(toMissile) + (sim.Rng.NextDouble() * 2 - 1) * 0.06; // ±~3.4°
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
        var bearing = Vec3.HeadingOf(toSite) + (sim.Rng.NextDouble() * 2 - 1) * 0.05; // ±~2.9°
        var range = Math.Max(0.0, dist + (sim.Rng.NextDouble() * 2 - 1) * (100 + dist * 0.03));
        var est = a.Pos + Vec3.FromHeading(bearing) * range;
        return new Vec3(est.X, est.Y, site.Position.Z);
    }
}
