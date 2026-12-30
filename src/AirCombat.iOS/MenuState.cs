namespace AirCombat.iOS;

/// <summary>
/// The iOS menu's state (mirrors the Windows <c>MenuState.cs</c> - the same fields, the same
/// clamps, the same default seed; the key handling becomes the touch buttons in
/// <see cref="CockpitView"/>). Pure state - the view owns the actions, the renderer draws
/// whatever this holds.
/// </summary>
internal sealed class MenuState
{
    /// <summary>The battle seed (the terminal's default - the same starting point the
    /// Windows cockpit and the terminal open with).</summary>
    public int Seed = 20_261_116;

    /// <summary>The picker's cursor into <see cref="Airframes"/>.</summary>
    public int AirframeIndex;

    /// <summary>Every airframe in <c>data/aircraft</c>, sorted (the deterministic cycle order).</summary>
    public IReadOnlyList<string> Airframes = Array.Empty<string>();

    /// <summary>The startup error (a missing / broken data tree) - null when clean.</summary>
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