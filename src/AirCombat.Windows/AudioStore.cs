using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The audio output choice's persistence (W3's endpoint-selection follow-up): the same
/// per-user settings directory + strict-load / loud-save split as <see cref="RemapStore"/>,
/// one file per concern (bindings.json + audio.json), so the hand-editable settings tree
/// stays one directory deep and each file owns one decision.
/// </summary>
internal static class AudioStore
{
    /// <summary>The settings file's name (inside <see cref="RemapStore.SettingsDirectory"/>).</summary>
    public const string FileName = "audio.json";

    /// <summary>The settings file's full path.</summary>
    public static string StorePath => Path.Combine(RemapStore.SettingsDirectory, FileName);

    /// <summary>
    /// Loads the saved choice, or null when no file exists yet (the first run - the caller
    /// follows the system default). Throws <see cref="InvalidDataException"/> on a broken file
    /// and propagates IO failures so the settings screen can surface them.
    /// </summary>
    public static AudioEndpointSettings? Load()
    {
        if (!File.Exists(StorePath))
        {
            return null;
        }

        return AudioEndpointSettings.FromJson(File.ReadAllText(StorePath));
    }

    /// <summary>
    /// Writes the choice as hand-editable JSON (creating the directory when needed). IO
    /// failures propagate - the settings screen shows them rather than pretending the save worked.
    /// </summary>
    public static void Save(AudioEndpointSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        System.IO.Directory.CreateDirectory(RemapStore.SettingsDirectory);
        File.WriteAllText(StorePath, settings.ToJson());
    }
}
