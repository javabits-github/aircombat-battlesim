using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.AI;

/// <summary>
/// The pilot's weapon-employment layer (B2: split out of <see cref="Pilot"/>, the
/// <see cref="PilotRadio"/> pattern). <i>How</i> the pilot employs its weapons: the launch
/// envelope (the no-escape zone, the aspect / track-quality / sensor-range gates, the
/// data-link fire-control coordination), the missile choice, the launch cooldown and the
/// post-launch crank window (T2.1c), and the SEAD side action (T3.2(c) — ARM launches at
/// ground emitters).
///
/// <para>The pilot owns one of these. It reads the pilot's live <see cref="Pilot.Aircraft"/>,
/// <see cref="Pilot.LaunchRangePct"/>, <see cref="Pilot.SensorRangePct"/>, and
/// <see cref="Pilot.IsUnconscious"/>, and owns the weapon-employment state: the launch
/// cooldown, the post-launch crank, the per-emitter SEAD cooldown, and the current weather
/// inputs to the envelope estimate. The <i>tactics</i> stay in the pilot — the Attack
/// state's DoAttack asks this layer for the shot (<see cref="TryLaunchMissile"/>) and flies
/// the post-launch spread itself (the radio call is the pilot's too); the envelope is also
/// the same predicate the state machine reads to decide whether a target is worth attacking
/// (<see cref="InWeaponEnvelope"/>).</para>
///
/// <para>No RNG is used in this layer (the shot's Pk rolls live in the weapons system), so
/// it never shifts the sim's RNG sequence (the battle dynamics stay deterministic).</para>
/// </summary>
internal sealed class PilotWeaponEmployment
{
    private readonly Pilot _pilot;

    public PilotWeaponEmployment(Pilot pilot) => _pilot = pilot;

    // Launch cooldown (seconds): after firing a missile the pilot cannot fire again until it
    // expires (skill-scaled 0.5–2.0 s, set in TryLaunchMissile). This is a weapon-employment
    // limit, not the decision reaction gate — the two are deliberately separate.
    private double _launchCooldown;
    // Post-launch afterburner (seconds): after firing, the pilot cranks (afterburner) for a
    // short window to gain the speed/energy to out-run a counter-attack (T2.1c). Set on a
    // successful launch; decremented each tick (TickCooldowns) so it expires regardless of
    // state. Applied by the pilot's DoAttack (crank after the intercept navigation) while
    // the pilot still has the fuel for it (PostLaunchCrankArmed).
    private double _postLaunchCrank;
    // How long the post-launch afterburner runs (seconds). A fighter cranks for a few
    // seconds after a launch to build the energy to escape a counter-attack; 15 s is a
    // generous window that covers the post-launch spread + the first counter-attack.
    private const double PostLaunchCrankDuration = 15.0;
    // SEAD (T3.2(c)): per-emitter ARM launch cooldown. After the pilot launches an ARM at a
    // ground emitter, it does not re-launch at that same emitter until this expires (enough
    // time for the ARM to reach it and hit or miss). Keyed by emitter id; pure bookkeeping
    // (no RNG), so the battle stays deterministic.
    private readonly Dictionary<int, double> _seadCooldown = new();
    // How long (s) the pilot waits before re-launching an ARM at the same emitter.
    private const double SeadCooldown = 20.0;
    // The current weather sensor factor (updated each tick from the sim's weather). The
    // pilot's own radar range is Model.RadarRange * this; it is the reference for the
    // sensor-range launch gate (honest sensing: the pilot knows its own radar, not the
    // target's RCS or jamming state). Defaults to 1.0 (clear) so a gate check that runs
    // before the first tick (e.g. during order processing in Build) is still sound.
    private double _sensorFactor = 1.0;
    // The current weather (updated each tick from the sim). The launch envelope (T2.1b)
    // needs the sea-level density (hence the drag, hence the energy-limited range), so the
    // pilot keeps a reference to the sim's weather for the range estimate. Defaults to
    // clear so a gate check that runs before the first tick (e.g. during order processing
    // in Build) is still sound.
    private Weather _weather = Weather.Clear();

    // --- the per-tick steps the pilot calls -------------------------------------------

    /// <summary>
    /// Decrement the launch cooldown and the post-launch crank window. Called at the top of
    /// the pilot's UpdateBody so both expire regardless of state.
    /// </summary>
    internal void TickCooldowns(double dt)
    {
        if (_launchCooldown > 0) _launchCooldown -= dt;
        if (_postLaunchCrank > 0) _postLaunchCrank -= dt; // expires regardless of state
    }

    /// <summary>
    /// Update the weather inputs to the envelope estimate — called each tick from the
    /// pilot's UpdateBody with the field at the jet's own position: the sensor factor keeps
    /// the sensor-range gate current, the weather keeps the launch-envelope range estimate
    /// current (T2.1b).
    /// </summary>
    internal void SetWeather(Weather w)
    {
        _sensorFactor = w.SensorFactor; // keep the sensor-range gate current
        _weather = w; // keep the launch-envelope range estimate current (T2.1b)
    }

    /// <summary>
    /// Whether the post-launch crank window (T2.1c) is still open. The pilot's DoAttack
    /// reads it (with its own fuel-reserve gate) to decide whether to keep the afterburner
    /// on after a close-in launch.
    /// </summary>
    internal bool PostLaunchCrankArmed => _postLaunchCrank > 0;

    /// <summary>
    /// Fire a missile at <paramref name="contact"/> if one is in envelope and the launch
    /// cooldown has expired. Returns the launched missile type, or null if no shot went
    /// out. On a successful launch the skill-scaled launch cooldown (0.5–2.0 s) and the
    /// post-launch crank window are set here. The weapons aim on the sensor contact
    /// (estimated position/velocity), not truth. The post-launch spread maneuver and the
    /// radio call are tactics/pilot decisions — the caller flies them.
    /// </summary>
    internal MissileType? TryLaunchMissile(BattleSimulation sim, Contact contact, double dist)
    {
        var a = _pilot.Aircraft;
        var type = ChooseWeapon(contact, dist);
        if (type == null || _launchCooldown > 0) return null;
        if (!sim.Weapons.TryLaunchMissile(a, contact, type, _pilot.LaunchRangePct)) return null;
        _launchCooldown = Math.Max(0.5, 2.0 - a.Skill * 1.5);
        _postLaunchCrank = PostLaunchCrankDuration; // crank to out-run the counter-attack
        return type;
    }

    /// <summary>
    /// SEAD (T3.2(c)): if the aircraft's own radar detects an enemy ground emitter (a radiating
    /// SAM site or radar) inside the ARM's launch envelope and we carry an ARM, launch one at
    /// it — subject to a per-emitter cooldown so we do not spam. The ARM is fire-and-forget:
    /// its seeker homes on the emitter's own radiation (and re-selects the best emitter each
    /// tick), so this is a <i>side action</i> that does not interrupt the pilot's air task (it
    /// keeps its current state and target). The fire gate uses the <i>detected</i> emitter
    /// position (honest sensing: the pilot acts on its radar picture, never on truth).
    ///
    /// The picture is <see cref="Aircraft.GroundContacts"/> — ground emitters the radar
    /// detects — rather than the RWR: this works even while the aircraft is jamming (its
    /// jamming blinds the GROUND radar to it, not the other way round), so a SEAD platform
    /// finds the threat it is there to suppress. Among in-envelope emitters it prefers a SAM
    /// site (the high-value target) over a radar, then the nearest. An unconscious pilot
    /// (G-LOC) does not launch offensive weapons.
    /// </summary>
    internal void TrySead(BattleSimulation sim)
    {
        if (_pilot.IsUnconscious) return;
        var a = _pilot.Aircraft;
        var type = a.Loadout.GetAntiRadiation();
        if (type is null) return; // no ARM carried — not a SEAD platform

        Contact? best = null;
        var bestScore = double.MaxValue;
        foreach (var c in a.GroundContacts)
        {
            var g = sim.GetGroundUnit(c.TargetId);
            if (g is not { Alive: true } || g.Faction == a.Faction) continue;
            var dist = (c.EstimatedPosition - a.Pos).Length;
            if (dist < 100 || dist > type.LaunchRange) continue; // outside the launch envelope
            var aspect = Math.Abs(MathUtil.WrapAngle(Vec3.HeadingOf(c.EstimatedPosition - a.Pos) - a.Heading));
            if (aspect > type.MaxAspect) continue;
            var score = (g is SamSite ? 0.0 : 1e6) + dist; // SAM priority, then nearest
            if (score < bestScore) { best = c; bestScore = score; }
        }
        if (best is null) return;

        var emitterId = best.TargetId;
        if (_seadCooldown.TryGetValue(emitterId, out var until) && sim.Time < until)
            return; // still cooling down on this emitter
        if (sim.Weapons.TryLaunchArm(a, emitterId, best.EstimatedPosition, type))
            _seadCooldown[emitterId] = sim.Time + SeadCooldown;
    }

    // --- the launch envelope (the weapon-employment gate) -----------------------------

    /// <summary>Whether a contact is inside any weapon envelope (using the sensor estimate).</summary>
    internal bool InWeaponEnvelope(Contact c)
    {
        var a = _pilot.Aircraft;
        var dist = (c.EstimatedPosition - a.Pos).Length;
        var aspect = AspectToContact(c);
        // Anti-radiation missiles are SEAD (ground) weapons, not air-to-air: they do not
        // put an aircraft target "in weapon envelope" for the air fight (see ChooseWeapon).
        return a.Loadout.Missiles.Any(ml => !ml.Type.IsAntiRadiation && InEnvelope(ml.Type, c, dist, aspect))
            || (a.Loadout.GunAmmo > 0 && dist < 1_500 && aspect < 0.55);
    }

    /// <summary>
    /// Whether a contact is inside the envelope of a specific missile (using the sensor
    /// estimate): the pilot must carry it, the contact must be within its launch range and
    /// aspect, and — for a missile that must close on a moving target — within its
    /// <b>no-escape zone</b>. Data-driven via the missile's own <see cref="MissileType"/>.
    /// </summary>
    private bool InEnvelope(MissileType type, Contact c, double dist, double aspect)
    {
        if (_pilot.Aircraft.Loadout.Count(type) <= 0) return false;
        // T4.3(c): a wounded jet's launch systems are dead — the gate (TryLaunchMissile)
        // refuses the shot, so the pilot does not plan it either (decision/gate agreement).
        if (!_pilot.Aircraft.MissilesServiceable) return false;
        if (aspect > type.MaxAspect) return false;
        // T4.3(b): IR launch doctrine — keep the pilot's envelope decision in step with the
        // fire gate. An IR shot beyond the aspect-scaled seeker lock range is not planned
        // (the gate would refuse it anyway): the seeker could not acquire a target whose hot
        // side is turned away at that range. Same geometry as the gate — the signature aspect
        // from the contact's estimated position/velocity, the lock range scaled by the IR
        // signature factor and the weather.
        if (!type.IsRadarGuided)
        {
            var tv = c.EstimatedVelocity;
            var sigAspect = tv.Length < 1.0 ? Math.PI / 2
                : IrPhysics.SignatureAspect(_pilot.Aircraft.Pos, c.EstimatedPosition, Vec3.HeadingOf(tv));
            if (dist > IrPhysics.SeekerLockRange(type.LockRange, sigAspect, _weather.MissileFactor))
                return false;
        }
        // Track-quality gate: a coasted (predicted) or low-quality track is not
        // launch-worthy — firing on a stale or jammed track wastes the missile. Shot
        // discipline scales with skill (T3.1c): a poor pilot fires on a marginal track,
        // a top-skill pilot holds fire until it is good. W2.1b: the fire-and-forget
        // exemption — an ARH homes on its own seeker after launch, so a fresh
        // (non-coasted) radar fix cues it even when jamming has degraded the track's
        // quality below the bar; a SARH keeps the full bar. The gate
        // (WeaponsSystem.TryLaunchMissile) mirrors the same predicate and flag.
        if (!c.IsLaunchWorthy(Contact.MinQualityForSkill(_pilot.Aircraft.Skill), type.IsFireAndForget))
        {
            // Emission-control relaxation (T2.4b): a stealth airframe flying silent
            // (radar off) may hold only a passive (IRST) picture of its target, and a
            // passive picture is never launch-worthy — so without this the pilot could
            // never enter Attack on a BVR target at all (a deadlock: silent ⇒ no radar
            // fix ⇒ never launch-worthy ⇒ never Attack ⇒ never turns the radar on). A
            // *fresh* (non-coasted) contact that is geometrically in envelope therefore
            // counts for the Attack *decision* on a stealth airframe. The actual launch
            // stays strict: <c>WeaponsSystem.TryLaunchMissile</c> re-applies the full
            // quality gate, so the pilot enters Attack, turns the radar on, and fires on
            // the live fix that appears the next tick — silent until launch. Coasted
            // contacts never qualify (a pure prediction is not even a passive fix), and
            // non-stealth airframes are unchanged.
            if (!(_pilot.Aircraft.Model.Stealth && !c.IsCoasted))
                return false;
        }
        // Sensor-range gate for radar-guided missiles: a contact at the edge of the
        // sensor picture is easy to lose (a maneuvering target can leave the whole
        // faction's sensor coverage, and the coast window is short), so a conservative
        // pilot (SensorRangePct < 1) waits until the contact is within that fraction of
        // the pilot's own (weather-adjusted) radar range before firing a radar-guided
        // missile. Honest sensing: the pilot knows its own radar range, not the target's
        // RCS or jamming state. At the default 1.0 the gate is a no-op.
        if (type.IsRadarGuided && _pilot.SensorRangePct < 1.0)
        {
            // T4.3(c): the pilot's own sensor-range model carries the damage factor too —
            // a wounded jet's radar sees less, so it holds fire until the contact is
            // inside the *degraded* picture (the same factor the sensors use).
            var sensorRange = _pilot.Aircraft.Model.RadarRange * _sensorFactor * _pilot.Aircraft.EffectiveSensorFactor * _pilot.SensorRangePct;
            if (dist >= sensorRange) return false;
        }
        // Data-link fire-control coordination: a long-range (radar-guided) shot is held
        // while the target already has a live long-range missile on it, so the squadron
        // doesn't pile redundant missiles onto a plane that is already engaged (the
        // "networked fire control" effect). The picture is the faction-wide
        // AlliedEngagedTargets: with a data link that is every ally's live long-range
        // shots (so a mate's engagement blocks us), and without one it is our own shots
        // (so we still don't double-tap a target we already have a missile on). Short-range
        // IR is unaffected (a different weapon, close in). The engagement clears the moment
        // the missile resolves (hit, miss, or expired), so a failed shot frees the target
        // for re-engagement.
        if (type.IsRadarGuided && _pilot.Aircraft.AlliedEngagedTargets.Contains(c.TargetId))
            return false;
        // Cheap hard-cap pre-check: the usable range is ≤ LaunchRange, so a contact beyond
        // it is out of envelope regardless of the no-escape range — skip the (expensive)
        // energy integration for it (the gate runs for every missile × contact every tick).
        if (dist >= type.LaunchRange) return false;
        // The no-escape zone: the range within which the missile can intercept a
        // maneuvering target before it runs out of energy. Beyond it the missile expires
        // short, so the launch is a waste of a missile. The pilot only launches inside it,
        // using the target's estimated position/velocity (honest sensing).
        var targetVel = c.EstimatedVelocity;
        // T2.1(b): the no-escape range from the energy model, not the scalar MaxRange.
        // T2.1(c): the target's escape is delayed by its evade reflex (T1.4).
        // T4.1b: a full two-body model — the target flies straight during the reflex, then
        // breaks to the beam and descends (or dives if it cannot out-turn the missile), and
        // the missile flies the same Steer + energy model it will fly live, so the gate and
        // the fly-out agree. T4.1a: the launch velocity is the live missile's initial state
        // (BuildAndLaunch): an energy-model missile inherits the launcher's airspeed along
        // its nose plus the climb rate — a faster launch has more energy and a longer
        // no-escape range; a higher target (the missile must climb) shortens it.
        var inheritedSpeed = MissileKinematics.HasEnergyModel(type) ? _pilot.Aircraft.Speed : type.Speed;
        var launchVel = Vec3.FromHeading(_pilot.Aircraft.Heading) * inheritedSpeed + new Vec3(0, 0, _pilot.Aircraft.ClimbRate);
        var noEscape = MissileKinematics.NoEscapeRange(type, _pilot.Aircraft.Pos, launchVel, c.EstimatedPosition, targetVel, MissileKinematics.EvadeReactionTime, _weather);
        // The pilot's launch aggressiveness scales the usable range: a conservative pilot
        // (LaunchRangePct < 1) waits until the target is closer than the full envelope
        // before firing, trading reach for a better shot. The usable range is the lesser of
        // the design launch range and the physical no-escape range (a fleeing target
        // shrinks it regardless of aggressiveness).
        var maxLaunch = Math.Min(type.LaunchRange, Math.Max(0.0, noEscape)) * _pilot.LaunchRangePct;
        return dist < maxLaunch;
    }

    /// <summary>
    /// Pick the best available missile for a contact, or null. Prefers the longest-range
    /// weapon in envelope (beyond-visual-range ARH first), then medium (SARH), then short (IR)
    /// — the loadout's carried missiles sorted by launch range, first one in envelope.
    /// </summary>
    private MissileType? ChooseWeapon(Contact c, double dist)
    {
        var aspect = AspectToContact(c);
        // Anti-radiation missiles (ARMs) are SEAD weapons: they home on a ground emitter's
        // own radiation, not an aircraft's RCS, so they are never a candidate for the
        // air-to-air shot. The pilot fires them at ground emitters via TrySead (T3.2(c)),
        // not here — an ARM aimed at a manoeuvring aircraft would have no radiation to home
        // on (a non-jamming bandit is silent) and would coast uselessly.
        return _pilot.Aircraft.Loadout.Missiles
            .Where(ml => !ml.Type.IsAntiRadiation && InEnvelope(ml.Type, c, dist, aspect))
            .OrderByDescending(ml => ml.Type.LaunchRange)
            .Select(ml => ml.Type)
            .FirstOrDefault();
    }

    private double AspectToContact(Contact c)
    {
        var a = _pilot.Aircraft;
        var toContact = Vec3.HeadingOf(c.EstimatedPosition - a.Pos);
        return Math.Abs(MathUtil.WrapAngle(toContact - a.Heading));
    }
}