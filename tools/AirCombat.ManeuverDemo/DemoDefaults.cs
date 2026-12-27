namespace AirCombat.ManeuverDemo;

/// <summary>The demo's fixed constants - the gallery's stage (not tuning: nothing here
/// feeds the model or the laws; it is the demo's own scaffolding).</summary>
internal static class DemoDefaults
{
    /// <summary>Entry altitude for the whole gallery (m): room for every dive/split.</summary>
    public const double EntryAltitude = 8_000;

    /// <summary>The ACMI geo anchor (degrees): the Aegean - open water under the gallery.</summary>
    public const double OriginLat = 37.5;
    public const double OriginLon = 26.7;
}