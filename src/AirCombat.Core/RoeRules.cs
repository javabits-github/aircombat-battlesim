using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;

namespace AirCombat.Core;

/// <summary>
/// I3: the rules-of-engagement release predicate — the single source of truth for whether a
/// squadron's doctrine permits releasing weapons at a contact. The pilot's targeting gates and
/// the weapons release gates both consult it, so "whom may I shoot" and "may I actually release"
/// can never diverge. Pure and RNG-free: it reads only the doctrine and the identification the
/// shooter's own picture carries, never the target's true state.
/// </summary>
internal static class RoeRules
{
    /// <summary>
    /// Whether a squadron flying <paramref name="roe"/> may release weapons at a contact
    /// identified as <paramref name="identification"/>. The doctrine:
    /// <list type="bullet">
    /// <item>
    /// <description><see cref="Identification.Hostile"/> — engaged under any ROE; the other
    /// coalition is always a legitimate target.</description>
    /// </item>
    /// <item>
    /// <description><see cref="Identification.Friendly"/> — always held, even under a permissive
    /// ROE: you do not shoot your own on a positively-identified track, so the blue-on-blue path
    /// runs through unknown / civilian contacts instead.</description>
    /// </item>
    /// <item>
    /// <description><see cref="Identification.Unknown"/> and <see cref="Identification.Neutral"/> —
    /// engaged only under <see cref="Roe.WeaponsFree"/>, the permissive doctrine that can produce a
    /// fratricide or a civilian engagement; held under <see cref="Roe.HostilesOnly"/>.</description>
    /// </item>
    /// </list>
    /// </summary>
    internal static bool Permits(Roe roe, Identification identification) => identification switch
    {
        Identification.Hostile => true,
        Identification.Friendly => false,
        Identification.Unknown or Identification.Neutral => roe == Roe.WeaponsFree,
        _ => false, // an unidentified future case defaults to held — the safe doctrine
    };
}