using AirCombat.Core.Vectors;

namespace AirCombat.Core.AI;

/// <summary>
/// The kinds of radio calls a pilot can make over the tactical net. Each maps to a
/// data-driven phrase (see <see cref="Radio.Phrase"/>) and is keyed to the pilot's state,
/// maneuver, or contact picture. A new call is a new enum value + a new phrase entry,
/// not a new type (data-driven, per the project's no-per-type-classes convention).
/// </summary>
public enum RadioCallKind
{
    /// <summary>A new enemy contact has been detected ("bandit").</summary>
    Bandit,
    /// <summary>A bearing report on a contact ("contact at X o'clock").</summary>
    Contact,
    /// <summary>A missile is inbound on us (missile-approach warning).</summary>
    MissileInbound,
    /// <summary>We have just launched a missile ("Fox 1/2/3" by guidance type).</summary>
    Fox,
    /// <summary>We are firing our cannon at a target ("guns guns guns").</summary>
    Guns,
    /// <summary>We are breaking away from a threat.</summary>
    Break,
    /// <summary>We are attacking a target.</summary>
    WeaponsFree,
    /// <summary>We are disengaging from a target.</summary>
    WeaponsHeld,
    /// <summary>We are returning to base.</summary>
    Rtb,
    /// <summary>We are reforming the formation.</summary>
    Reform,
    /// <summary>We are at bingo fuel (must return to base now to arrive with reserve).</summary>
    Bingo,
    /// <summary>We are out of air-to-air weapons.</summary>
    Winchester,
    /// <summary>We are diverting to a friendly tanker for aerial refueling (K1).</summary>
    Refuel,
}

/// <summary>
/// Data-driven radio call phrases. The phrases are plain data (a table keyed by
/// <see cref="RadioCallKind"/>), so adding a new call is a new table entry, not a new
/// type. Placeholders are substituted by <see cref="Phrase"/>: <c>{clock}</c> is the
/// contact's clock position (1-12) and <c>{missile}</c> is the inbound missile's type name.
///
/// <para><b>Honest sensing.</b> The phrases describe only what the pilot's own sensors and
/// data link show: the clock position is derived from the contact's *estimated* position
/// and the pilot's own heading (<see cref="ClockPosition"/>), and the missile name is a
/// known weapon spec (intel), not a read of the missile's true state.</para>
/// </summary>
public static class Radio
{
    /// <summary>The phrase for each call kind (data-driven).</summary>
    private static readonly Dictionary<RadioCallKind, string> Phrases = new()
    {
        [RadioCallKind.Bandit] = "Bandit bandit",
        [RadioCallKind.Contact] = "Contact at {clock} o'clock",
        [RadioCallKind.MissileInbound] = "{missile} inbound",
        [RadioCallKind.Fox] = "Fox {fox}",
        [RadioCallKind.Guns] = "Guns guns guns",
        [RadioCallKind.Break] = "Break break break",
        [RadioCallKind.WeaponsFree] = "Weapons free",
        [RadioCallKind.WeaponsHeld] = "Weapons held",
        [RadioCallKind.Rtb] = "RTB, RTB",
        [RadioCallKind.Reform] = "Merging, merging",
        [RadioCallKind.Bingo] = "Bingo fuel",
        [RadioCallKind.Winchester] = "Winchester",
        [RadioCallKind.Refuel] = "Diverting to tanker",
    };

    /// <summary>
    /// The phrase for a call kind, with placeholders substituted.
    /// <paramref name="clock"/> is the contact's clock position (12 = dead ahead);
    /// <paramref name="missile"/> is the inbound missile's type name;
    /// <paramref name="fox"/> is the Fox number (1 = IR, 2 = SARH, 3 = ARH).
    /// </summary>
    public static string Phrase(RadioCallKind kind, int clock = 12, string? missile = null, int fox = 1)
    {
        var phrase = Phrases[kind];
        if (phrase.Contains("{clock}")) phrase = phrase.Replace("{clock}", clock.ToString());
        if (phrase.Contains("{missile}")) phrase = phrase.Replace("{missile}", missile ?? "missile");
        if (phrase.Contains("{fox}")) phrase = phrase.Replace("{fox}", fox.ToString());
        return phrase;
    }

    /// <summary>
    /// The clock position (1-12) of a point relative to the pilot's heading: 12 = dead
    /// ahead, 3 = right, 6 = dead behind, 9 = left. Honest: derived from the contact's
    /// *estimated* position and the pilot's own heading (no god view of the target).
    /// </summary>
    public static int ClockPosition(double ownHeading, Vec3 ownPos, Vec3 contactPos)
    {
        var toContact = Vec3.HeadingOf(contactPos - ownPos);
        var aspect = MathUtil.WrapAngle(toContact - ownHeading);
        var hours = (int)Math.Round(aspect / (Math.PI / 6)) % 12;
        if (hours < 0) hours += 12;
        return hours == 0 ? 12 : hours;
    }
}
