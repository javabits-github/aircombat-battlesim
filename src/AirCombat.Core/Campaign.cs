using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>
/// One persistent aircraft record in a campaign (K3): an airframe's state as it stood at
/// the end of the last mission it flew. The model is <b>hard attrition</b> — everything
/// carries as-is: fuel, guns, remaining missiles, flares/chaff, structural and subsystem
/// damage, and the pilot's skill. An airframe destroyed (<c>Alive</c> false) is lost for
/// good; an aircraft that landed (still <c>Alive</c> — the flight model's own "made it
/// home, not a loss") returns exactly as it landed, fuel and stores and wounds included.
/// </summary>
public sealed class CampaignAircraft
{
    /// <summary>The radio callsign (identity survives the campaign — "Viper 3" is the same jet).</summary>
    public required string Callsign { get; init; }

    /// <summary>The airframe (bound against the roster at resolve time; read off the live aircraft at capture).</summary>
    public required AircraftModel Model { get; init; }

    /// <summary>Fuel remaining (kg) — the burn persists across missions.</summary>
    public double Fuel { get; set; }

    /// <summary>Gun rounds remaining.</summary>
    public int GunAmmo { get; set; }

    /// <summary>Flares remaining.</summary>
    public int Flares { get; set; }

    /// <summary>Chaff rounds remaining.</summary>
    public int Chaff { get; set; }

    /// <summary>Missiles remaining, by type (the spent racks stay in the list at zero — the shape survives).</summary>
    public List<MissileLoad> Missiles { get; } = new();

    /// <summary>Structural integrity (0..1) — the damage channel the guns and hits leave behind.</summary>
    public double Integrity { get; set; } = 1.0;

    /// <summary>Engine health (0..1) — a mission-killed engine stays killed until repaired.</summary>
    public double Engine { get; set; } = 1.0;

    /// <summary>Radar health (0..1).</summary>
    public double Radar { get; set; } = 1.0;

    /// <summary>Flight-controls health (0..1).</summary>
    public double FlightControls { get; set; } = 1.0;

    /// <summary>Pilot health (0..1).</summary>
    public double Pilot { get; set; } = 1.0;

    /// <summary>The pilot's skill (0..1) — experience rides with the airframe.</summary>
    public double Skill { get; set; } = 0.5;

    /// <summary>
    /// Record a live aircraft's state — the capture side of the round-trip. Read straight
    /// off the entity: fuel, loadout counts, integrity, subsystems, skill, callsign. The
    /// model reference rides along (the record is the airframe's, whatever roster bound it).
    /// </summary>
    public static CampaignAircraft FromAircraft(Aircraft a)
    {
        var rec = new CampaignAircraft
        {
            Callsign = a.Callsign,
            Model = a.Model,
            Fuel = a.Fuel,
            GunAmmo = a.Loadout.GunAmmo,
            Flares = a.Loadout.Flares,
            Chaff = a.Loadout.Chaff,
            Integrity = a.Integrity,
            Engine = a.Subsystems.Engine,
            Radar = a.Subsystems.Radar,
            FlightControls = a.Subsystems.FlightControls,
            Pilot = a.Subsystems.Pilot,
            Skill = a.Skill,
        };
        foreach (var ml in a.Loadout.Missiles)
            rec.Missiles.Add(new MissileLoad { Type = ml.Type, Count = ml.Count });
        return rec;
    }

    /// <summary>
    /// Materialize the carried loadout — the apply side: gun/flares/chaff counts + the
    /// missiles the jet still has (their types were bound at resolve time or read off the
    /// live loadout at capture, so no catalog is needed here).
    /// </summary>
    public Loadout CreateLoadout()
    {
        var lo = new Loadout(GunAmmo, Flares, Chaff);
        foreach (var ml in Missiles)
            lo.WithMissile(ml.Type, ml.Count);
        return lo;
    }
}

/// <summary>
/// A squadron's persistent campaign state: the survivors (with the state each carries into
/// the next mission) and the cumulative attrition record. The record's <b>presence</b> is
/// the switch: a squadron the campaign has a record for fields its survivors (an empty
/// list means the squadron was wiped and stays wiped); a squadron with no record fields a
/// fresh formation (the reinforcement path).
/// </summary>
public sealed class CampaignSquadron
{
    /// <summary>The squadron name (the key, with the faction, that scenario specs match on).</summary>
    public required string Name { get; init; }

    /// <summary>Which side the squadron fights for (the other half of the key).</summary>
    public required Faction Faction { get; init; }

    /// <summary>The surviving aircraft, leader first (the state carried into the next mission).</summary>
    public List<CampaignAircraft> Aircraft { get; } = new();

    /// <summary>Airframes destroyed across all missions so far (the attrition record).</summary>
    public int Lost { get; set; }
}

/// <summary>
/// One campaign mission: a named scenario factory, its seed, and an optional map — plus
/// the bound <see cref="Scenario"/> (the factory + roster + catalog + maps resolved at
/// load time, the K2 parse/resolve split). The mission's identity for export is the
/// factory name + seed + map, so a campaign file round-trips exactly.
/// </summary>
public sealed class CampaignMission
{
    /// <summary>The scenario factory: <c>skirmish</c> / <c>modern</c> / <c>wwii</c> / <c>coldwar</c>.</summary>
    public required string Scenario { get; init; }

    /// <summary>The mission's RNG seed (determinism — the campaign's replay record).</summary>
    public int Seed { get; init; } = 20_261_116;

    /// <summary>Optional map name (resolved against the caller's map roster; placements rescale as in <see cref="Scenario.WithArea"/>).</summary>
    public string? Map { get; init; }

    /// <summary>The bound battle setup (the factory applied to the caller's roster/catalog/maps).</summary>
    public required Scenario Resolved { get; init; }
}

/// <summary>
/// A campaign (K3): an ordered list of missions and the squadron state that persists
/// across them. The model is <b>hard attrition</b> — squadron state (composition, fuel,
/// weapons, damage, skill), losses (airframes destroyed are lost for good), and fuel burn
/// all carry from mission to mission; squadrons with no state spawn fresh (reinforcements),
/// ground units / ships / civilian traffic are base deployments and field fresh every
/// mission. <see cref="Capture"/> records a battle's outcome into the state; the scenario
/// build reads the state back (the overlay in <see cref="Scenario.Build"/>);
/// <see cref="CampaignRunner"/> runs a campaign headlessly, mission after mission. The
/// campaign file (see <see cref="CampaignLoader"/>) is the full shareable record — the
/// thing decision 8 says a multiplayer campaign is worth sharing.
/// </summary>
public sealed class Campaign
{
    /// <summary>Display name of the campaign.</summary>
    public required string Name { get; init; }

    /// <summary>The missions, in order (each a bound <see cref="CampaignMission"/>).</summary>
    public List<CampaignMission> Missions { get; } = new();

    /// <summary>The persistent squadron state (keyed implicitly by faction + name).</summary>
    public List<CampaignSquadron> Squadrons { get; } = new();

    /// <summary>The campaign's state for a squadron, or null (the squadron spawns fresh).</summary>
    public CampaignSquadron? GetSquadron(Faction faction, string name) =>
        Squadrons.FirstOrDefault(s => s.Faction == faction && s.Name == name);

    /// <summary>
    /// Record a battle's outcome into the campaign state — the capture side of the
    /// round-trip. Every squadron in the sim is replaced by its surviving aircraft, with
    /// the state they carry as-is (fuel, stores, wounds, skill — hard attrition); the
    /// airframes destroyed this mission add to the squadron's cumulative loss counter.
    /// Squadrons absent from this battle keep their previous state untouched (they did
    /// not fly; nothing changed for them). Ground units, ships, and civilian traffic are
    /// not campaign assets — they field fresh every mission and are not captured.
    /// </summary>
    public void Capture(BattleSimulation sim)
    {
        foreach (var s in sim.Squadrons)
        {
            var record = GetSquadron(s.Faction, s.Name);
            if (record is null)
            {
                record = new CampaignSquadron { Name = s.Name, Faction = s.Faction };
                Squadrons.Add(record);
            }

            record.Aircraft.Clear();
            var lost = 0;
            foreach (var m in s.Members)
            {
                if (m.Alive)
                    record.Aircraft.Add(CampaignAircraft.FromAircraft(m));
                else
                    lost++;
            }
            record.Lost += lost;
        }
    }
}
