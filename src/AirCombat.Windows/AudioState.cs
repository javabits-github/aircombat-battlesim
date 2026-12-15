using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The audio output screen's state (W3's endpoint-selection follow-up): the working copy of
/// the user's choice the screen edits, the endpoint rows (the system default first, then the
/// enumerated active render endpoints), the row cursor, and the status line. Pure state - the
/// key / button handling lives with the game loop; the renderer draws whatever this holds
/// (the <see cref="RemapState"/> pattern).
///
/// <para>The working copy is a <see cref="AudioEndpointSettings.Clone"/> of the choice in
/// force, so editing is cancel-safe: leaving the screen without saving leaves the live
/// endpoint untouched. The choice applies on the next battle start / resume - the bridge
/// resolves the device then (<see cref="CockpitAudio.Start"/>).</para>
/// </summary>
internal sealed class AudioState
{
    /// <summary>The choice being edited (a clone - the live choice changes only on save).</summary>
    public required AudioEndpointSettings Working { get; init; }

    /// <summary>Whether the working copy came from a saved file (vs. following the system default).</summary>
    public bool LoadedFromDisk { get; set; }

    /// <summary>The status line (saved / broken file) - null when quiet.</summary>
    public string? Message { get; set; }

    /// <summary>The active render endpoints enumerated when the screen opened (the device
    /// manager's order; empty when no endpoint is active).</summary>
    public IReadOnlyList<AudioEndpointInfo> Endpoints { get; set; } = Array.Empty<AudioEndpointInfo>();

    /// <summary>The row cursor: 0 = the system-default row, 1..n = the endpoints.</summary>
    public int Cursor { get; private set; }

    /// <summary>The total row count (the system default + the endpoints).</summary>
    public int RowCount => Endpoints.Count + 1;

    /// <summary>The row the cursor sits on: the system default (row 0) or the endpoint at
    /// row-1; null when the row is the system default.</summary>
    public AudioEndpointInfo? SelectedEndpoint =>
        Cursor <= 0 || Cursor - 1 >= Endpoints.Count ? null : Endpoints[Cursor - 1];

    /// <summary>The row's label (the renderer draws it in the font's uppercase convention).</summary>
    public string RowLabel(int row) =>
        row == 0 ? "System default (follow the OS)" : Endpoints[row - 1].Name;

    /// <summary>Moves the row cursor with wrap (both directions).</summary>
    public void MoveCursor(int delta)
    {
        var n = RowCount;
        Cursor = ((Cursor + delta) % n + n) % n;
    }

    /// <summary>Parks the cursor on the working copy's current choice (the saved endpoint when
    /// it is still present, the system-default row otherwise) - the screen opens on the live
    /// selection.</summary>
    public void Refresh()
    {
        if (!string.IsNullOrWhiteSpace(Working.SelectedEndpointId))
        {
            for (var i = 0; i < Endpoints.Count; i++)
            {
                if (string.Equals(Endpoints[i].Id, Working.SelectedEndpointId, StringComparison.Ordinal))
                {
                    Cursor = i + 1;
                    break;
                }
            }
        }

        Cursor = Math.Clamp(Cursor, 0, RowCount - 1);
    }
}
