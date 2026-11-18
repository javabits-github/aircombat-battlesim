using AirCombat.Core.Air;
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
    public required Aircraft Aircraft { get; init; }

    /// <summary>RWR: we are currently being tracked by an enemy *air* radar.</summary>
    public bool RwrAlert { get; private set; }

    /// <summary>The id of the aircraft whose radar is tracking us (if any).</summary>
    public int? RwrTrackerId { get; private set; }

    /// <summary>RWR: we are currently being tracked by an enemy *ground* radar.</summary>
    public bool GroundRwrAlert { get; private set; }

    /// <summary>The id of the ground unit whose radar is tracking us (if any).</summary>
    public int? GroundRwrTrackerId { get; private set; }

    /// <summary>MAW: an inbound missile, if any.</summary>
    public Missile? InboundMissile { get; private set; }

    /// <summary>Whether the jammer is currently transmitting.</summary>
    public bool Jamming { get; private set; }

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
            Jamming = false;
            return;
        }

        // MAW: any live, non-decoyed missile inbound on us.
        InboundMissile = sim.IncomingMissileOn(a.Id);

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
}
