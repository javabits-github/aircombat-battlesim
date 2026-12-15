using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// A render audio endpoint the platform can name (W3's endpoint-selection follow-up,
/// decision #6 - "sound routes explicitly"). The shared library stays platform-agnostic: a
/// front-end enumerates its own hardware (a Windows cockpit maps an MMDevice's
/// <c>ID</c> + friendly name; an iOS bridge would offer its own routes) and hands the list to
/// <see cref="AudioEndpointSettings.Resolve"/>, which owns the choice + fallback rule.
/// </summary>
public sealed class AudioEndpointInfo
{
    /// <summary>The endpoint's stable platform id (a WASAPI device ID on Windows; persisted as-is).</summary>
    public string Id { get; }

    /// <summary>The endpoint's display name (what the settings screen shows).</summary>
    public string Name { get; }

    public AudioEndpointInfo(string id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(name);
        Id = id;
        Name = name;
    }

    /// <summary>A readable one-liner ("<c>Name [Id]</c>") for logs and error surfaces.</summary>
    public override string ToString() => $"{Name} [{Id}]";
}

/// <summary>
/// The user's audio output choice (W3's endpoint-selection follow-up): which render endpoint
/// the cockpit plays through, persisted as hand-editable JSON in the per-user settings file -
/// the same family + strictness as <see cref="BindingProfile"/>. A null
/// <see cref="SelectedEndpointId"/> is the normal first-run state: follow the system default
/// (which is what the pre-follow-up MonoGame bridge did, and what the W5 TV / HDMI route
/// relies on out of the box).
///
/// <para>Loading is strict: malformed JSON throws <see cref="InvalidDataException"/> so a broken
/// file fails loudly at the settings screen instead of silently routing somewhere unexpected.
/// A saved endpoint that is no longer present (an unplugged TV, a sleep state) resolves to the
/// system default rather than failing - the rule lives here, once, where it is tested.</para>
/// </summary>
public sealed class AudioEndpointSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    /// <summary>The selected endpoint's id, or null to follow the system default.</summary>
    public string? SelectedEndpointId { get; set; }

    /// <summary>The selected endpoint's display name (informational - the file stays readable
    /// by hand; the id is what resolves).</summary>
    public string? SelectedEndpointName { get; set; }

    /// <summary>A copy (editing a clone lets the settings screen cancel without touching the
    /// live choice - the <see cref="BindingProfile.Clone"/> pattern).</summary>
    public AudioEndpointSettings Clone() => new()
    {
        SelectedEndpointId = SelectedEndpointId,
        SelectedEndpointName = SelectedEndpointName,
    };

    /// <summary>
    /// Resolves the choice against the endpoints the platform reports: the selected endpoint
    /// when its id is present, otherwise <paramref name="systemDefault"/> (null when there is
    /// none - the caller then plays silently rather than failing).
    /// </summary>
    public AudioEndpointInfo? Resolve(IReadOnlyList<AudioEndpointInfo> available, AudioEndpointInfo? systemDefault)
    {
        ArgumentNullException.ThrowIfNull(available);

        if (string.IsNullOrWhiteSpace(SelectedEndpointId))
        {
            return systemDefault; // no explicit choice: follow the OS default
        }

        foreach (var endpoint in available)
        {
            if (string.Equals(endpoint.Id, SelectedEndpointId, StringComparison.Ordinal))
            {
                return endpoint;
            }
        }

        return systemDefault; // the saved endpoint is gone (unplugged / asleep): fall back
    }

    // --- JSON ---------------------------------------------------------------------------------

    /// <summary>Serializes the choice to hand-editable JSON.</summary>
    public string ToJson() =>
        JsonSerializer.Serialize(new AudioSettingsFile
        {
            SelectedEndpointId = SelectedEndpointId,
            SelectedEndpointName = SelectedEndpointName,
        }, JsonOptions);

    /// <summary>
    /// Parses the choice from JSON (the settings screen's load path). Throws
    /// <see cref="InvalidDataException"/> on malformed JSON or an empty document - a broken
    /// file fails loudly rather than silently rerouting.
    /// </summary>
    public static AudioEndpointSettings FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        AudioSettingsFile? file;
        try
        {
            file = JsonSerializer.Deserialize<AudioSettingsFile>(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"the audio settings are not valid JSON: {ex.Message}", ex);
        }

        if (file is null)
        {
            throw new InvalidDataException("the audio settings are empty.");
        }

        return new AudioEndpointSettings
        {
            SelectedEndpointId = Normalize(file.SelectedEndpointId),
            SelectedEndpointName = Normalize(file.SelectedEndpointName),
        };
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // --- The JSON shape (explicit fields - hand-editable, the BindingProfile family) -----------

    private sealed class AudioSettingsFile
    {
        public string? SelectedEndpointId { get; set; }

        public string? SelectedEndpointName { get; set; }
    }
}
