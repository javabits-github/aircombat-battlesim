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

    // The engine bed (Track A): the jet's roar + whine pair and the prop bed. The level
    // constants are the buffers' raw peak (the mixer's per-layer gain curves scale them at
    // playback); the noise beds peak-normalize, so the balance between beds is the weights'
    // job, not the filters'.
    private const double RoarCutoffHz = 140.0;     // the roar's low-pass (one pole, applied twice)
    private const double RoarUndulationHz = 4.0;   // the combustion-instability wobble (whole cycles per second -> loopable)
    private const double RoarUndulation = 0.18;    // its depth (fraction of the bed's level)
    private const double RoarLevel = 0.5;          // the roar's peak level
    private const double WhineLevel = 0.4;         // the whine's peak level
    private const double PropBodyHz = 100.0;        // the prop drone's fundamental (a 50 Hz sub rides under it)
    private const double PropChopHz = 12.0;         // the propeller's chop rate (whole cycles per second -> loopable)
    private const double PropChopFloor = 0.2;       // the chop envelope's floor ...
    private const double PropChopDepth = 0.8;       // ... and depth (a sin-squared envelope spans 0.2..1.0 - a deep "putt-putt")
    private const double PropChopCutoffHz = 400.0;  // the chop noise's low-pass
    private const double PropRoughCutoffHz = 900.0; // the exhaust-roughness noise's low-pass
    private const double PropLevel = 0.45;          // the prop bed's peak level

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
    /// The jet engine's low body (Track A): deterministic noise low-passed into a ~50-250 Hz
    /// rumble with a slow combustion-instability wobble. Loop this buffer and drive pitch/volume
    /// from throttle + afterburner at playback (the reactive layer - the buffer itself is a
    /// neutral, loopable timbre). Paired with <see cref="EngineWhine"/>: the roar is the
    /// combustion body, the whine the turbine character.
    /// </summary>
    public static short[] EngineRoar(int sampleRate = DefaultSampleRate, double durationSeconds = 1.0, int seed = 0x524F4152)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var bed = LoopedNoise(sampleRate, count, FadeFor(sampleRate, count), seed, RoarCutoffHz);

        // Combustion instability: a slow amplitude undulation. Whole cycles per second at the
        // default one-second block, so the loop stays seamless.
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            bed[i] *= 1.0 + RoarUndulation * Math.Sin(TwoPi * RoarUndulationHz * t);
        }

        NormalizeToPeak(bed, RoarLevel);
        return ToShorts(bed);
    }

    /// <summary>
    /// The jet engine's turbine character (Track A): the blade-passing tone - a ~2 kHz harmonic
    /// stack with a fast AM "buzz". Exactly one loopable cycle (the harmonics are zero-phase, so
    /// the cycle closes on zero); the bridge plays it at a rate that scales with RPM, so the
    /// whine rises and grows with power while the roar barely moves.
    /// </summary>
    public static short[] EngineWhine(int sampleRate = DefaultSampleRate, double frequencyHz = 2000.0)
    {
        Validate(sampleRate, frequencyHz);
        var samples = SamplesForOneCycle(sampleRate, frequencyHz);
        var raw = new double[samples];
        for (var i = 0; i < samples; i++)
        {
            var phi = TwoPi * i / samples;
            var tone = Math.Sin(phi) + 0.30 * Math.Sin(2.0 * phi) + 0.12 * Math.Sin(3.0 * phi);
            var buzz = 1.0 + 0.12 * Math.Sin(3.0 * phi);
            raw[i] = tone * buzz;
        }

        NormalizeToPeak(raw, WhineLevel);
        return ToShorts(raw);
    }

    /// <summary>
    /// The WWII piston + propeller bed (Track A, D3): the low drone lineage of the old engine
    /// hum (a 100 Hz saw/triangle body over a 50 Hz sub) plus a deep ~12 Hz amplitude chop - the
    /// piston-firing/blade-passing "putt-putt", baked into the timbre (the chop is the character,
    /// not a playback parameter) - and a touch of exhaust roughness. Loop it and drive pitch/
    /// volume from RPM at playback. The bridge picks this bed over the jet pair from the
    /// airframe's existing <c>Propeller</c> field.
    /// </summary>
    public static short[] EngineProp(int sampleRate = DefaultSampleRate, double durationSeconds = 1.0, int seed = 0x50524F50)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var fade = FadeFor(sampleRate, count);
        var chop = LoopedNoise(sampleRate, count, fade, seed, PropChopCutoffHz);
        var rough = LoopedNoise(sampleRate, count, fade, seed + 7777, PropRoughCutoffHz);
        var bed = new double[count];
        for (var i = 0; i < count; i++)
        {
            var t = (double)i / sampleRate;
            var phase = t * PropBodyHz; // whole cycles per second at the default block
            var saw = 2.0 * (phase % 1.0) - 1.0;
            var body = 0.30 * Math.Sin(TwoPi * 0.5 * PropBodyHz * t)
                     + 0.40 * saw
                     + 0.30 * (2.0 * Math.Abs(saw) - 1.0);
            var s = Math.Sin(Math.PI * PropChopHz * t);
            var env = PropChopFloor + PropChopDepth * s * s; // 0.2..1.0, whole chop cycles -> loopable
            bed[i] = (body * 0.6 + chop[i] * 0.35 + rough[i] * 0.10) * env;
        }

        NormalizeToPeak(bed, PropLevel);
        return ToShorts(bed);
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

    /// <summary>The crossfade length for a noise loop block: ~50 ms, capped at a quarter of the block.</summary>
    private static int FadeFor(int sampleRate, int count)
    {
        return Math.Min(count / 4, sampleRate / 20);
    }

    /// <summary>
    /// A loopable low-passed noise block: <paramref name="count"/> + <paramref name="fade"/>
    /// samples are generated and the extra tail crossfaded into the head, so the loop point is
    /// seamless with no silence dip (a fade-to-zero edge would throb once per loop on a loud
    /// bed). The low-pass is one pole at <paramref name="cutoffHz"/>, alpha from the RC constant.
    /// </summary>
    private static double[] LoopedNoise(int sampleRate, int count, int fade, int seed, double cutoffHz)
    {
        var alpha = 1.0 - Math.Exp(-TwoPi * cutoffHz / sampleRate);
        var rng = (uint)seed;
        var generated = new double[count + fade];
        double y = 0.0;
        for (var i = 0; i < generated.Length; i++)
        {
            rng = rng * 1664525u + 1013904223u;
            var white = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0; // -1..1
            y += (white - y) * alpha;
            generated[i] = y;
        }

        var block = new double[count];
        for (var i = 0; i < count; i++)
        {
            if (i < fade)
            {
                var w = (double)i / fade;
                block[i] = generated[i] * w + generated[i + count] * (1.0 - w);
            }
            else
            {
                block[i] = generated[i];
            }
        }

        return block;
    }

    /// <summary>Scales a float block so its loudest sample lands at <paramref name="level"/>.</summary>
    private static void NormalizeToPeak(double[] buffer, double level)
    {
        var peak = 0.0;
        foreach (var s in buffer)
        {
            peak = Math.Max(peak, Math.Abs(s));
        }

        if (peak <= 0.0)
        {
            return;
        }

        var scale = level / peak;
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] *= scale;
        }
    }

    private static short[] ToShorts(double[] buffer)
    {
        var samples = new short[buffer.Length];
        for (var i = 0; i < buffer.Length; i++)
        {
            samples[i] = ToSample(buffer[i]);
        }

        return samples;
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
