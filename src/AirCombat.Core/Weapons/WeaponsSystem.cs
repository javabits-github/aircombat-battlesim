using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// Handles live missiles (launch, guidance, countermeasures, proximity fuse) and gun
/// attacks. Data-driven: behaviour comes from <see cref="MissileType"/>.
/// </summary>
public sealed class WeaponsSystem
{
    private readonly BattleSimulation _sim;
    private readonly Lethality _lethality;
    private readonly ShotRecorder _shots;
    private readonly Guns _guns;
    private readonly Bombs _bombs;
    private readonly AntiRadiation _antiRadiation;
    private readonly MissileEmployment _missiles;
    private readonly MissileGuidance _guidance;

    /// <summary>The battle this system belongs to (the collaborators' shared reference).</summary>
    internal BattleSimulation Sim => _sim;
    internal ShotRecorder Shots => _shots;
    internal Lethality Lethality => _lethality;
    internal Bombs Bombs => _bombs;
    internal AntiRadiation AntiRadiation => _antiRadiation;

    /// <summary>Create the weapons system for a battle.</summary>
    public WeaponsSystem(BattleSimulation sim)
    {
        _sim = sim;
        _lethality = new Lethality(this);
        _shots = new ShotRecorder(this);
        _guns = new Guns(this);
        _bombs = new Bombs(this);
        _antiRadiation = new AntiRadiation(this);
        _missiles = new MissileEmployment(this);
        _guidance = new MissileGuidance(this);
    }

    /// <summary>
    /// Launch a missile if the target is in envelope and the weapon is available. Delegates
    /// to <see cref="MissileEmployment"/> (J1); the fire gate uses the sensor estimate so
    /// the decision and the gate agree and neither reads the true state.
    /// </summary>
    public bool TryLaunchMissile(Aircraft launcher, Contact targetContact, MissileType type, double launchPct = 1.0)
        => _missiles.TryLaunchMissile(launcher, targetContact, type, launchPct);

    /// <summary>
    /// Launch a missile without the fire gate (the scripted must-hit canary's forced shot).
    /// Delegates to <see cref="MissileEmployment"/> (J1).
    /// </summary>
    public bool LaunchMissile(Aircraft launcher, Aircraft target, MissileType type, bool? lofting = null)
        => _missiles.LaunchMissile(launcher, target, type, lofting);

    /// <summary>
    /// Launch a SAM from a ground site at a target, if in envelope and ammo remains.
    /// Delegates to <see cref="MissileEmployment"/> (J1); the gate and the initial aim use
    /// the fire-control radar's estimate (honest sensing).
    /// </summary>
    public bool TryLaunchSam(Ground.SamSite site, Contact targetContact)
        => _missiles.TryLaunchSam(site, targetContact);

    /// <summary>
    /// Launch an anti-ship missile at a ship (I2), if the launcher carries one and the
    /// ship is in envelope. Delegates to <see cref="MissileEmployment"/>; the gate and the
    /// aim use the sea-contact estimate (honest sensing), and the launch velocity is
    /// target-directed (the ARM/SAM convention - the AShM's seeker homes autonomously).
    /// </summary>
    public bool TryLaunchAntiShip(Aircraft launcher, Ship target, Contact targetContact, MissileType type, double launchPct = 1.0)
        => _missiles.TryLaunchAntiShip(launcher, target, targetContact, type, launchPct);

    /// <summary>
    /// Launch an area-defence SAM from a ship at a target, if in envelope and ammo remains
    /// (I2). Delegates to <see cref="MissileEmployment"/>; the gate and the initial aim use
    /// the ship's own fire-control radar estimate (honest sensing).
    /// </summary>
    public bool TryLaunchSamFromShip(Ship ship, Contact targetContact)
        => _missiles.TryLaunchSamFromShip(ship, targetContact);

    /// <summary>
    /// Launch an ARM at a ground emitter if the launcher carries one and the emitter is in
    /// envelope. Delegates to <see cref="AntiRadiation"/> (J1); the gate and the aim use the
    /// RWR's estimated emitter position (honest sensing).
    /// </summary>
    public bool TryLaunchArm(Aircraft launcher, int emitterId, Vec3 emitterEstimate, MissileType type)
        => _antiRadiation.TryLaunchArm(launcher, emitterId, emitterEstimate, type);

    /// <summary>
    /// Release a bomb at an enemy ground target if the launcher carries one. Delegates to
    /// <see cref="Bombs"/> (J1); the release decision (the CCIP-style gate) is the pilot's.
    /// </summary>
    public bool TryDropBomb(Aircraft launcher, int targetId, MissileType type)
        => _bombs.TryDropBomb(launcher, targetId, type);

    /// <summary>
    /// Display name of a missile's launcher (aircraft callsign, ground unit or ship name).
    /// I2: ship-launched SAMs carry <see cref="Missile.LauncherIsGround"/> (the ground
    /// guidance path) but their launcher is a ship - the ship lookup resolves it; the
    /// ground/air lookups are unchanged (ids are battle-wide unique, so a ship id never
    /// resolves as a ground unit and vice versa).
    /// </summary>
    public string LauncherName(Missile m) =>
        m.LauncherIsGround
            ? _sim.GetGroundUnit(m.LauncherId)?.Name ?? _sim.GetShip(m.LauncherId)?.Name ?? "ground"
            : _sim.GetAircraft(m.LauncherId)?.Callsign ?? "?";

    /// <summary>
    /// Gun attack: fire real projectile rounds if the target is in range and aspect.
    /// Delegates to <see cref="Guns"/> (J1); returns whether any rounds were fired this call.
    /// </summary>
    public bool FireGuns(Aircraft shooter, Contact targetContact, double dt)
        => _guns.FireGuns(shooter, targetContact, dt);

    /// <summary>
    /// Advance all live gun rounds and resolve their swept hits. Delegates to
    /// <see cref="Guns"/> (J1).
    /// </summary>
    public void StepBullets(double dt) => _guns.StepBullets(dt);

    /// <summary>
    /// Advance all live missiles and resolve hits, decoys and expiries. Delegates to
    /// <see cref="MissileGuidance"/> (J1).
    /// </summary>
    public void StepMissiles(double dt) => _guidance.StepMissiles(dt);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal DamageOutcome ApplyMissileHitOnAircraft(Aircraft target, double fuseDist, MissileType type, string sourceName)
        => _lethality.ApplyMissileHitOnAircraft(target, fuseDist, type, sourceName);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal bool ApplyMissileHitOnGround(GroundUnit target, double fuseDist, MissileType type, string sourceName)
        => _lethality.ApplyMissileHitOnGround(target, fuseDist, type, sourceName);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal bool ApplyMissileHitOnShip(Ship target, double fuseDist, MissileType type, string sourceName)
        => _lethality.ApplyMissileHitOnShip(target, fuseDist, type, sourceName);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal double TerminalPk(Missile m, Aircraft target, double missDistance)
        => _lethality.TerminalPk(m, target, missDistance);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal double TerminalPkStatic(Missile m, double missDistance)
        => _lethality.TerminalPkStatic(m, missDistance);

    /// <summary>Forwarder to <see cref="Lethality"/> (the J1 split keeps the surface here).</summary>
    internal static double IrRearHemisphereFactor(Aircraft target, Missile m)
        => Lethality.IrRearHemisphereFactor(target, m);
}
