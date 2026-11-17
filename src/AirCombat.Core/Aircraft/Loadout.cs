namespace AirCombat.Core.Air;

/// <summary>Mutable weapons/countermeasure inventory carried by an aircraft.</summary>
public sealed class Loadout
{
    public int GunAmmo { get; set; }        // rounds
    public int IrMissiles { get; set; }
    public int ArhMissiles { get; set; }
    public int Flares { get; set; }         // counter IR missiles
    public int Chaff { get; set; }          // counter radar missiles

    public Loadout(int gunAmmo = 0, int irMissiles = 0, int arhMissiles = 0, int flares = 200, int chaff = 200)
    {
        GunAmmo = gunAmmo;
        IrMissiles = irMissiles;
        ArhMissiles = arhMissiles;
        Flares = flares;
        Chaff = chaff;
    }

    public Loadout Clone() => new(GunAmmo, IrMissiles, ArhMissiles, Flares, Chaff);

    public bool HasAirToAirWeapons => GunAmmo > 0 || IrMissiles > 0 || ArhMissiles > 0;
}
