namespace AirCombat.Core.Weapons;

/// <summary>
/// Where an aircraft's gun is mounted (T4.2b). A nose mount fires from the aircraft's
/// aim point; a wing mount's barrels are offset from it, so the same aim error scatters
/// wider (see <see cref="GunPhysics.WingDispersionFactor"/>).
/// </summary>
public enum GunMounting
{
    /// <summary>In the nose (centerline aim; the reference dispersion).</summary>
    Nose,

    /// <summary>In the wing (barrels offset from the aim point; wider dispersion).</summary>
    Wing,
}
