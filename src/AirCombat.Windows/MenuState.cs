namespace AirCombat.Windows;

/// <summary>
/// The W1 menu's state: the seed picker, the airframe picker over the roster, and the
/// startup error (the data directory missing). Pure state - the key handling lives with the
/// game loop; the renderer draws whatever this holds.
/// </summary>
internal sealed class MenuState
{
    /// <summary>The battle seed (the terminal's default - the same starting point).</summary>
    public int Seed = 20_261_116;

    /// <summary>The picker's cursor into <see cref="Airframes"/>.</summary>
    public int AirframeIndex;

    /// <summary>Every airframe in <c>data/aircraft</c>, sorted (the deterministic cycle order).</summary>
    public IReadOnlyList<string> Airframes = Array.Empty<string>();

    /// <summary>The startup error (a missing / broken <c>data/</c> tree) - null when clean.</summary>
    public string? Error;

    /// <summary>The picked airframe ("(none)" before the roster loads).</summary>
    public string SelectedAirframe =>
        Airframes.Count == 0 ? "(none)" : Airframes[AirframeIndex];

    /// <summary>Whether the menu can launch (the roster loaded).</summary>
    public bool CanLaunch => Airframes.Count > 0 && Error is null;

    /// <summary>Cycles the airframe picker with wrap (both directions).</summary>
    public void CycleAirframe(int delta)
    {
        if (Airframes.Count == 0)
        {
            return;
        }

        var n = Airframes.Count;
        AirframeIndex = ((AirframeIndex + delta) % n + n) % n;
    }

    /// <summary>Adjusts the seed (clamped to a sane positive range - the sim's seed is an int).</summary>
    public void AdjustSeed(int delta) => Seed = Math.Clamp(Seed + delta, 1, int.MaxValue - 1);

    /// <summary>Randomizes the seed (the battle's own RNG is seeded from it - any seed is a valid battle).</summary>
    public void RandomizeSeed() => Seed = Random.Shared.Next(1, int.MaxValue - 1);
}
