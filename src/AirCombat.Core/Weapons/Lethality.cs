using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Weapons;

/// <summary>
/// The outcome of a damaging hit on an aircraft (the mission-kill accounting fix,
/// 2026-12-16): whether the hit destroyed the jet by <b>shoot-down</b> - a warhead inside
/// the lethal radius, or the structural channel taking Integrity to zero (a
/// `SimEventType.Kill` event) - or by <b>mission kill</b> - the location roll crossing a
/// mission-critical subsystem (pilot / flight controls), which destroys the jet but logs a
/// `SimEventType.Crash` event instead, per the I1 design ("a mission kill ... not credited
/// to the weapon's Pk as a shoot-down"). The shot recorders read this to record a
/// shoot-down as `ShotOutcome.Kill` and a mission kill (or a mere wound) as
/// `ShotOutcome.Hit`, so the kill-event stream and the kill shot records agree - the
/// `The_Outcome_Accounts_For_Every_Aircraft` invariant. Before this, a mission-kill hit was
/// recorded as a Kill shot while its event was a Crash, so the two counts diverged.
/// </summary>
internal enum DamageOutcome
{
    /// <summary>No destruction: the jet was wounded (it survived the hit) or was already dead.</summary>
    None,
    /// <summary>Destroyed by warhead or structural damage - a shoot-down; a Kill event fires.</summary>
    Shootdown,
    /// <summary>Destroyed by losing a mission-critical subsystem (pilot / flight controls) - a crash; a Crash event fires, not a shoot-down.</summary>
    MissionKill,
}

/// <summary>
/// Lethality and damage (J1): the terminal-Pk model (T2.2), the warhead consequence
/// (W3(b) - inside the lethal radius is a kill), and the attrition damage a hit applies.
/// Split out of <see cref="WeaponsSystem"/>, which keeps the public surface as forwarders.
/// </summary>
internal sealed class Lethality
{
    private readonly BattleSimulation _sim;

    internal Lethality(WeaponsSystem weapons) => _sim = weapons.Sim;

    internal DamageOutcome ApplyDamage(Aircraft target, double amount, string sourceName)
    {
        if (!target.Alive) return DamageOutcome.None;
        // I1 (subsystem damage): the hit rolls a <b>location</b> - the subsystem it
        // strikes takes the same damage the structural channel does, on its own scale.
        // Structure and function fail together; each on its own threshold (the airframe
        // at Integrity <= 0, a subsystem at its own <= 0, where the mission effect fires).
        var kind = RollLocation();
        var lost = target.Subsystems.Damage(kind, amount);
        if (lost && OnSubsystemLost(target, kind, sourceName))
            return DamageOutcome.MissionKill; // the loss ended the jet (controls / pilot) - a crash, not a shoot-down; no structural damage on a dead airframe
        target.Integrity -= amount;
        if (target.Integrity <= 0)
        {
            FlightModel.Destroy(target, sourceName);
            _sim.RaiseEvent(SimEventType.Kill, $"{target.Callsign} destroyed by {sourceName}");
            return DamageOutcome.Shootdown;
        }
        return DamageOutcome.None;
    }

    /// <summary>
    /// The location roll (I1): which subsystem a damaging hit strikes, drawn against
    /// <see cref="Tuning.Subsystems"/>'s weights (engine 0.30 / radar 0.20 / flight
    /// controls 0.25 / pilot 0.25 - the weights sum to 1.0). One <see cref="BattleSimulation.Rng"/>
    /// draw per damaging aircraft hit, taken inside the weapons step (the tick's last),
    /// so the sequence stays deterministic - like every other roll in the sim, the draw
    /// order is the contract.
    /// </summary>
    private AircraftSubsystem RollLocation()
    {
        var r = _sim.Rng.NextDouble();
        var engine = Tuning.Subsystems.EngineLocationWeight;
        if (r < engine) return AircraftSubsystem.Engine;
        r -= engine;
        var radar = Tuning.Subsystems.RadarLocationWeight;
        if (r < radar) return AircraftSubsystem.Radar;
        r -= radar;
        var controls = Tuning.Subsystems.FlightControlsLocationWeight;
        if (r < controls) return AircraftSubsystem.FlightControls;
        return AircraftSubsystem.Pilot; // the last weight absorbs any float residue
    }

    /// <summary>
    /// The mission effect of a subsystem loss (I1) - raised once, on the crossing
    /// (<see cref="AircraftSubsystems.Damage"/> reports it), and it names the subsystem
    /// in the log (the acceptance criterion). Engine: the jet glides - the pilot's
    /// engine-loss response (glide-home vs eject) plays out on its next tick. Radar:
    /// the radar goes dark now (the pilot's discipline keeps it dark) - radar-guided
    /// shots are refused from here on and a SARH missile in flight loses its
    /// illumination (<c>MissileGuidance</c> reads <see cref="Aircraft.RadarOn"/>).
    /// Flight controls / pilot: unrecoverable - the sim has no spin dynamics and an
    /// unconscious pilot is already out of control, so the loss <b>is</b> the crash:
    /// the jet is destroyed here and the loss is logged as a crash naming the cause
    /// (a mission kill - measurable in the log, not credited to the weapon's Pk as a
    /// shoot-down; the shot record still counts the hit that caused it).
    /// </summary>
    /// <returns>True if the loss destroyed the aircraft (controls / pilot).</returns>
    private bool OnSubsystemLost(Aircraft target, AircraftSubsystem kind, string sourceName)
    {
        switch (kind)
        {
            case AircraftSubsystem.Engine:
                _sim.RaiseEvent(SimEventType.Damage, $"{target.Callsign} lost engine power");
                return false; // the jet glides; the pilot decides glide-home vs eject
            case AircraftSubsystem.Radar:
                _sim.RaiseEvent(SimEventType.Damage, $"{target.Callsign} lost its radar");
                target.RadarOn = false; // dark now, not next tick - the illumination coupling is immediate
                return false;
            case AircraftSubsystem.FlightControls:
                _sim.RaiseEvent(SimEventType.Damage, $"{target.Callsign} lost its flight controls");
                FlightModel.Destroy(target, sourceName);
                _sim.RaiseEvent(SimEventType.Crash, $"{target.Callsign} lost control and crashed");
                return true;
            case AircraftSubsystem.Pilot:
                _sim.RaiseEvent(SimEventType.Damage, $"{target.Callsign}'s pilot was killed");
                FlightModel.Destroy(target, sourceName);
                _sim.RaiseEvent(SimEventType.Crash, $"{target.Callsign} crashed — the pilot was killed");
                return true;
            default:
                return false; // unreachable (the enum has exactly these four)
        }
    }

    internal void ApplyDamageToGround(GroundUnit target, double amount, string sourceName)
    {
        if (!target.Alive) return;
        target.Integrity -= amount;
        if (target.Integrity <= 0)
            DestroyGroundUnit(target, sourceName);
    }

    /// <summary>
    /// Apply attrition damage to a ship (I2): the structural channel only - a ship has
    /// no subsystem split (one hull, one damage state). The wound semantics match the
    /// ground unit's (0.5-0.9 of integrity per hit); crossing zero sinks the ship (the
    /// <see cref="SinkShip"/> path raises the Sunk event).
    /// </summary>
    internal void ApplyDamageToShip(Ship target, double amount, string sourceName)
    {
        if (!target.Alive) return;
        target.Integrity -= amount;
        if (target.Integrity <= 0)
            SinkShip(target, sourceName);
    }

    /// <summary>
    /// Sink a ship (I2): the hull is gone - integrity pinned at 0, radars dark, the
    /// area-defence magazine spent, and the <see cref="SimEventType.Sunk"/> event raised
    /// naming the ship and its killer (the acceptance criterion: the event log names the
    /// loss). Shared by the attrition path (<see cref="ApplyDamageToShip"/>) and the
    /// warhead path (<see cref="ApplyMissileHitOnShip"/>). The wreck stays in
    /// <see cref="BattleSimulation.Ships"/> (the battle's record of what was fielded);
    /// <see cref="Ship.Alive"/> is false, so every consumer (the sensors, the renderers,
    /// the fingerprint) drops it from the living picture.
    /// </summary>
    internal void SinkShip(Ship target, string sourceName)
    {
        target.Integrity = 0.0;
        target.RadarState = RadarState.Off; // a sunk ship's radar is dark
        _sim.RaiseEvent(SimEventType.Sunk, $"{target.Name} sunk by {sourceName}");
    }

    /// <summary>
    /// Destroy a ground unit: the emitter goes dark and the kill is raised. Shared by
    /// the attrition path (<see cref="ApplyDamageToGround"/>) and the warhead path
    /// (<see cref="ApplyMissileHitOnGround"/>).
    /// </summary>
    internal void DestroyGroundUnit(GroundUnit target, string sourceName)
    {
        target.Alive = false;
        target.Integrity = 0.0;
        target.RadarState = RadarState.Off; // a destroyed emitter goes dark
        _sim.RaiseEvent(SimEventType.Kill, $"{target.Name} destroyed by {sourceName}");
    }

    /// <summary>
    /// W3(b): the consequence of a successful missile fuze roll against an aircraft. A
    /// warhead that detonates **inside its lethal radius** is a kill, not a wound: the
    /// fragmentation energy density at that range is catastrophic for an airframe (the
    /// geometry term in <see cref="TerminalPk"/> already treats the lethal radius as
    /// "the Pk halves here" - inside it, a successful roll destroys the target; the
    /// probability of the roll itself is unchanged). Outside the lethal radius the old
    /// wound semantics apply (0.5-0.9 integrity damage - a hit that survives wounds and
    /// degrades the jet per the T4.3(c) attrition model; a wounded target can still be
    /// finished off). Before W3(b) every successful roll was a wound, so a single
    /// missile hit could never kill a pristine jet - kills came only from second hits,
    /// which the external Pk anchors (and the physics) do not support.
    /// </summary>
    /// <returns>The <see cref="DamageOutcome"/>: a warhead inside the lethal radius is a
    /// <see cref="DamageOutcome.Shootdown"/>; outside it the wound path runs and returns
    /// whatever <see cref="ApplyDamage"/> produced - a structural kill is a Shootdown, a
    /// pilot / flight-controls loss is a <see cref="DamageOutcome.MissionKill"/> (a crash,
    /// recorded as a hit not a shoot-down), or None for a wound the jet survives.</returns>
    internal DamageOutcome ApplyMissileHitOnAircraft(Aircraft target, double fuseDist, MissileType type, string sourceName)
    {
        if (!target.Alive) return DamageOutcome.None;
        if (fuseDist <= type.EffectiveLethalRadius)
        {
            FlightModel.Destroy(target, sourceName);
            _sim.RaiseEvent(SimEventType.Kill, $"{target.Callsign} destroyed by {sourceName}");
            return DamageOutcome.Shootdown;
        }
        return ApplyDamage(target, 0.5 + _sim.Rng.NextDouble() * 0.4, sourceName);
    }

    /// <summary>
    /// W3(b): the missile fuze consequence against a ground unit - the same lethal-radius
    /// kill semantics as <see cref="ApplyMissileHitOnAircraft"/> (a SAM site hit inside
    /// the warhead's lethal radius is destroyed; outside it, the wound semantics apply).
    /// </summary>
    /// <returns>True if the unit was destroyed by this hit.</returns>
    internal bool ApplyMissileHitOnGround(GroundUnit target, double fuseDist, MissileType type, string sourceName)
    {
        if (!target.Alive) return false;
        if (fuseDist <= type.EffectiveLethalRadius)
        {
            DestroyGroundUnit(target, sourceName);
            return true;
        }
        ApplyDamageToGround(target, 0.5 + _sim.Rng.NextDouble() * 0.4, sourceName);
        return !target.Alive;
    }

    /// <summary>
    /// W3(b)/I2: the missile fuze consequence against a ship - the same lethal-radius
    /// semantics as the ground unit, with the anti-ship effect the warhead class implies:
    /// a hit <b>inside</b> the warhead's lethal radius sinks the ship outright (the
    /// fragmentation/blast energy against a hull at contact range is catastrophic - the
    /// anti-ship warhead's whole purpose), and outside it the wound semantics apply
    /// (0.5-0.9 integrity - a ship that survives the first hit is wounded and can be
    /// finished off, the same honest two-hit economics as a ground unit).
    /// </summary>
    /// <returns>True if the ship was sunk by this hit.</returns>
    internal bool ApplyMissileHitOnShip(Ship target, double fuseDist, MissileType type, string sourceName)
    {
        if (!target.Alive) return false;
        if (fuseDist <= type.EffectiveLethalRadius)
        {
            SinkShip(target, sourceName);
            return true;
        }
        ApplyDamageToShip(target, 0.5 + _sim.Rng.NextDouble() * 0.4, sourceName);
        return !target.Alive;
    }


    /// <summary>
    /// The terminal hit probability (T2.2, F3): a function of the <b>miss distance</b>, the
    /// warhead's lethal radius <i>and class</i>, and the target's defensive effort - not a
    /// flat coin flip. The geometry term is <c>L^n/(L^n + d^n)</c> (1.0 at a 0 m miss, 0.5 at
    /// one lethal radius, and - for the fragmentation class - a cubic collapse beyond it; see
    /// <see cref="GeometryTerm"/> and <see cref="Tuning.Warhead"/>) - monotonic in the miss
    /// distance - scaled by the type's base Pk (the max Pk at a 0 m miss, encoding warhead
    /// power x target fragility) and the weather. For IR, a rear-aspect (tail-chase) shot is a
    /// good kill and gets a boost.
    ///
    /// <para>T2.2(c): the target's defensive effort acts through its <b>peak load factor</b>
    /// since launch (<see cref="Missile.TargetG"/>): <c>exp(-0.14 * max(0, g - 2))</c> -
    /// 1.0 at &lt;= 2 g (a gentle turn is not a defensive maneuver), 0.57 at 6 g, 0.38 at 9 g.
    /// This is the demoted <c>EvasionFactor</c> (deleted in T2.2(a), which had returned 1.0
    /// for every radar missile): a hard-maneuvering target is a harder kill even when the
    /// miss distance barely widens, because the seeker's CA track follows a smooth turn
    /// well. The peak (not the instantaneous g at the fuze) is used because a pilot's
    /// defensive burst usually ends before the intercept. Monotonic in both the miss
    /// distance and the target g, as the roadmap requires.</para>
    /// </summary>
    internal double TerminalPk(Missile m, Aircraft target, double missDistance)
    {
        var geometry = GeometryTerm(m.Type.EffectiveLethalRadius, missDistance, m.Type.WarheadClass);
        var gFactor = Math.Exp(-0.14 * Math.Max(0.0, m.TargetG - 2.0));
        var pk = m.Type.Pk * geometry * gFactor * _sim.WeatherAt(m.Pos).MissileFactor;
        if (!m.Type.IsRadarGuided)
            pk *= IrRearHemisphereFactor(target, m);
        return MathUtil.Clamp(pk, 0.0, 1.0);
    }

    /// <summary>
    /// The terminal hit probability against a (non-maneuvering) ground target (T3.2(c):
    /// an ARM hitting a SAM site). The same class-aware geometry x base-Pk x weather model as
    /// <see cref="TerminalPk"/>, without the defensive-g term (a SAM site does not pull G -
    /// <c>TargetG</c> stays 1.0, so the factor would be a no-op anyway) and without the IR
    /// rear-hemisphere boost (the ARM is radar-guided; aspect does not matter to its seeker).
    /// </summary>
    internal double TerminalPkStatic(Missile m, double missDistance)
    {
        var geometry = GeometryTerm(m.Type.EffectiveLethalRadius, missDistance, m.Type.WarheadClass);
        var gFactor = Math.Exp(-0.14 * Math.Max(0.0, m.TargetG - 2.0));
        return MathUtil.Clamp(m.Type.Pk * geometry * gFactor * _sim.WeatherAt(m.Pos).MissileFactor, 0.0, 1.0);
    }

    /// <summary>
    /// The warhead's miss-distance geometry term (T2.2, F3): <c>L^n/(L^n + d^n)</c>, which
    /// keeps the lethal radius <c>L</c> the half-Pk distance for every class, with the
    /// exponent <c>n</c> set by the <see cref="WarheadClass"/> (see <see cref="Tuning.Warhead"/>).
    /// The fragmentation class uses the cubic tail - a finite frag cloud whose effective density
    /// collapses beyond <c>L</c> faster than inverse-square. The continuous-rod and blast classes
    /// keep the historical inverse-square term, computed as the original <c>L^2/(L^2+d^2)</c> product
    /// (not <c>Math.Pow</c>) so their Pk - and the closed AIM-120D anchor and the SEAD leg - are
    /// <b>bit-identical</b> to pre-F3: F3 changes the fragmentation falloff only, leaving the
    /// classes whose lethality range the lethal radius already carries untouched.
    /// </summary>
    private static double GeometryTerm(double lethal, double missDistance, WarheadClass warheadClass)
    {
        var n = WarheadExponent(warheadClass);
        if (n == 2.0)
        {
            var l2 = lethal * lethal;
            return l2 / (l2 + missDistance * missDistance);
        }
        var ln = Math.Pow(lethal, n);
        return ln / (ln + Math.Pow(missDistance, n));
    }

    /// <summary>The geometry-term exponent for a warhead class (F3 - <see cref="Tuning.Warhead"/>).</summary>
    private static double WarheadExponent(WarheadClass warheadClass) => warheadClass switch
    {
        WarheadClass.Fragmentation => Tuning.Warhead.FragmentationExponent,
        WarheadClass.ContinuousRod => Tuning.Warhead.ContinuousRodExponent,
        WarheadClass.Blast => Tuning.Warhead.BlastExponent,
        // Unreachable (the enum has exactly these three, and the loader emits only named
        // classes); an unnamed value defaults to the documented default class (fragmentation),
        // matching MissileType.WarheadClass's and ParseWarheadClass's own default. The
        // exhaustiveness arm an enum switch expression must carry (cf. BattleArea.SizeForEra).
        _ => Tuning.Warhead.FragmentationExponent,
    };

    /// <summary>
    /// The IR rear-hemisphere factor (T2.2): an IR missile approaching from behind the target
    /// (a tail chase) has a clear view of the target's high-IR-signature tail/engines, so it
    /// is a good kill. The factor boosts the Pk when the missile is in the target's rear
    /// hemisphere (the angle between the target's heading and the direction to the missile is
    /// &gt; 90°). Radar missiles are aspect-insensitive (their seeker sees the whole target),
    /// so they get no such factor.
    /// </summary>
    internal static double IrRearHemisphereFactor(Aircraft target, Missile m)
    {
        var toMissile = m.Pos - target.Pos;
        if (toMissile.Length < 1e-6) return 1.0;
        var cosA = MathUtil.Clamp(Vec3.Dot(Vec3.FromHeading(target.Heading), toMissile.Normalized), -1, 1);
        return cosA < 0 ? 1.25 : 1.0;
    }}
