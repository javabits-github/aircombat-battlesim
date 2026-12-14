namespace AirCombat.Core.Weapons;

/// <summary>
/// The gun model's physical constants (T4.2b). A gun round's damage scales with its
/// kinetic energy - the .303 Browning (the WWII reference round) deals 0.02 of a
/// target's integrity per direct hit, and every other round scales from it: a 20 mm
/// M61 round (~17x the energy) does ~17x the damage, so a modern cannon kills in a
/// few hits while a .303 needs dozens. The aim-error coefficient derives from the
/// round's muzzle velocity (a slower round gives the target more time to move off the
/// aim point: √(1000/v)) and from the gun's mounting (a wing mount scatters 25% wider).
///
/// <para>A model that declares no gun spec (all four gun fields zero) is the <i>generic
/// gun</i>: exactly the legacy constants (20 rounds/s, 1000 m/s, 0.02 damage, the base
/// sight cone) - a spec-less airframe (the fictional Fencer, hand-built test models)
/// keeps the legacy sight behaviour; the W5 lead-error term applies to every gun, and a
/// spec-less round flies at the generic 1000 m/s, so its lead window is the reference
/// one.</para>
///
/// <para>A round's damage is no longer all-or-nothing (C2): the sweep that detects the
/// hit is coarse (a timestep artifact), but the damage scales with how close the round's
/// path actually came - full inside the <see cref="LethalRadius"/>, tapering linearly to
/// zero at the <see cref="SweepRadius"/> (the marginal-hit semantics; see
/// <see cref="MarginalHitFactor"/>).</para>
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
    /// 715 m/s) - 1/2*0.0158*715^2. Gun damage scales against it (see the class summary).
    /// </summary>
    public const double ReferenceRoundEnergy = 4_038.7;

    /// <summary>The base aim-error coefficient: the fraction of range a fully inaccurate round scatters over.</summary>
    public const double BaseDispersion = 0.15;

    /// <summary>A wing-mounted gun's dispersion multiplier (its barrels are offset from the aim point).</summary>
    public const double WingDispersionFactor = 1.25;

    /// <summary>
    /// The sweep radius (m): the detection envelope of a gun round - a round whose path
    /// passes within it of a target is a potential hit. A coarse value by necessity: at
    /// 870 m/s a round moves 87 m per 0.1 s tick, so the hit test is a segment-vs-point
    /// sweep, not a point intersection (the old literal 20 lived in
    /// <c>WeaponsSystem.StepBullets</c>; C2 moved it here because the marginal-hit taper
    /// and the detection edge are the same number - they live together now).
    /// </summary>
    public const double SweepRadius = 20.0;

    /// <summary>
    /// The lethal radius (m) of a gun round (C2): within it a round is a hit and deals
    /// full damage. Beyond it - out to the <see cref="SweepRadius"/> - its effect tapers
    /// linearly to zero: a round that passes 15 m off a fighter cannot do the damage of
    /// one that passes through it. The old model dealt the full round damage for every
    /// path within the sweep - the documented WWII gun-Pk lever (the hit miss-distance
    /// p50 is 14.6 m, so most "hits" were marginal passes scoring full damage). A lumped
    /// constant, like the missile's induced-drag factor: the true fragment pattern varies
    /// with caliber and round type, but the reach that matters against a fighter-sized
    /// target does not - the airframe's own radius (~1-2 m) plus the fragment/blast reach
    /// (~5-6 m).
    /// </summary>
    public const double LethalRadius = 8.0;

    /// <summary>
    /// The marginal-hit damage factor (C2) for a round whose path passed
    /// <paramref name="dist"/> meters from the target: 1.0 at or inside the
    /// <see cref="LethalRadius"/>, tapering linearly to 0.0 at the
    /// <see cref="SweepRadius"/> (clamped at both ends). The fraction of the round's
    /// full damage it deals when it resolves against the target.
    /// </summary>
    public static double MarginalHitFactor(double dist) =>
        dist <= LethalRadius
            ? 1.0
            : Math.Max(0.0, (SweepRadius - dist) / (SweepRadius - LethalRadius));

    /// <summary>
    /// The lumped defensive-maneuver acceleration (m/s^2, ~2.5 g) that drives the lead-error
    /// term of <see cref="AimError"/> (W5): the lead solution points a round at where the
    /// target will be <c>tGo = dist/v</c> seconds from now, but a target that maneuvers
    /// during that flight displaces the impact point by roughly 1/2*a*tGo^2 (a doubly
    /// integrated acceleration). That is the range degradation real gunnery has - the
    /// fixed sight cone alone did not degrade with range (the WWII gun-Pk suspect,
    /// docs/validation.md) - and it is why a slower round (longer tGo) scatters wider at
    /// a given range. A lumped constant, like the missile's induced-drag factor: the
    /// target's actual effort varies, but its defensive-burst scale does not.
    /// </summary>
    public const double LeadManeuverAcceleration = 24.5;

    /// <summary>
    /// The aim error (m) of a round fired at <paramref name="dist"/> meters by a shooter
    /// of <paramref name="accuracy"/>, through a gun whose sight coefficient is
    /// <paramref name="dispersionFactor"/> and whose round flies at
    /// <paramref name="muzzleVelocity"/> m/s. Two error sources: the sight cone - the
    /// fraction of range a fully inaccurate round scatters over, the gun's own coefficient
    /// (T4.2b) - and the lead error (W5) - the target's maneuvering during the round's
    /// flight time, ~1/2*a*tGo^2, which grows with the square of the time of flight (so
    /// super-linearly with range, and inversely with muzzle velocity). Both scale with
    /// the shooter's inaccuracy (1 - accuracy).
    /// </summary>
    public static double AimError(double dist, double accuracy, double dispersionFactor, double muzzleVelocity)
    {
        var tGo = dist / muzzleVelocity;
        return (1.0 - accuracy) * (dist * dispersionFactor + 0.5 * LeadManeuverAcceleration * tGo * tGo);
    }

    /// <summary>
    /// Damage per direct hit for a round of the given kinetic energy (J): the reference
    /// round's 0.02, scaled by the energy ratio (a 20 mm round's ~67 kJ -> ~0.33).
    /// </summary>
    public static double RoundDamageFromEnergy(double kineticEnergy) =>
        GenericDamage * (kineticEnergy / ReferenceRoundEnergy);
}
