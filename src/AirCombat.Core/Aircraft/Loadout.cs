using AirCombat.Core.Weapons;

namespace AirCombat.Core.Air;

/// <summary>
/// Mutable weapons/countermeasure inventory carried by an aircraft. The missiles are a
/// list of <see cref="MissileLoad"/> (type + count) rather than fixed IR/SARH/ARH fields,
/// so a new missile type is carried by adding a load entry — the loadout does not know
/// about specific guidance categories. Guns and countermeasures stay as simple counts.
/// </summary>
public sealed class Loadout
{
    /// <summary>Gun rounds remaining.</summary>
    public int GunAmmo { get; set; }
    /// <summary>Flares remaining (counter IR missiles).</summary>
    public int Flares { get; set; }
    /// <summary>Chaff remaining (counter radar missiles).</summary>
    public int Chaff { get; set; }
    /// <summary>The missiles carried (one entry per type, with its remaining count).</summary>
    public List<MissileLoad> Missiles { get; } = new();

    /// <summary>
    /// Build a loadout. Guns default to 0; countermeasures default to 200 each. Missiles
    /// start empty — add them with <see cref="WithMissile"/> (or resolve an airframe's
    /// default weapons via <see cref="AircraftModel.CreateLoadout"/>).
    /// </summary>
    public Loadout(int gunAmmo = 0, int flares = 200, int chaff = 200)
    {
        GunAmmo = gunAmmo;
        Flares = flares;
        Chaff = chaff;
    }

    /// <summary>Add a missile type to the loadout (with the given count) and return this loadout (fluent).</summary>
    public Loadout WithMissile(MissileType type, int count)
    {
        Missiles.Add(new MissileLoad { Type = type, Count = count });
        return this;
    }

    /// <summary>The number of missiles of the given type remaining (0 if not carried).</summary>
    public int Count(MissileType type) =>
        Missiles.FirstOrDefault(ml => ml.Type == type)?.Count ?? 0;

    /// <summary>Consume one missile of the given type (no-op if not carried or already spent).</summary>
    public void Consume(MissileType type)
    {
        var ml = Missiles.FirstOrDefault(x => x.Type == type);
        if (ml is { Count: > 0 }) ml.Count--;
    }

    /// <summary>
    /// Whether the aircraft can fight air-to-air: guns or any *air-to-air* missile with
    /// rounds left. Anti-radiation missiles are SEAD (ground-attack) weapons and bombs
    /// (C5) are area-delivery ground weapons — the same filter the weapon-envelope check
    /// applies — so a jet carrying only ARMs or only bombs has no air fight left and
    /// counts as weapons-dry (C1's weapons-expended RTB trigger reads this).
    /// </summary>
    public bool HasAirToAirWeapons => GunAmmo > 0 || Missiles.Any(ml => ml.Count > 0 && !ml.Type.IsAntiRadiation && !ml.Type.IsBomb);

    /// <summary>
    /// The first anti-radiation missile type (an ARM) with rounds left, or null if the
    /// aircraft carries none (T3.2(c): the SEAD role). The loadout stays agnostic about
    /// specific types — this just filters on the <see cref="MissileType.IsAntiRadiation"/>
    /// flag, so a new ARM is a data file.
    /// </summary>
    public MissileType? GetAntiRadiation() =>
        Missiles.FirstOrDefault(ml => ml.Count > 0 && ml.Type.IsAntiRadiation)?.Type;

    /// <summary>
    /// The bomb types (C5: the DEAD area weapons) carried with rounds left, in loadout
    /// order — or empty if the aircraft carries none. Like <see cref="GetAntiRadiation"/>,
    /// this filters on the type's own <see cref="MissileType.IsBomb"/> flag, so a new bomb
    /// is a data file; the pilot's release solution (the CCIP-style gate in
    /// <c>PilotWeaponEmployment.TryBomb</c>) picks among them.
    /// </summary>
    public IReadOnlyList<MissileType> GetBombs() =>
        Missiles.Where(ml => ml.Count > 0 && ml.Type.IsBomb).Select(ml => ml.Type).ToArray();

    /// <summary>Copy this loadout (countermeasures and missile counts are consumed in place, so pilots clone before spending).</summary>
    public Loadout Clone()
    {
        var clone = new Loadout(GunAmmo, Flares, Chaff);
        foreach (var ml in Missiles)
            clone.Missiles.Add(new MissileLoad { Type = ml.Type, Count = ml.Count });
        return clone;
    }
}
