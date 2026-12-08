namespace AirCombat.Core.Weapons;

/// <summary>
/// The gun model's physical constants (T4.2b). A gun round's damage scales with its
/// kinetic energy — the .303 Browning (the WWII reference round) deals 0.02 of a
/// target's integrity per direct hit, and every other round scales from it: a 20 mm
/// M61 round (~17× the energy) does ~17× the damage, so a modern cannon kills in a
/// few hits while a .303 needs dozens. The aim-error coefficient derives from the
/// round's muzzle velocity (a slower round gives the target more time to move off the
/// aim point: √(1000/v)) and from the gun's mounting (a wing mount scatters 25% wider).
///
/// <para>A model that declares no gun spec (all four gun fields zero) is the <i>generic
/// gun</i>: exactly the legacy constants (20 rounds/s, 1000 m/s, 0.02 damage, the base
/// dispersion) — a spec-less airframe (the fictional Fencer, hand-built test models)
/// keeps byte-identical gun behaviour.</para>
/// </summary>
public static class GunPhysics
{
    /// <summary>The generic gun's cyclic rate (rounds/s): the legacy 1200 rpm.</summary>
    public const double GenericRatePerSecond = 20.0;

    /// <summary>The generic gun's muzzle velocity (m/s): the legacy 1000.</summary>
    public const double GenericMuzzleVelocity = 1_000.0;

    /// <summary>The generic gun's damage per direct hit: the legacy 0.02 (the reference round's).</summary>
    public const double GenericDamage = 0.02;

    /// <summary>
    /// The kinetic energy of the reference round (J): the .303 Browning (15.8 g at
    /// 715 m/s) — ½·0.0158·715². Gun damage scales against it (see the class summary).
    /// </summary>
    public const double ReferenceRoundEnergy = 4_038.7;

    /// <summary>The base aim-error coefficient: the fraction of range a fully inaccurate round scatters over.</summary>
    public const double BaseDispersion = 0.15;

    /// <summary>A wing-mounted gun's dispersion multiplier (its barrels are offset from the aim point).</summary>
    public const double WingDispersionFactor = 1.25;

    /// <summary>
    /// Damage per direct hit for a round of the given kinetic energy (J): the reference
    /// round's 0.02, scaled by the energy ratio (a 20 mm round's ~67 kJ → ~0.33).
    /// </summary>
    public static double RoundDamageFromEnergy(double kineticEnergy) =>
        GenericDamage * (kineticEnergy / ReferenceRoundEnergy);
}
