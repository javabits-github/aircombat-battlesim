using AirCombat.Frontend.Shared;
using Microsoft.Xna.Framework.Audio;

namespace AirCombat.Windows;

/// <summary>
/// The cockpit's audio bridge (W3): plays the shared <see cref="WaveformSynth"/> PCM buffers
/// through MonoGame/XAudio2 and drives them from the canonical <see cref="CockpitCues"/>. This is
/// the thin platform half  -  the synth math and the event->cue mapping live in
/// <c>AirCombat.Frontend.Shared</c> (CI-tested, two-consumer); this class only owns the
/// <see cref="DynamicSoundEffectInstance"/> plumbing.
///
/// <para>Layers: a looped engine hum (pitch/volume follow throttle + afterburner), a looped wind
/// hiss (volume follows airspeed), a looped warning tone while the RWR is alerting, and one-shot
/// transients for the gun, a missile launch, a hit, and a kill/crash. Gun fire is a sustained
/// trigger, so the gun one-shot is retriggered at a fixed cadence while held (the feel of a burst)
///  -  the actual shot rate is metered by the sim; this is the audio cue.</para>
///
/// <para>Endpoint selection (decision #6) is intentionally deferred to a spike: this bridge plays
/// through MonoGame's default audio device, which follows the OS default (and so follows the TV /
/// HDMI route the W5 split will rely on). A device-picker would enumerate endpoints (NAudio or
/// XAudio2) and recreate the instances  -  a contained follow-up, not W3's core.</para>
/// </summary>
internal sealed class CockpitAudio : IDisposable
{
    private const int SampleRate = WaveformSynth.DefaultSampleRate;
    private const double GunRetriggerSeconds = 0.09; // the gun cue's burst cadence (audio feel, not sim rate)
    private const float MinEnginePitch = -0.5f;
    private const float MaxEnginePitch = 0.6f;

    private readonly byte[] _engineBuffer;
    private readonly byte[] _windBuffer;
    private readonly byte[] _warningBuffer;
    private readonly byte[] _gunBuffer;
    private readonly byte[] _launchBuffer;
    private readonly byte[] _hitBuffer;
    private readonly byte[] _explosionBuffer;
    private readonly byte[] _radioBuffer;

    private readonly DynamicSoundEffectInstance _engine;
    private readonly DynamicSoundEffectInstance _wind;
    private readonly DynamicSoundEffectInstance _warning;
    private readonly DynamicSoundEffectInstance _gun;
    private readonly DynamicSoundEffectInstance _launch;
    private readonly DynamicSoundEffectInstance _hit;
    private readonly DynamicSoundEffectInstance _explosion;
    private readonly DynamicSoundEffectInstance _radio;

    private double _gunCooldown;
    private bool _wasRwrAlert;
    private bool _wasLaunch;
    private bool _wasHit;
    private bool _wasKill;
    private bool _wasRadio;

    public CockpitAudio()
    {
        _engineBuffer = ToBytes(WaveformSynth.Engine(SampleRate));
        _windBuffer = ToBytes(WaveformSynth.Wind(SampleRate));
        _warningBuffer = ToBytes(WaveformSynth.WarningTone(SampleRate));
        _gunBuffer = ToBytes(WaveformSynth.Gun(SampleRate));
        _launchBuffer = ToBytes(WaveformSynth.Launch(SampleRate));
        _hitBuffer = ToBytes(WaveformSynth.Hit(SampleRate));
        _explosionBuffer = ToBytes(WaveformSynth.Explosion(SampleRate));
        _radioBuffer = ToBytes(WaveformSynth.WarningTone(SampleRate, frequencyHz: 660.0, durationSeconds: 0.06));

        _engine = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _wind = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _warning = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _gun = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _launch = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _hit = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _explosion = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
        _radio = new DynamicSoundEffectInstance(SampleRate, AudioChannels.Mono);
    }

    /// <summary>Starts the continuous layers (engine + wind). Call once when a battle begins.</summary>
    public void Start()
    {
        _gunCooldown = 0.0;
        _wasRwrAlert = false;
        _wasLaunch = false;
        _wasHit = false;
        _wasKill = false;
        _wasRadio = false;
        PrimeLoop(_engine, _engineBuffer);
        PrimeLoop(_wind, _windBuffer);
        _engine.Play();
        _wind.Play();
    }

    /// <summary>
    /// Applies one frame of cues: updates the continuous layers and fires any one-shot transients.
    /// Call once per frame after the tick loop.
    /// </summary>
    public void Update(CockpitCues cues, double dtSeconds)
    {
        if (double.IsNaN(dtSeconds) || dtSeconds < 0.0)
        {
            dtSeconds = 0.0;
        }

        // Engine: pitch rises with throttle (+ a bump for afterburner), volume follows throttle.
        var throttle = (float)Math.Clamp(cues.EngineThrottle, 0.0, 1.0);
        var ab = cues.Afterburner ? 0.12f : 0.0f;
        _engine.Pitch = Math.Clamp(MinEnginePitch + throttle * (MaxEnginePitch - MinEnginePitch) + ab, -1.0f, 1.0f);
        _engine.Volume = Math.Clamp(0.08f + throttle * 0.55f + ab, 0.0f, 1.0f);
        KeepLooping(_engine, _engineBuffer);

        // Wind: volume follows airspeed (silent on the ramp).
        var speed = (float)Math.Clamp(cues.AirspeedFraction, 0.0, 1.0);
        _wind.Volume = Math.Clamp(speed * 0.35f, 0.0f, 1.0f);
        _wind.Pitch = Math.Clamp(-0.2f + speed * 0.4f, -1.0f, 1.0f);
        KeepLooping(_wind, _windBuffer);

        // RWR: loop the warning tone while alerting; stop when it clears.
        if (cues.RwrAlert)
        {
            KeepLooping(_warning, _warningBuffer);
            if (_warning.State != SoundState.Playing)
            {
                _warning.Volume = 0.35f;
                _warning.Play();
            }
        }
        else if (_wasRwrAlert)
        {
            _warning.Stop();
        }

        _wasRwrAlert = cues.RwrAlert;

        // Gun: retrigger the crack at a fixed cadence while the trigger is held.
        _gunCooldown = Math.Max(0.0, _gunCooldown - dtSeconds);
        if (cues.GunFiring && _gunCooldown <= 0.0)
        {
            PlayOneShot(_gun, _gunBuffer, 0.45f);
            _gunCooldown = GunRetriggerSeconds;
        }
        else if (!cues.GunFiring)
        {
            _gunCooldown = 0.0;
        }

        // Transients: fire on the cue's rising edge (the cue frame holds the transient true for
        // its duration; the sound itself is a one-shot buffer).
        if (cues.Launch && !_wasLaunch)
        {
            PlayOneShot(_launch, _launchBuffer, 0.7f);
        }

        if (cues.KillConfirm && !_wasKill)
        {
            PlayOneShot(_explosion, _explosionBuffer, 0.8f);
        }
        else if (cues.HitConfirm && !_wasHit)
        {
            PlayOneShot(_hit, _hitBuffer, 0.6f);
        }

        if (cues.RadioBlip && !_wasRadio)
        {
            PlayOneShot(_radio, _radioBuffer, 0.25f);
        }

        _wasLaunch = cues.Launch;
        _wasKill = cues.KillConfirm;
        _wasHit = cues.HitConfirm;
        _wasRadio = cues.RadioBlip;
    }

    /// <summary>Silences everything (pause / menu / battle over).</summary>
    /// <summary>Silences everything (pause / menu / battle over).</summary>
    public void StopAll()
    {
        StopInstance(_engine);
        StopInstance(_wind);
        StopInstance(_warning);
        StopInstance(_gun);
        StopInstance(_launch);
        StopInstance(_hit);
        StopInstance(_explosion);
        StopInstance(_radio);
        _gunCooldown = 0.0;
        _wasRwrAlert = false;
        _wasLaunch = false;
        _wasHit = false;
        _wasKill = false;
        _wasRadio = false;
    }

    private static void StopInstance(DynamicSoundEffectInstance instance)
    {
        if (instance.IsDisposed)
        {
            return;
        }

        instance.Stop();
        // Drain any queued buffers by re-submitting nothing: Stop() halts playback;
        // pending buffers are discarded on the next Play/Submit cycle. There is no
        // Clear() on MonoGame's DynamicSoundEffectInstance, so we rely on Stop().
    }

    public void Dispose()
    {
        StopAll();
        _engine.Dispose();
        _wind.Dispose();
        _warning.Dispose();
        _gun.Dispose();
        _launch.Dispose();
        _hit.Dispose();
        _explosion.Dispose();
        _radio.Dispose();
    }

    private static void PrimeLoop(DynamicSoundEffectInstance instance, byte[] buffer)
    {
        if (instance.State == SoundState.Playing)
        {
            instance.Stop();
        }

        // Queue a couple of buffers so the loop has runway before the first frame tick.
        instance.SubmitBuffer(buffer);
        instance.SubmitBuffer(buffer);
    }

    private static void KeepLooping(DynamicSoundEffectInstance instance, byte[] buffer)
    {
        // Top up so the instance never starves (it plays submitted buffers in order).
        while (instance.PendingBufferCount < 2)
        {
            instance.SubmitBuffer(buffer);
        }
    }

    private static void PlayOneShot(DynamicSoundEffectInstance instance, byte[] buffer, float volume)
    {
        // Don't dogpile the same one-shot every frame while its cue is still active; let an
        // in-flight transient finish, except the gun which is cadence-gated by the caller.
        if (instance.PendingBufferCount > 1)
        {
            return;
        }

        instance.Volume = Math.Clamp(volume, 0.0f, 1.0f);
        instance.SubmitBuffer(buffer);
        if (instance.State != SoundState.Playing)
        {
            instance.Play();
        }
    }

    private static byte[] ToBytes(short[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        return bytes;
    }
}
