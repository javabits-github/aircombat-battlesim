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

    // Air-to-air weapons only: guns and IR missiles. ARH (anti-radiation) missiles
    // target radars, not aircraft, and the air weapon path (Pilot.ChooseWeaponKind /
    // InWeaponEnvelope, WeaponsSystem.TryLaunchMissile) only ever fires IR missiles —
    // so an ARH-only loadout must NOT report "has air-to-air weapons", or the pilot
    // would chase a target it can never shoot until the 45 s timeout. (An air-launched
    // AARAM is a "Later" feature; until then ARH is dead weight on the air path.)
    public bool HasAirToAirWeapons => GunAmmo > 0 || IrMissiles > 0;
}
