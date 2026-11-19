namespace AirCombat.Core.Air;

/// <summary>Mutable weapons/countermeasure inventory carried by an aircraft.</summary>
public sealed class Loadout
{
    /// <summary>Gun rounds remaining.</summary>
    public int GunAmmo { get; set; }
    /// <summary>Infrared (heat-seeking) air-to-air missiles remaining.</summary>
    public int IrMissiles { get; set; }
    /// <summary>Anti-radiation (ARH) missiles remaining — target radars, not aircraft.</summary>
    public int ArhMissiles { get; set; }
    /// <summary>Flares remaining (counter IR missiles).</summary>
    public int Flares { get; set; }
    /// <summary>Chaff remaining (counter radar missiles).</summary>
    public int Chaff { get; set; }

    /// <summary>
    /// Build a loadout. Guns and missiles default to 0; countermeasures default to 200 each.
    /// </summary>
    public Loadout(int gunAmmo = 0, int irMissiles = 0, int arhMissiles = 0, int flares = 200, int chaff = 200)
    {
        GunAmmo = gunAmmo;
        IrMissiles = irMissiles;
        ArhMissiles = arhMissiles;
        Flares = flares;
        Chaff = chaff;
    }

    /// <summary>Copy this loadout (countermeasures are consumed in place, so pilots clone before spending).</summary>
    public Loadout Clone() => new(GunAmmo, IrMissiles, ArhMissiles, Flares, Chaff);

    /// <summary>
    /// Whether the aircraft can fight air-to-air: guns or IR missiles. ARH (anti-radiation)
    /// missiles target radars, not aircraft, and the air weapon path (Pilot.ChooseWeaponKind /
    /// InWeaponEnvelope, WeaponsSystem.TryLaunchMissile) only ever fires IR missiles — so an
    /// ARH-only loadout must NOT report "has air-to-air weapons", or the pilot would chase a
    /// target it can never shoot until the 45 s timeout. (An air-launched AARAM is a "Later"
    /// feature; until then ARH is dead weight on the air path.)
    /// </summary>
    public bool HasAirToAirWeapons => GunAmmo > 0 || IrMissiles > 0;
}
