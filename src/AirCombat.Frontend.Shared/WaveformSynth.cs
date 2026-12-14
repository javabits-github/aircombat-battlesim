namespace AirCombat.Frontend.Shared;

/// <summary>
/// Procedural 16-bit mono PCM synthesis (W3  -  <c>frontend-shared-core.md</c>): deterministic
/// waveform buffers for the cockpit's audio cues (engine, wind, gun, launch/whoosh, explosion,
/// hit, warning). Pure math, no platform audio types  -  the Windows bridge plays the buffers
/// through MonoGame/XAudio2 and the iOS bridge through its own mixer; the synth itself is
/// CI-tested once here.
///
/// <para>The buffers are plain <c>short[]</c> samples (16-bit signed PCM, mono). One-shot cues
/// return a buffer sized to the sound's duration; looping cues (engine, wind) return one
/// seamlessly-loopable period/block the bridge loops and pitches/volumes at playback. Every
/// method is deterministic for a given sample rate and parameters.</para>
/// </summary>
public static class WaveformSynth
{
    /// <summary>Default sample rate (Hz)  -  CD-quality mono, friendly to both XAudio2 and AVAudio.</summary>
    public const int DefaultSampleRate = 44100;

    private const double TwoPi = 2.0 * Math.PI;

    /// <summary>Clamps a normalized amplitude (-1..1) to a 16-bit PCM sample.</summary>
    public static short ToSample(double value)
    {
        var clamped = Math.Clamp(value, -1.0, 1.0);
        var scaled = clamped < 0 ? clamped * 32768.0 : clamped * 32767.0;
        return (short)Math.Round(scaled);
    }

    /// <summary>
    /// A loopable engine layer: a low saw/triangle mix whose character reads as a turbine hum.
    /// Loop this buffer and drive pitch/volume from throttle + afterburner at playback (the
    /// reactive layer  -  the buffer itself is a neutral, loopable timbre).
    /// </summary>
    public static short[] Engine(int sampleRate = DefaultSampleRate, double frequencyHz = 110.0)
    {
        Validate(sampleRate, frequencyHz);
        var samples = SamplesForOneCycle(sampleRate, frequencyHz);
        var buffer = new short[samples];
        for (var i = 0; i < samples; i++)
        {
            var t = (double)i / samples; // 0..1 over one cycle
            var saw = 2.0 * t - 1.0;
            var tri = 2.0 * Math.Abs(saw) - 1.0;
            // A warm hum: mostly triangle, a little saw for edge, softened.
            buffer[i] = ToSample((tri * 0.75 + saw * 0.25) * 0.55);
        }

        return buffer;
    }

    /// <summary>
    /// A loopable wind/air-rush layer: deterministic white noise shaped to a soft hiss. Loop it
    /// and drive volume from airspeed at playback.
    /// </summary>
    public static short[] Wind(int sampleRate = DefaultSampleRate, double durationSeconds = 0.5, int seed = 0x57494E44)
    {
        Validate(sampleRate, 1.0);
        if (durationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        }

        var count = Math.Max(1, (int)(sampleRate * durationSeconds));
        var buffer = new short[count];
        var rng = (uint)seed;
        double prev = 0.0;
        for (var i = 0; i < count; i++)
        {
            // Deterministic LCG noise, then a simple one-pole low-pass to soften it into a hiss.
            rng = rng * 1664525u + 1013904223u;
            var white = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0; // -1..1
            prev += (white - prev) * 0.25;
            buffer[i] = ToSample(prev * 0.6);
        }

        // Ease the edges so the loop doesn't click.
        ApplyEdgeFade(buffer, Math.Min(count / 10, sampleRate / 100));
        return buffer;
    }

    /// <summary>A short gun/burst transient: a noisy crack with a fast decay (one trigger pull's worth).</summary>
    public static short[] Gun(int sampleRate = DefaultSampleRate, double durationSeconds = 0.08, int seed = 0x47554E31)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var buffer = new short[count];
        var rng = (uint)seed;
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / count;
            var env = Math.Pow(1.0 - t, 3.0); // fast decay
            rng = rng * 1664525u + 1013904223u;
            var white = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0;
            // A bit of body under the crack.
            var body = Math.Sin(TwoPi * 90.0 * i / sampleRate);
            buffer[i] = ToSample((white * 0.75 + body * 0.25) * env * 0.8);
        }

        return buffer;
    }

    /// <summary>A missile-launch whoosh: a rising, noisy sweep.</summary>
    public static short[] Launch(int sampleRate = DefaultSampleRate, double durationSeconds = 0.35, int seed = 0x4C4E4348)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var buffer = new short[count];
        var rng = (uint)seed;
        double phase = 0.0;
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / count;
            var freq = 180.0 + 520.0 * t; // rising sweep
            phase += TwoPi * freq / sampleRate;
            rng = rng * 1664525u + 1013904223u;
            var white = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0;
            var tone = Math.Sin(phase);
            var env = Math.Sin(Math.PI * t); // swell then fade
            buffer[i] = ToSample((tone * 0.45 + white * 0.55) * env * 0.75);
        }

        return buffer;
    }

    /// <summary>An explosion/kill boom: a low thump rolling into noise, decaying slowly.</summary>
    public static short[] Explosion(int sampleRate = DefaultSampleRate, double durationSeconds = 0.7, int seed = 0x424F4F4D)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var buffer = new short[count];
        var rng = (uint)seed;
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / count;
            var env = Math.Pow(1.0 - t, 2.2);
            var low = Math.Sin(TwoPi * 55.0 * i / sampleRate) * 0.6
                      + Math.Sin(TwoPi * 38.0 * i / sampleRate) * 0.4;
            rng = rng * 1664525u + 1013904223u;
            var white = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0;
            buffer[i] = ToSample((low * (0.7 * (1.0 - t) + 0.1) + white * 0.35) * env * 0.9);
        }

        return buffer;
    }

    /// <summary>A hit thump: a short, dull impact (less drama than a kill).</summary>
    public static short[] Hit(int sampleRate = DefaultSampleRate, double durationSeconds = 0.18, int seed = 0x48495421)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var buffer = new short[count];
        var rng = (uint)seed;
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / count;
            var env = Math.Pow(1.0 - t, 2.8);
            var body = Math.Sin(TwoPi * 120.0 * i / sampleRate);
            rng = rng * 1664525u + 1013904223u;
            var white = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0;
            buffer[i] = ToSample((body * 0.55 + white * 0.45) * env * 0.75);
        }

        return buffer;
    }

    /// <summary>
    /// A warning beep/tone (RWR/lock): a clean, attention-grabbing pulse. Loop or repeat it at
    /// playback to set the urgency (lock-tone tempo is a playback concern).
    /// </summary>
    public static short[] WarningTone(int sampleRate = DefaultSampleRate, double frequencyHz = 880.0, double durationSeconds = 0.12)
    {
        Validate(sampleRate, frequencyHz);
        var count = CountForDuration(sampleRate, durationSeconds);
        var buffer = new short[count];
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / count;
            // A square-ish tone (odd harmonics) with a quick attack/decay to avoid clicks.
            var phase = TwoPi * frequencyHz * i / sampleRate;
            var tone = Math.Sin(phase) * 0.7 + Math.Sin(3.0 * phase) * 0.2 + Math.Sin(5.0 * phase) * 0.1;
            var attack = Math.Min(1.0, i / (sampleRate * 0.005));
            var release = Math.Min(1.0, (count - 1 - i) / (sampleRate * 0.01));
            buffer[i] = ToSample(tone * attack * release * 0.45);
        }

        return buffer;
    }

    /// <summary>Fades the first/last <paramref name="samples"/> of a buffer to silence (click-free loop edges).</summary>
    public static void ApplyEdgeFade(short[] buffer, int samples)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (samples <= 0)
        {
            return;
        }

        samples = Math.Min(samples, buffer.Length / 2);
        for (var i = 0; i < samples; i++)
        {
            var g = (double)i / samples;
            buffer[i] = (short)Math.Round(buffer[i] * g);
            var j = buffer.Length - 1 - i;
            buffer[j] = (short)Math.Round(buffer[j] * g);
        }
    }

    private static int SamplesForOneCycle(int sampleRate, double frequencyHz)
    {
        // At least a few hundred samples so the loop is smooth, and a whole number of samples
        // that approximates one cycle closely (round to the nearest sample).
        var one = Math.Max(1, (int)Math.Round(sampleRate / frequencyHz));
        return one;
    }

    private static int CountForDuration(int sampleRate, double durationSeconds)
    {
        if (durationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        }

        return Math.Max(1, (int)Math.Round(sampleRate * durationSeconds));
    }

    private static void Validate(int sampleRate, double frequencyHz)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        if (double.IsNaN(frequencyHz) || double.IsInfinity(frequencyHz) || frequencyHz <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(frequencyHz));
        }
    }
}
