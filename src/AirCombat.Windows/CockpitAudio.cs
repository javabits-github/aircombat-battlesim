using System.Runtime.InteropServices;
using AirCombat.Frontend.Shared;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AirCombat.Windows;

/// <summary>
/// The cockpit's audio bridge (W3 + the endpoint-selection follow-up, decision #6): plays the
/// shared <see cref="WaveformSynth"/> PCM buffers through one NAudio WASAPI output on the
/// user's chosen render endpoint, driven from the canonical <see cref="CockpitCues"/> via the
/// shared <see cref="CockpitMixer"/>. This is the thin platform half - the synth math, the
/// event->cue mapping, the mix DSP, and the choice + fallback rules live in
/// <c>AirCombat.Frontend.Shared</c> (CI-tested, two-consumer); this class only owns the WASAPI
/// plumbing and the device lifecycle.
///
/// <para>Layers: the engine bed - the jet's roar + whine pair (rate/volume follow throttle +
/// afterburner) or the prop bed (rate/volume follow RPM), picked per airframe at battle start
/// from its existing <c>Propeller</c> field (Track A, D3) - plus a looped wind
/// hiss (rate/volume follow airspeed), a looped warning tone while the RWR is alerting, and
/// one-shot transients for the gun, a missile launch, a hit, and a kill/crash. Gun fire is a
/// sustained trigger, so the gun one-shot is retriggered at a fixed cadence while held (the feel
/// of a burst) - the actual shot rate is metered by the sim; this is the audio cue.</para>
///
/// <para><b>Endpoint selection:</b> the bridge plays on the endpoint the settings screen chose;
/// a null / vanished choice falls back to the system default (the pre-follow-up behavior, and
/// what the W5 TV / HDMI route relies on); with no endpoint at all it plays silently rather than
/// failing. A device that dies mid-flight is rebuilt on the chosen -> default path (after a short
/// grace, so a freshly started output is never mistaken for a dead one); a silent start stays
/// silent until the next start re-resolves.</para>
/// </summary>
internal sealed class CockpitAudio : IDisposable
{
    private const int SampleRate = WaveformSynth.DefaultSampleRate;
    private const int LatencyMilliseconds = 200; // the WASAPI latency buffer (the spike's verified value)
    private const double GunRetriggerSeconds = 0.09; // the gun cue's burst cadence (audio feel, not sim rate)
    private const double WatchdogGraceSeconds = 0.5; // a fresh output gets this long before the watchdog judges it

    // The engine bed curves (Track A): the jet's roar + whine spool independently (the whine's
    // rate curve is steeper - it scales with RPM while the roar doesn't) and the prop bed rides a
    // single RPM curve. Tuning knobs, finalized by ear on real hardware (the plan's A4 step) -
    // the whine's numbers are the post-hand-verification ones: the first pass (0.06 -> 0.56,
    // 2 kHz base) read as a shrill co-lead ("a high pitch that didn't belong"), so it's demoted
    // to a faint character under the roar and its base dropped to 1.6 kHz (the spool peaks
    // ~2.6 kHz at power instead of ~3.2 kHz).
    private const double RoarRateIdle = 0.85;
    private const double RoarRatePower = 1.25;
    private const double RoarGainIdle = 0.15;
    private const double RoarGainPower = 0.9;
    private const double AfterburnerRoarBoost = 0.25; // D2: gain-only first pass - the AB lands as a louder, deeper bed
    private const double WhineBaseHz = 1600.0;        // the whine's native frequency (the synth's neutral default stays 2 kHz)
    private const double WhineRateIdle = 0.7;
    private const double WhineRatePower = 1.6;
    private const double WhineGainIdle = 0.03;
    private const double WhineGainPower = 0.22;
    private const double PropRateIdle = 0.85;
    private const double PropRatePower = 1.35;
    private const double PropGainIdle = 0.2;
    private const double PropGainPower = 0.95;

    private readonly CockpitMixer _mixer = new(SampleRate);

    private WasapiOut? _output;
    private MMDevice? _device;
    private AudioEndpointSettings _settings = new(); // the last choice applied (re-resolved on every start)
    private string? _tvFallbackId; // W5: the TV endpoint the sound follows while TV mode routes the picture there (null = no hint)
    private bool _engineIsProp;    // Track A, D3: the player's airframe is propeller-driven (the prop bed, not the jet pair)
    private double _playUptime;

    private double _gunCooldown;
    private bool _wasLaunch;
    private bool _wasHit;
    private bool _wasKill;
    private bool _wasRadio;

    public CockpitAudio()
    {
        // The engine bed set (Track A): the jet's roar + whine pair and the prop bed - the bridge
        // picks per airframe at battle start (SetEngineClass); the synth is the shared library's.
        _mixer.LoadLoop(CockpitAudioLayer.EngineRoar, WaveformSynth.EngineRoar(SampleRate));
        _mixer.LoadLoop(CockpitAudioLayer.EngineWhine, WaveformSynth.EngineWhine(SampleRate, WhineBaseHz));
        _mixer.LoadLoop(CockpitAudioLayer.EngineProp, WaveformSynth.EngineProp(SampleRate));
        _mixer.LoadLoop(CockpitAudioLayer.Wind, WaveformSynth.Wind(SampleRate));
        _mixer.LoadLoop(CockpitAudioLayer.Warning, WaveformSynth.WarningTone(SampleRate));
        _mixer.LoadOneShot(CockpitAudioLayer.Gun, WaveformSynth.Gun(SampleRate));
        _mixer.LoadOneShot(CockpitAudioLayer.Launch, WaveformSynth.Launch(SampleRate));
        _mixer.LoadOneShot(CockpitAudioLayer.Hit, WaveformSynth.Hit(SampleRate));
        _mixer.LoadOneShot(CockpitAudioLayer.Explosion, WaveformSynth.Explosion(SampleRate));
        _mixer.LoadOneShot(CockpitAudioLayer.Radio, WaveformSynth.WarningTone(SampleRate, frequencyHz: 660.0, durationSeconds: 0.06));
    }

    /// <summary>Starts playback on the chosen endpoint (the device resolves here: the saved
    /// choice when present, else the system default; silent when there is no endpoint at all).
    /// Call once when a battle begins / resumes - a settings-screen endpoint change applies on
    /// the next call.</summary>
    public void Start(AudioEndpointSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        TearDown(); // a fresh output per start (the pause/resume cycle recreates it)
        _settings = settings;
        _mixer.Reset();
        _gunCooldown = 0.0;
        _wasLaunch = false;
        _wasHit = false;
        _wasKill = false;
        _wasRadio = false;

        if (TryOpenOutput())
        {
            try
            {
                _output!.Play();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                // the device died between init and play: silent, not a crash (the contract)
                TearDown();
            }
        }

        // No endpoint: a silent flight, not a crash (the next Start re-resolves).
    }

    /// <summary>Sets or clears the TV endpoint hint (W5's audio-follows-the-picture default):
    /// while set, a run with no explicit settings-screen choice resolves to it ahead of the
    /// system default; an explicit choice still wins (the shared resolve chain owns the rule).
    /// Call before <see cref="Start"/> to re-resolve on the new chain.</summary>
    public void SetTvFallback(string? endpointId) => _tvFallbackId = endpointId;

    /// <summary>Sets the engine bed for the coming battle (Track A, D3): true when the player's
    /// airframe is propeller-driven (the WWII piston + prop bed), false for the jet's roar +
    /// whine pair (the default). Call once at battle start, before <see cref="Start"/>; the
    /// selection reads the airframe's existing <c>Propeller</c> field - no new data anywhere.</summary>
    public void SetEngineClass(bool propellerDriven) => _engineIsProp = propellerDriven;

    /// <summary>
    /// Applies one frame of cues: updates the continuous layers and fires any one-shot
    /// transients. Call once per frame after the tick loop. Also the device watchdog: an output
    /// that stopped on its own (the endpoint died mid-flight) is rebuilt on the chosen ->
    /// default path, after the start grace.
    /// </summary>
    public void Update(CockpitCues cues, double dtSeconds)
    {
        if (double.IsNaN(dtSeconds) || dtSeconds < 0.0)
        {
            dtSeconds = 0.0;
        }

        _playUptime += dtSeconds;
        if (_output is not null && _playUptime >= WatchdogGraceSeconds && _output.PlaybackState != PlaybackState.Playing)
        {
            TearDown();
            if (TryOpenOutput())
            {
                _output!.Play();
            }
        }

        ApplyEngine(cues);
        ApplyWind(cues);
        ApplyWarning(cues);
        ApplyGun(cues, dtSeconds);
        ApplyTransients(cues);
    }

    /// <summary>Silences everything (pause / menu / battle over) and releases the device - the
    /// next <see cref="Start"/> re-resolves (so a settings-screen endpoint change applies then).</summary>
    public void StopAll()
    {
        TearDown();
        _mixer.Reset();
        _gunCooldown = 0.0;
        _wasLaunch = false;
        _wasHit = false;
        _wasKill = false;
        _wasRadio = false;
    }

    public void Dispose()
    {
        TearDown(); // the mixer is pure state - nothing to release
    }

    // --- The device lifecycle ---------------------------------------------------------------------

    /// <summary>Resolves + opens the output device (the chosen endpoint, else the system
    /// default). True when an output is live; false when there is no endpoint (silent).</summary>
    private bool TryOpenOutput()
    {
        try
        {
            var available = AudioEndpointSource.EnumerateRenderEndpoints();
            var chosen = _settings.Resolve(available, AudioEndpointSource.GetDefaultRenderEndpoint(), _tvFallbackId);
            if (chosen is null)
            {
                return false;
            }

            _device = AudioEndpointSource.TryOpen(chosen.Id);
            if (_device is null)
            {
                return false; // the endpoint vanished between resolve and open
            }

            _output = new WasapiOut(_device, AudioClientShareMode.Shared, useEventSync: false, LatencyMilliseconds);
            _output.Init(new MixerProvider(_mixer));
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            TearDown(); // a COM hiccup: silent, not a crash
            return false;
        }
    }

    private void TearDown()
    {
        if (_output is not null)
        {
            try
            {
                _output.Dispose(); // stops playback + releases the audio client
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
                // the device is already gone: nothing left to stop
            }

            _output = null;
        }

        _device?.Dispose();
        _device = null;
        _playUptime = 0.0;
    }

    // --- The cue -> layer mapping (the same curves the XAudio2 bridge used) -------------------------

    private void ApplyEngine(CockpitCues cues)
    {
        var throttle = Math.Clamp(cues.EngineThrottle, 0.0, 1.0);
        if (_engineIsProp)
        {
            // The prop bed: one layer on an RPM curve - no afterburner branch (the era-appropriate
            // flight model never lights the AB cue for a prop).
            _mixer.SetLoopParameters(
                CockpitAudioLayer.EngineProp,
                PropRateIdle + throttle * (PropRatePower - PropRateIdle),
                (float)(PropGainIdle + throttle * (PropGainPower - PropGainIdle)));
            return;
        }

        // The jet bed: the roar (combustion body) and the whine (turbine character) spool
        // independently - the whine's rate curve is steeper (it scales with RPM while the roar
        // doesn't) - and the afterburner lands as a gain-only roar boost (D2's first pass).
        var ab = cues.Afterburner ? AfterburnerRoarBoost : 0.0;
        _mixer.SetLoopParameters(
            CockpitAudioLayer.EngineRoar,
            RoarRateIdle + throttle * (RoarRatePower - RoarRateIdle),
            (float)Math.Clamp(RoarGainIdle + throttle * (RoarGainPower - RoarGainIdle) + ab, 0.0, 1.0));
        _mixer.SetLoopParameters(
            CockpitAudioLayer.EngineWhine,
            WhineRateIdle + throttle * (WhineRatePower - WhineRateIdle),
            (float)(WhineGainIdle + throttle * (WhineGainPower - WhineGainIdle)));
    }

    private void ApplyWind(CockpitCues cues)
    {
        var speed = Math.Clamp(cues.AirspeedFraction, 0.0, 1.0);
        _mixer.SetLoopParameters(CockpitAudioLayer.Wind, SemitoneRate(-0.2 + speed * 0.4), (float)(speed * 0.35));
    }

    private void ApplyWarning(CockpitCues cues)
    {
        // The gain gate replaces the old stop/start edge: silent while the RWR is clear.
        _mixer.SetLoopParameters(CockpitAudioLayer.Warning, 1.0, cues.RwrAlert ? 0.35f : 0.0f);
    }

    private void ApplyGun(CockpitCues cues, double dtSeconds)
    {
        _gunCooldown = Math.Max(0.0, _gunCooldown - dtSeconds);
        if (cues.GunFiring && _gunCooldown <= 0.0)
        {
            // The mixer's dogpile guard skips the retrigger while a crack is in flight (the
            // cadence gate below decides when a retrigger is allowed - the same split as before).
            _mixer.TriggerOneShot(CockpitAudioLayer.Gun, 0.45f);
            _gunCooldown = GunRetriggerSeconds;
        }
        else if (!cues.GunFiring)
        {
            _gunCooldown = 0.0;
        }
    }

    private void ApplyTransients(CockpitCues cues)
    {
        // Fire on the cue's rising edge (the cue frame holds the transient true for its
        // duration; the sound itself is a one-shot buffer).
        if (cues.Launch && !_wasLaunch)
        {
            _mixer.TriggerOneShot(CockpitAudioLayer.Launch, 0.7f);
        }

        if (cues.KillConfirm && !_wasKill)
        {
            _mixer.TriggerOneShot(CockpitAudioLayer.Explosion, 0.8f);
        }
        else if (cues.HitConfirm && !_wasHit)
        {
            _mixer.TriggerOneShot(CockpitAudioLayer.Hit, 0.6f);
        }

        if (cues.RadioBlip && !_wasRadio)
        {
            _mixer.TriggerOneShot(CockpitAudioLayer.Radio, 0.25f);
        }

        _wasLaunch = cues.Launch;
        _wasKill = cues.KillConfirm;
        _wasHit = cues.HitConfirm;
        _wasRadio = cues.RadioBlip;
    }

    /// <summary>A semitone shift as a resampling rate (1.0 = native; the mixer's pitch axis -
    /// the XAudio2 bridge's pitch in the same units).</summary>
    private static double SemitoneRate(double semitones) => Math.Pow(2.0, semitones / 12.0);

    /// <summary>The WASAPI pull adapter: NAudio's <see cref="IWaveProvider"/> over the shared
    /// mixer - the mix DSP and every rule live there; this is the few-line bridge.</summary>
    private sealed class MixerProvider : IWaveProvider
    {
        private readonly CockpitMixer _mixer;
        private readonly WaveFormat _format;

        public MixerProvider(CockpitMixer mixer)
        {
            _mixer = mixer;
            _format = new WaveFormat(mixer.SampleRate, 16, 1);
        }

        public WaveFormat WaveFormat => _format;

        public int Read(byte[] buffer, int offset, int count) => _mixer.Read(buffer, offset, count);
    }
}
