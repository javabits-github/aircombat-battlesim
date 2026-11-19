namespace AirCombat.Core.Air;

/// <summary>Mutable weapons/countermeasure inventory carried by an aircraft.</summary>
public sealed class Loadout
{
    /// <summary>Gun rounds remaining.</summary>
    public int GunAmmo { get; set; }
    /// <summary>Infrared (heat-seeking) air-to-air missiles remaining (Fox 1).</summary>
    public int IrMissiles { get; set; }
    /// <summary>Semi-active radar homing air-to-air missiles remaining (Fox 2).</summary>
    public int SarhMissiles { get; set; }
    /// <summary>Active radar homing air-to-air missiles remaining (Fox 3).</summary>
    public int ArhMissiles { get; set; }
    /// <summary>Flares remaining (counter IR missiles).</summary>
    public int Flares { get; set; }
    /// <summary>Chaff remaining (counter radar missiles).</summary>
    public int Chaff { get; set; }

    /// <summary>
    /// Build a loadout. Guns and missiles default to 0; countermeasures default to 200 each.
    /// </summary>
    public Loadout(int gunAmmo = 0, int irMissiles = 0, int sarhMissiles = 0, int arhMissiles = 0, int flares = 200, int chaff = 200)
    {
        GunAmmo = gunAmmo;
        IrMissiles = irMissiles;
        SarhMissiles = sarhMissiles;
        ArhMissiles = arhMissiles;
        Flares = flares;
        Chaff = chaff;
    }

    /// <summary>Copy this loadout (countermeasures are consumed in place, so pilots clone before spending).</summary>
    public Loadout Clone() => new(gunAmmo: GunAmmo, irMissiles: IrMissiles, sarhMissiles: SarhMissiles, arhMissiles: ArhMissiles, flares: Flares, chaff: Chaff);

    /// <summary>
    /// Whether the aircraft can fight air-to-air: guns or any of the three AAM kinds (IR,
    /// SARH, ARH). All three are air-to-air weapons the pilot can fire on an aircraft.
    /// </summary>
    public bool HasAirToAirWeapons => GunAmmo > 0 || IrMissiles > 0 || SarhMissiles > 0 || ArhMissiles > 0;
}
