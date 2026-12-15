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
    private const double RoarCutoffHz = 140.0;     // the roar's low-pass (one pole, applied RoarPoles times)
    private const int RoarPoles = 2;               // cascaded one-poles: a single 6 dB/oct pole leaves too much hiss above the band
    private const double RoarWanderCutoffHz = 2.0; // the amplitude wander's one-pole (slow drift - no pulse for the ear to lock onto)
    private const double RoarWanderDepth = 0.06;   // the wander's depth (fraction of the bed's level)
    private const int RoarWanderSeedDelta = 7331;  // the wander's own LCG stream (distinct from the bed's)
    private const double RoarLevel = 0.5;          // the roar's peak level
    private const double WhineLevel = 0.4;         // the whine's peak level
    private const double PropBodyHz = 100.0;        // the prop drone's fundamental (a 50 Hz sub rides under it)
    private const double PropChopHz = 8.0;          // the propeller's chop rate (whole cycles per second -> loopable; hand-verification: 12 Hz read too fast, the bridge's rate scaling put the perceived chug at 10-16 Hz)
    private const double PropChopFloor = 0.2;       // the chop envelope's floor ...
    private const double PropChopDepth = 0.8;       // ... and depth (a sin-squared envelope spans 0.2..1.0 - a deep "putt-putt")
    private const double PropChopCutoffHz = 400.0;  // the chop noise's low-pass
    private const double PropRoughCutoffHz = 600.0;  // the exhaust rasp's low-pass (throaty, not hissy)
    private const double PropLevel = 0.45;          // the prop bed's peak level
    private const double WindCutoffHz = 2000.0;     // the wind hiss's one-pole (the old fixed 0.25 alpha's equivalent at 44.1 kHz; RC-derived so the timbre follows the sample rate)

    /// <summary>Clamps a normalized amplitude (-1..1) to a 16-bit PCM sample.</summary>
    public static short ToSample(double value)
    {
        var clamped = Math.Clamp(value, -1.0, 1.0);
        var scaled = clamped < 0 ? clamped * 32768.0 : clamped * 32767.0;
        return (short)Math.Round(scaled);
    }

    /// <summary>
    /// The jet engine's low body (Track A): deterministic noise low-passed into a ~50-250 Hz
    /// rumble with a slow, non-rhythmic amplitude wander (combustion texture). Loop this buffer
    /// and drive pitch/volume from throttle + afterburner at playback (the reactive layer - the
    /// buffer itself is a neutral, loopable timbre). Paired with <see cref="EngineWhine"/>: the
    /// roar is the combustion body, the whine the turbine character.
    /// </summary>
    public static short[] EngineRoar(int sampleRate = DefaultSampleRate, double durationSeconds = 1.0, int seed = 0x524F4152)
    {
        Validate(sampleRate, 1.0);
        var count = CountForDuration(sampleRate, durationSeconds);
        var fade = FadeFor(sampleRate, count);
        var bed = LoopedNoise(sampleRate, count, fade, seed, RoarCutoffHz, RoarPoles);

        // Combustion texture: a slow, NON-rhythmic amplitude wander - heavily low-passed noise
        // mapped to a gentle gain band. Hand-verification (2026-12-14) killed the first pass's
        // periodic 4 Hz sine undulation: a regular pulse on a low bed reads as a "choo-choo"
        // rhythm, not engine texture - noise-driven wander has nothing regular to lock onto.
        var wander = LoopedNoise(sampleRate, count, fade, seed + RoarWanderSeedDelta, RoarWanderCutoffHz);
        var lo = double.MaxValue;
        var hi = double.MinValue;
        foreach (var s in wander)
        {
            lo = Math.Min(lo, s);
            hi = Math.Max(hi, s);
        }

        var mid = 0.5 * (lo + hi);
        var span = 0.5 * (hi - lo);
        if (span > 0.0)
        {
            for (var i = 0; i < count; i++)
            {
                bed[i] *= 1.0 + RoarWanderDepth * (wander[i] - mid) / span;
            }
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
    /// hum (a 100 Hz saw/triangle body over a 50 Hz sub, with a 200/300 Hz throat) plus a deep
    /// ~12 Hz amplitude chop - the piston-firing/blade-passing "putt-putt", baked into the timbre
    /// (the chop is the character, not a playback parameter) - and an exhaust rasp (hand-
    /// verification: the throat harmonics + the rasp are what make it read throaty rather than
    /// clean). Loop it and drive pitch/volume from RPM at playback. The bridge picks this bed over
    /// the jet pair from the airframe's existing <c>Propeller</c> field.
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
            var body = 0.28 * Math.Sin(TwoPi * 0.5 * PropBodyHz * t)   // the 50 Hz sub
                     + 0.40 * saw                                       // the 100 Hz harmonic stack
                     + 0.24 * (2.0 * Math.Abs(saw) - 1.0)              // ... and the triangle's warmth
                     + 0.18 * Math.Sin(TwoPi * 2.0 * PropBodyHz * t)   // the throat: 200 Hz
                     + 0.10 * Math.Sin(TwoPi * 3.0 * PropBodyHz * t);  // ... and 300 Hz
            var s = Math.Sin(Math.PI * PropChopHz * t);
            var env = PropChopFloor + PropChopDepth * s * s; // 0.2..1.0, whole chop cycles -> loopable
            bed[i] = (body * 0.55 + chop[i] * 0.40 + rough[i] * 0.20) * env;
        }

        NormalizeToPeak(bed, PropLevel);
        return ToShorts(bed);
    }

    /// <summary>
    /// A loopable wind/air-rush layer: deterministic white noise shaped to a soft hiss. Loop it
    /// and drive volume from airspeed at playback. The loop is crossfade-shaped (the
    /// <c>LoopedNoise</c> pattern, power-preserving) - the old fade-to-zero edges dropped the
    /// layer toward silence once per loop, a periodic "chuff" the ear reads as a rhythm
    /// (hand-verification, 2026-12-14). The cutoff is RC-derived, so the timbre is
    /// sample-rate-consistent (the old fixed-alpha filter was not).
    /// </summary>
    public static short[] Wind(int sampleRate = DefaultSampleRate, double durationSeconds = 0.5, int seed = 0x57494E44)
    {
        Validate(sampleRate, 1.0);
        if (durationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        }

        var count = Math.Max(1, (int)(sampleRate * durationSeconds));
        var fade = FadeFor(sampleRate, count);
        var block = LoopedNoise(sampleRate, count, fade, seed, WindCutoffHz);
        var buffer = new short[count];
        for (var i = 0; i < count; i++)
        {
            buffer[i] = ToSample(block[i] * 0.6);
        }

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
    /// bed). The crossfade is power-preserving: blending two independent noise realizations
    /// halves the power at w=0.5, so the blend is divided by its own RMS factor
    /// (sqrt(w^2 + (1-w)^2)) - without that, every block carries a once-per-loop amplitude
    /// dip in the fade region (hand-verification, 2026-12-14: the wind's edge-fade chuff, and
    /// the noise beds' residual swing, both traced to it). The low-pass is
    /// <paramref name="poles"/> cascaded one poles at <paramref name="cutoffHz"/>, alpha from
    /// the RC constant.
    /// </summary>
    private static double[] LoopedNoise(int sampleRate, int count, int fade, int seed, double cutoffHz, int poles = 1)
    {
        var alpha = 1.0 - Math.Exp(-TwoPi * cutoffHz / sampleRate);
        var rng = (uint)seed;
        var generated = new double[count + fade];
        var state = new double[poles];
        for (var i = 0; i < generated.Length; i++)
        {
            rng = rng * 1664525u + 1013904223u;
            var input = ((rng >> 9) / (double)(1u << 23) * 2.0) - 1.0; // -1..1
            for (var p = 0; p < poles; p++)
            {
                state[p] += (input - state[p]) * alpha;
                input = state[p];
            }

            generated[i] = input;
        }

        var block = new double[count];
        for (var i = 0; i < count; i++)
        {
            if (i < fade)
            {
                var w = (double)i / fade;
                var norm = Math.Sqrt(w * w + (1.0 - w) * (1.0 - w)); // the blend's RMS factor
                block[i] = (generated[i] * w + generated[i + count] * (1.0 - w)) / norm;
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
