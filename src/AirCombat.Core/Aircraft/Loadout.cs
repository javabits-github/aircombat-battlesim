using AirCombat.Core.Weapons;

namespace AirCombat.Core.Air;

/// <summary>
/// Mutable weapons/countermeasure inventory carried by an aircraft. The missiles are a
/// list of <see cref="MissileLoad"/> (type + count) rather than fixed IR/SARH/ARH fields,
/// so a new missile type is carried by adding a load entry - the loadout does not know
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
    /// Representative store mass (kg) for a missile type that declares no <c>launchMass</c>
    /// - the mid-size air-to-air class (between an AIM-9's ~85 kg and an AMRAAM's ~161 kg).
    /// A defensive floor so spending such a store still sheds weight; every shipped missile
    /// declares its mass today, so the floor is headroom, not active data.
    /// </summary>
    public const double FallbackStoreMassKg = 150.0;

    /// <summary>
    /// Representative external-store drag area (m^2) for a store type with no published
    /// aero data (<c>cd0</c> x <c>referenceArea</c>) - a medium general-purpose store
    /// (the Mk-82/HARM class frontal area, ~0.05-0.06 m^2). The declared-CdA stores use
    /// their own free-flight drag area, which is a lower bound for the installed penalty
    /// (base drag and interference add to it); the floor keeps undeclared stores honest.
    /// </summary>
    public const double FallbackStoreDragAreaM2 = 0.06;

    /// <summary>
    /// Mass (kg) of stores spent since takeoff (G3 - mass as state): each <see cref="Consume"/>
    /// adds the store's mass, so <see cref="Aircraft.Mass"/> falls as missiles leave the
    /// rails - a jet that empties its racks is measurably lighter (and turns better) than
    /// the one that didn't. Gun ammo and countermeasures are not tracked here (rounds are
    /// a few kg and stay in the baseline; countermeasures are not spent at runtime).
    /// </summary>
    public double SpentStoreMass { get; private set; }

    /// <summary>
    /// The drag area (m^2) of the stores still on the rack (G3 - stores drag): each carried
    /// store adds its frontal drag area to the airframe's parasitic drag - declared-CdA
    /// types use <c>cd0 x referenceArea</c> (their free-flight figure, a lower bound for
    /// the installed penalty), types without aero data use
    /// <see cref="FallbackStoreDragAreaM2"/>. Spent stores stop contributing.
    /// </summary>
    public double StoreDragArea
    {
        get
        {
            var area = 0.0;
            foreach (var ml in Missiles)
            {
                if (ml.Count <= 0) continue;
                var perStore = ml.Type.Cd0 > 0 && ml.Type.ReferenceArea > 0
                    ? ml.Type.Cd0 * ml.Type.ReferenceArea
                    : FallbackStoreDragAreaM2;
                area += ml.Count * perStore;
            }
            return area;
        }
    }

    /// <summary>
    /// Build a loadout. Guns default to 0; countermeasures default to 200 each. Missiles
    /// start empty - add them with <see cref="WithMissile"/> (or resolve an airframe's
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

    /// <summary>
    /// Consume one missile of the given type (no-op if not carried or already spent). The
    /// store's mass joins <see cref="SpentStoreMass"/> (G3): spending a rack sheds weight.
    /// </summary>
    public void Consume(MissileType type)
    {
        var ml = Missiles.FirstOrDefault(x => x.Type == type);
        if (ml is { Count: > 0 })
        {
            ml.Count--;
            SpentStoreMass += type.LaunchMass > 0 ? type.LaunchMass : FallbackStoreMassKg;
        }
    }

    /// <summary>
    /// Whether the aircraft can fight air-to-air: guns or any *air-to-air* missile with
    /// rounds left. Anti-radiation missiles are SEAD (ground-attack) weapons, bombs
    /// (C5) are area-delivery ground weapons, and anti-ship missiles (I2) are surface-
    /// attack weapons - the same filter the weapon-envelope check applies - so a jet
    /// carrying only ARMs, only bombs, or only AShMs has no air fight left and counts as
    /// weapons-dry (C1's weapons-expended RTB trigger reads this).
    /// </summary>
    public bool HasAirToAirWeapons => GunAmmo > 0 || Missiles.Any(ml => ml.Count > 0 && !ml.Type.IsAntiRadiation && !ml.Type.IsBomb && !ml.Type.IsAntiShip);

    /// <summary>
    /// The first anti-radiation missile type (an ARM) with rounds left, or null if the
    /// aircraft carries none (T3.2(c): the SEAD role). The loadout stays agnostic about
    /// specific types - this just filters on the <see cref="MissileType.IsAntiRadiation"/>
    /// flag, so a new ARM is a data file.
    /// </summary>
    public MissileType? GetAntiRadiation() =>
        Missiles.FirstOrDefault(ml => ml.Count > 0 && ml.Type.IsAntiRadiation)?.Type;

    /// <summary>
    /// The first anti-ship missile type (an AShM) with rounds left, or null if the
    /// aircraft carries none (I2: the naval-strike role). Like <see cref="GetAntiRadiation"/>,
    /// this filters on the type's own <see cref="MissileType.IsAntiShip"/> flag, so a new
    /// AShM is a data file; the pilot's side action
    /// (<c>PilotWeaponEmployment.TryAntiShip</c>) picks the ship to fire it at.
    /// </summary>
    public MissileType? GetAntiShip() =>
        Missiles.FirstOrDefault(ml => ml.Count > 0 && ml.Type.IsAntiShip)?.Type;

    /// <summary>
    /// The bomb types (C5: the DEAD area weapons) carried with rounds left, in loadout
    /// order - or empty if the aircraft carries none. Like <see cref="GetAntiRadiation"/>,
    /// this filters on the type's own <see cref="MissileType.IsBomb"/> flag, so a new bomb
    /// is a data file; the pilot's release solution (the CCIP-style gate in
    /// <c>PilotWeaponEmployment.TryBomb</c>) picks among them.
    /// </summary>
    public IReadOnlyList<MissileType> GetBombs() =>
        Missiles.Where(ml => ml.Count > 0 && ml.Type.IsBomb).Select(ml => ml.Type).ToArray();

    /// <summary>Copy this loadout (countermeasures and missile counts are consumed in place, so pilots clone before spending).</summary>
    public Loadout Clone()
    {
        var clone = new Loadout(GunAmmo, Flares, Chaff) { SpentStoreMass = SpentStoreMass };
        foreach (var ml in Missiles)
            clone.Missiles.Add(new MissileLoad { Type = ml.Type, Count = ml.Count });
        return clone;
    }
}
