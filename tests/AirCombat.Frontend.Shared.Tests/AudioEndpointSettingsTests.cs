using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The audio output choice (W3's endpoint-selection follow-up): the hand-editable JSON
/// round-trip with strict failure on a broken file, and the resolve rule the settings screen +
/// the playback bridge both ride - the selected endpoint when present, the system default when
/// not (no choice, or a saved endpoint that has gone away).
/// </summary>
public class AudioEndpointSettingsTests
{
    private static readonly AudioEndpointInfo Tv = new("{0.0.0.00000000}.{tv-id}", "LG Ultra HD");
    private static readonly AudioEndpointInfo Speakers = new("{0.0.0.00000000}.{spk-id}", "Realtek Digital");
    private static readonly AudioEndpointInfo SystemDefault = new("{0.0.0.00000000}.{default-id}", "System default");

    // --- JSON round-trip -------------------------------------------------------------------------

    [Fact]
    public void ToJson_FromJson_RoundTripsTheChoice()
    {
        var settings = new AudioEndpointSettings
        {
            SelectedEndpointId = Tv.Id,
            SelectedEndpointName = Tv.Name,
        };

        var restored = AudioEndpointSettings.FromJson(settings.ToJson());

        Assert.Equal(Tv.Id, restored.SelectedEndpointId);
        Assert.Equal(Tv.Name, restored.SelectedEndpointName);
    }

    [Fact]
    public void ToJson_FromJson_RoundTripsTheSystemDefault()
    {
        var settings = new AudioEndpointSettings(); // no explicit choice

        var restored = AudioEndpointSettings.FromJson(settings.ToJson());

        Assert.Null(restored.SelectedEndpointId);
        Assert.Null(restored.SelectedEndpointName);
    }

    [Fact]
    public void FromJson_TrimsWhitespaceAndNormalizesBlankToNull()
    {
        var restored = AudioEndpointSettings.FromJson("""
            { "SelectedEndpointId": "  {tv-id}  ", "SelectedEndpointName": "   " }
            """);

        Assert.Equal("{tv-id}", restored.SelectedEndpointId);
        Assert.Null(restored.SelectedEndpointName);
    }

    [Fact]
    public void FromJson_MalformedJson_ThrowsLoudly()
    {
        Assert.Throws<InvalidDataException>(() => AudioEndpointSettings.FromJson("not json at all"));
        Assert.Throws<InvalidDataException>(() => AudioEndpointSettings.FromJson("{ truncated"));
    }

    [Fact]
    public void FromJson_EmptyDocument_ThrowsLoudly()
    {
        Assert.Throws<InvalidDataException>(() => AudioEndpointSettings.FromJson("null"));
    }

    // --- The resolve rule --------------------------------------------------------------------------

    [Fact]
    public void Resolve_KnownId_ReturnsThatEndpoint()
    {
        var settings = new AudioEndpointSettings { SelectedEndpointId = Speakers.Id };

        var resolved = settings.Resolve([Tv, Speakers], SystemDefault);

        Assert.Same(Speakers, resolved);
    }

    [Fact]
    public void Resolve_UnknownId_FallsBackToTheSystemDefault()
    {
        var settings = new AudioEndpointSettings { SelectedEndpointId = "{gone-unplugged}", SelectedEndpointName = "Old TV" };

        var resolved = settings.Resolve([Tv, Speakers], SystemDefault);

        Assert.Same(SystemDefault, resolved);
    }

    [Fact]
    public void Resolve_NoChoice_FollowsTheSystemDefault()
    {
        var settings = new AudioEndpointSettings();

        Assert.Same(SystemDefault, settings.Resolve([Tv, Speakers], SystemDefault));
    }

    [Fact]
    public void Resolve_NothingAtAll_ReturnsNull()
    {
        var settings = new AudioEndpointSettings { SelectedEndpointId = Tv.Id };

        Assert.Null(settings.Resolve([], systemDefault: null)); // no endpoints, no default: silent
    }

    [Fact]
    public void Resolve_IdMatchingIsOrdinal()
    {
        var settings = new AudioEndpointSettings { SelectedEndpointId = Tv.Id.ToUpperInvariant() };

        Assert.Same(SystemDefault, settings.Resolve([Tv], SystemDefault)); // ids are GUIDs: case is not cosmetic
    }

    // --- The W5 TV fallback ("the sound follows the picture to the TV") -------------------------------

    [Fact]
    public void Resolve_TvFallback_NoChoice_ResolvesToTheTv()
    {
        var settings = new AudioEndpointSettings(); // no explicit choice: the first-run state

        var resolved = settings.Resolve([Speakers, Tv], SystemDefault, Tv.Id);

        Assert.Same(Tv, resolved); // the picture's endpoint wins over the system default
    }

    [Fact]
    public void Resolve_TvFallback_ExplicitChoiceStillWins()
    {
        var settings = new AudioEndpointSettings { SelectedEndpointId = Speakers.Id }; // "desktop speakers stay an option"

        var resolved = settings.Resolve([Speakers, Tv], SystemDefault, Tv.Id);

        Assert.Same(Speakers, resolved);
    }

    [Fact]
    public void Resolve_TvFallback_StaleChoice_FallsThroughToTheTv()
    {
        var settings = new AudioEndpointSettings { SelectedEndpointId = "{gone-unplugged}" };

        var resolved = settings.Resolve([Tv], SystemDefault, Tv.Id);

        Assert.Same(Tv, resolved); // the saved endpoint is gone: the chain continues, not straight to the default
    }

    [Fact]
    public void Resolve_TvFallback_UnknownId_FallsThroughToTheSystemDefault()
    {
        var settings = new AudioEndpointSettings();

        var resolved = settings.Resolve([Speakers], SystemDefault, "{tv-gone-to-sleep}");

        Assert.Same(SystemDefault, resolved); // the hint must be present to win
    }

    [Fact]
    public void Resolve_TvFallback_NullId_KeepsTheW3Behavior()
    {
        var settings = new AudioEndpointSettings();

        Assert.Same(SystemDefault, settings.Resolve([Tv], SystemDefault, tvFallbackEndpointId: null));
        Assert.Same(SystemDefault, settings.Resolve([Tv], SystemDefault)); // the parameter is optional: old callers unchanged
    }

    // --- Clone ------------------------------------------------------------------------------------

    [Fact]
    public void Clone_IsAnIndependentCopy()
    {
        var original = new AudioEndpointSettings { SelectedEndpointId = Tv.Id, SelectedEndpointName = Tv.Name };
        var clone = original.Clone();

        clone.SelectedEndpointId = Speakers.Id;
        clone.SelectedEndpointName = Speakers.Name;

        Assert.Equal(Tv.Id, original.SelectedEndpointId); // the live choice is untouched
        Assert.NotSame(original, clone);
    }
}
