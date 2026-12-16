using System.Runtime.InteropServices;
using AirCombat.Frontend.Shared;
using NAudio.CoreAudioApi;

namespace AirCombat.Windows;

/// <summary>
/// The platform's audio-endpoint surface (W3's endpoint-selection follow-up, decision #6 -
/// "sound routes explicitly"): the thin NAudio WASAPI glue that turns the OS's render
/// endpoints into the shared library's platform-agnostic <see cref="AudioEndpointInfo"/>
/// vocabulary, and opens a chosen endpoint as a live <see cref="MMDevice"/> for the playback
/// bridge. The choice + fallback rules live in <see cref="AudioEndpointSettings"/> (shared,
/// CI-tested); this class only talks to the device manager.
///
/// <para>Failures here are quiet by contract: a vanished endpoint resolves to null and the
/// caller falls back (or plays silently) - the settings screen surfaces a broken file, the
/// flight never crashes on audio.</para>
/// </summary>
internal static class AudioEndpointSource
{
    /// <summary>The active render endpoints (what the settings screen offers), in the device
    /// manager's order. An empty list is normal (no audio hardware) - the caller shows the
    /// system-default row alone.</summary>
    public static IReadOnlyList<AudioEndpointInfo> EnumerateRenderEndpoints()
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var endpoints = new List<AudioEndpointInfo>(collection.Count);
            foreach (var device in collection)
            {
                endpoints.Add(new AudioEndpointInfo(device.ID, device.FriendlyName));
            }

            return endpoints;
        }
        catch (Exception ex)
        {
            // The class contract, now actually kept: an enumeration the device manager refuses
            // reads as "no endpoints" (the caller shows the system-default row alone; the chain
            // plays silently) - the flight never crashes on audio. This call rides the M-press
            // path unguarded (the TV endpoint hint), which is exactly the kind of gap the
            // 2026-12-16 crash hunt is closing. The fault still rides to cockpit-crash.txt.
            CrashCapture.Write(ex);
            return [];
        }
    }

    /// <summary>The system's default render endpoint (what the pre-follow-up MonoGame bridge
    /// followed, and what the W5 TV / HDMI route relies on), or null when none is active.</summary>
    public static AudioEndpointInfo? GetDefaultRenderEndpoint()
    {
        using var enumerator = new MMDeviceEnumerator();
        if (!enumerator.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia))
        {
            return null;
        }

        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        return new AudioEndpointInfo(device.ID, device.FriendlyName);
    }

    /// <summary>
    /// Best-effort: the id of the render endpoint most likely carrying the TV's speakers (W5's
    /// audio-follows-the-picture default - decision #6). The OS exposes no display-to-endpoint
    /// mapping; the endpoint names carry the markers instead - a TV over HDMI/DP/Miracast shows
    /// up as an HDMI / "High Definition Audio" / Miracast / wireless endpoint. Preference order:
    /// wireless first, then HDMI, then the GPU's HD-audio endpoints (the most common carriers).
    /// <para>Null when nothing matches - the caller then follows the system default. The guess is
    /// safe by construction: an explicit settings-screen choice always wins over any hint, so a
    /// wrong guess only ever affects the no-explicit-choice case.</para>
    /// </summary>
    public static string? FindTvEndpointHint(IReadOnlyList<AudioEndpointInfo> endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        foreach (var marker in TvEndpointMarkers)
        {
            foreach (var endpoint in endpoints)
            {
                if (endpoint.Name.Contains(marker, StringComparison.OrdinalIgnoreCase))
                {
                    return endpoint.Id;
                }
            }
        }

        return null;
    }

    // The name markers, most specific first: a Miracast/wireless panel, then an HDMI/DP endpoint,
    // then the GPU HD-audio endpoints (NVIDIA/AMD/Intel) a TV's speakers ride.
    private static readonly string[] TvEndpointMarkers =
    [
        "miracast",
        "wireless display",
        "wi-fi",
        "wifi",
        "hdmi",
        "display audio",
        "high definition audio",
    ];

    /// <summary>Opens the endpoint with the given id as a live device, or null when it is
    /// unknown or no longer active (an unplugged TV, a sleep state). The caller owns the
    /// returned device (dispose it when playback tears down).</summary>
    public static MMDevice? TryOpen(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            var device = enumerator.GetDevice(id); // throws on an unknown id
            if (device.State != DeviceState.Active)
            {
                device.Dispose();
                return null;
            }

            return device;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            return null; // the saved endpoint is gone: the caller falls back
        }
    }
}
