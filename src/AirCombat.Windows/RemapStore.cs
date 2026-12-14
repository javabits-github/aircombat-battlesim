using AirCombat.Frontend.Shared;

namespace AirCombat.Windows;

/// <summary>
/// The control profile's persistence (W2's remap UI): the user's binding profile lives as
/// hand-editable JSON in the per-user app data directory - the standard Windows split, where the
/// read-only asset tree (the data JSON) is discovered beside the exe while user settings stay
/// writable whether the app runs from the repo or an installed location.
///
/// <para>Loading is the shared library's strict path: malformed JSON or an unknown action / slot
/// name throws <see cref="InvalidDataException"/>, which the settings screen surfaces instead of
/// silently dropping bindings. A missing file is the normal first-run case (null - the XInput
/// default applies); a broken file is loud.</para>
/// </summary>
internal static class RemapStore
{
    /// <summary>The settings file's name (inside <see cref="Directory"/>).</summary>
    public const string FileName = "bindings.json";

    /// <summary>The per-user app data directory for AirCombat.</summary>
    public static string SettingsDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AirCombat");

    /// <summary>The settings file's full path.</summary>
    public static string ProfilePath => Path.Combine(SettingsDirectory, FileName);

    /// <summary>
    /// Loads the saved profile, or null when no file exists yet (the first run - the caller falls
    /// back to the XInput default). Throws <see cref="InvalidDataException"/> on a broken file and
    /// propagates IO failures so the settings screen can surface them.
    /// </summary>
    public static BindingProfile? Load()
    {
        if (!File.Exists(ProfilePath))
        {
            return null;
        }

        return BindingProfile.FromJson(File.ReadAllText(ProfilePath));
    }

    /// <summary>
    /// Writes the profile as hand-editable JSON (creating the directory when needed). IO failures
    /// propagate - the settings screen shows them rather than pretending the save worked.
    /// </summary>
    public static void Save(BindingProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        System.IO.Directory.CreateDirectory(SettingsDirectory);
        File.WriteAllText(ProfilePath, profile.ToJson());
    }
}