namespace AirCombat.Frontend.Shared;

/// <summary>
/// The cockpit's audio layers (W3's endpoint-selection follow-up): the looped beds the reactive
/// layers ride (the engine bed - the jet's roar + whine pair or the prop bed, picked per airframe
/// - wind, and the RWR warning) and the five one-shot transients (the gun crack, a launch, a hit,
/// a kill/crash explosion, the radio blip). The kind is part
/// of the contract: loops resample + wrap, one-shots play once and retire -
/// <see cref="CockpitMixer.LoadLoop"/> and <see cref="CockpitMixer.LoadOneShot"/> enforce it.
/// </summary>
public enum CockpitAudioLayer
{
    // --- Looped beds ----------------------------------------------------------------------------

    /// <summary>The jet engine's low roar (rate + gain follow throttle / afterburner; the
    /// combustion body of the jet bed).</summary>
    EngineRoar,

    /// <summary>The jet engine's turbine whine (rate scales with RPM, gain with power; the
    /// blade-passing character of the jet bed - silent under a propeller airframe).</summary>
    EngineWhine,

    /// <summary>The propeller engine bed (rate + gain follow RPM; the whole engine under a
    /// propeller airframe - the jet pair is silent instead).</summary>
    EngineProp,

    /// <summary>The wind hiss (rate + gain follow airspeed).</summary>
    Wind,

    /// <summary>The RWR warning bed (gated by gain: silent while the RWR is clear).</summary>
    Warning,

    // --- One-shot transients ----------------------------------------------------------------------

    /// <summary>The gun crack (retriggered at a cadence while the trigger is held).</summary>
    Gun,

    /// <summary>A missile-launch whoosh.</summary>
    Launch,

    /// <summary>A weapon-hit confirmation.</summary>
    Hit,

    /// <summary>A kill/crash explosion.</summary>
    Explosion,

    /// <summary>A radio-chatter blip.</summary>
    Radio,
}

/// <summary>
/// The cockpit's mixer (W3's endpoint-selection follow-up): the DSP half of the audio bridge -
/// looped layers with resampling (the rate is the pitch: 1.0 = native, &gt;1 = up) and per-layer
/// gain, one-shot transients that play once and retire (a retrigger while one is in flight is
/// skipped - the "don't dogpile" rule the old per-instance bridge had), summed and clamped to
/// 16-bit PCM. Pure math, zero dependencies: the platform half owns the device + the clock (a
/// WASAPI <c>IWaveProvider</c> adapter calls <see cref="Read"/>; an iOS bridge would call the
/// same core), so the mix is unit-tested once here - the WaveformSynth split (synthesis shared,
/// plumbing platform).
///
/// <para><b>Threading:</b> the platform half pulls <see cref="Read"/> on its audio thread while
/// the game thread drives the parameters; every entry point takes the same lock, so the mix is
/// always coherent. The lock is uncontended in practice (reads happen a few times a second at
/// the bridge's latency buffer; parameter writes are one call per layer per frame).</para>
/// </summary>
public sealed class CockpitMixer
{
    private const double MaxLoopRate = 8.0; // a rate beyond this is a caller bug, not a pitch

    private readonly object _gate = new();
    private readonly Layer[] _layers;
    private float[] _scratch = [];

    /// <summary>The output sample rate (Hz) - the mix's clock, matching the synth buffers.</summary>
    public int SampleRate { get; }

    public CockpitMixer(int sampleRate)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        SampleRate = sampleRate;
        _layers = new Layer[Enum.GetValues<CockpitAudioLayer>().Length];
        for (var i = 0; i < _layers.Length; i++)
        {
            _layers[i] = new Layer();
        }
    }

    /// <summary>Loads a looped layer's PCM (the engine beds / wind / warning). Replaces any prior source;
    /// the layer starts at rate 1.0, gain 0 (the frame driver sets both every frame). Throws
    /// <see cref="ArgumentException"/> when the layer is not a loop.</summary>
    public void LoadLoop(CockpitAudioLayer layer, short[] pcm) => Load(layer, pcm, isLoop: true);

    /// <summary>Loads a one-shot layer's PCM (gun / launch / hit / explosion / radio). Throws
    /// <see cref="ArgumentException"/> when the layer is not a one-shot.</summary>
    public void LoadOneShot(CockpitAudioLayer layer, short[] pcm) => Load(layer, pcm, isLoop: false);

    /// <summary>Sets a looped layer's rate (playback rate - the pitch; 1.0 = native, clamped to
    /// 0..<see cref="MaxLoopRate"/> with NaN/Infinity rejected) and gain (0..1, clamped). Throws
    /// <see cref="ArgumentException"/> when the layer is not a loop.</summary>
    public void SetLoopParameters(CockpitAudioLayer layer, double rate, float gain)
    {
        RequireLoop(layer);
        if (double.IsNaN(rate) || double.IsInfinity(rate) || rate < 0.0 || rate > MaxLoopRate)
        {
            throw new ArgumentOutOfRangeException(nameof(rate), rate, $"the loop rate must be 0..{MaxLoopRate}.");
        }

        lock (_gate)
        {
            var target = _layers[(int)layer];
            target.Rate = rate;
            target.Gain = Math.Clamp(gain, 0.0f, 1.0f);
        }
    }

    /// <summary>Fires a one-shot at <paramref name="gain"/> (0..1, clamped). Returns false - and
    /// changes nothing - when the layer has no PCM loaded or one is already in flight (the
    /// dogpile guard: the caller's cadence gate decides when a retrigger is allowed, the mixer
    /// never overlaps a layer with itself). Throws <see cref="ArgumentException"/> when the layer
    /// is not a one-shot.</summary>
    public bool TriggerOneShot(CockpitAudioLayer layer, float gain)
    {
        RequireOneShot(layer);
        lock (_gate)
        {
            var target = _layers[(int)layer];
            if (target.Pcm is null || target.Active)
            {
                return false;
            }

            target.Active = true;
            target.Position = 0.0;
            target.Gain = Math.Clamp(gain, 0.0f, 1.0f);
            return true;
        }
    }

    /// <summary>Resets the playback state (loop phases, one-shot positions + the in-flight flags)
    /// - the bridge calls it on start / stop so a resumed battle begins clean. Gains, rates and
    /// the loaded PCM are kept (the frame driver rewrites them).</summary>
    public void Reset()
    {
        lock (_gate)
        {
            foreach (var layer in _layers)
            {
                layer.Phase = 0.0;
                layer.Position = 0.0;
                layer.Active = false;
            }
        }
    }

    /// <summary>Fills <paramref name="count"/> bytes of 16-bit little-endian mono PCM starting at
    /// <paramref name="offset"/>: every looped layer resampled + gain-scaled and summed, every
    /// in-flight one-shot mixed in, the total clamped to a 16-bit sample (the same clamp the
    /// synth uses - overlapping full-scale layers cannot overflow). Returns the byte count
    /// written (an odd <paramref name="count"/> is trimmed to a whole 16-bit frame).</summary>
    public int Read(byte[] buffer, int offset, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset + count > buffer.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "the range exceeds the buffer.");
        }

        count -= count % 2; // 16-bit frames only
        var samples = count / 2;
        var span = buffer.AsSpan(offset, count);

        lock (_gate)
        {
            if (_scratch.Length < samples)
            {
                _scratch = new float[samples];
            }

            Array.Clear(_scratch, 0, samples);
            MixLoops(samples);
            MixOneShots(samples);

            for (var i = 0; i < samples; i++)
            {
                var value = WaveformSynth.ToSample(_scratch[i]);
                span[i * 2] = (byte)(value & 0xFF);
                span[i * 2 + 1] = (byte)(value >> 8); // little-endian (the WASAPI PCM format)
            }
        }

        return count;
    }

    private void MixLoops(int samples)
    {
        foreach (var layer in _layers)
        {
            var pcm = layer.Pcm;
            if (!layer.IsLoop || pcm is null || pcm.Length == 0 || layer.Gain == 0.0f)
            {
                continue; // no source, or silent this frame: skip the layer entirely
            }

            var n = pcm.Length;
            var scale = layer.Gain / 32768.0; // decode to normalized amplitude (the synth's convention)
            for (var i = 0; i < samples; i++)
            {
                var index = (int)layer.Phase;
                var fraction = (float)(layer.Phase - index);
                var next = index + 1 >= n ? 0 : index + 1; // the loop wraps
                _scratch[i] += (float)((pcm[index] * (1.0 - fraction) + pcm[next] * fraction) * scale);
                layer.Phase += layer.Rate;
                if (layer.Phase >= n)
                {
                    layer.Phase %= n;
                }
            }
        }
    }

    private void MixOneShots(int samples)
    {
        foreach (var layer in _layers)
        {
            var pcm = layer.Pcm;
            if (layer.IsLoop || !layer.Active || pcm is null || pcm.Length == 0)
            {
                continue;
            }

            var n = pcm.Length;
            var scale = layer.Gain / 32768.0; // decode to normalized amplitude (the synth's convention)
            for (var i = 0; i < samples; i++)
            {
                var index = (int)layer.Position;
                if (index >= n)
                {
                    layer.Active = false; // the transient retired mid-buffer
                    break;
                }

                var fraction = (float)(layer.Position - index);
                var next = index + 1 >= n ? n - 1 : index + 1; // hold the last sample, never wrap
                _scratch[i] += (float)((pcm[index] * (1.0 - fraction) + pcm[next] * fraction) * scale);
                layer.Position += 1.0; // one-shots play at native rate
                if (layer.Position >= n)
                {
                    layer.Active = false;
                }
            }
        }
    }

    private void Load(CockpitAudioLayer layer, short[] pcm, bool isLoop)
    {
        ArgumentNullException.ThrowIfNull(pcm);
        if (pcm.Length == 0)
        {
            throw new ArgumentException("the layer PCM is empty.", nameof(pcm));
        }

        var kind = IsLoopLayer(layer);
        if (kind != isLoop)
        {
            throw new ArgumentException(
                $"{layer} is a {(isLoop ? "one-shot" : "looped")} layer, not a {(isLoop ? "loop" : "one-shot")}.",
                nameof(layer));
        }

        lock (_gate)
        {
            var target = _layers[(int)layer];
            target.Pcm = pcm;
            target.IsLoop = isLoop;
            target.Rate = 1.0;
            target.Gain = 0.0f;
            target.Phase = 0.0;
            target.Position = 0.0;
            target.Active = false;
        }
    }

    private static bool IsLoopLayer(CockpitAudioLayer layer) =>
        layer is CockpitAudioLayer.EngineRoar or CockpitAudioLayer.EngineWhine or CockpitAudioLayer.EngineProp
            or CockpitAudioLayer.Wind or CockpitAudioLayer.Warning;

    private static void RequireLoop(CockpitAudioLayer layer)
    {
        if (!IsLoopLayer(layer))
        {
            throw new ArgumentException($"{layer} is not a looped layer.", nameof(layer));
        }
    }

    private static void RequireOneShot(CockpitAudioLayer layer)
    {
        if (IsLoopLayer(layer))
        {
            throw new ArgumentException($"{layer} is not a one-shot layer.", nameof(layer));
        }
    }

    private sealed class Layer
    {
        public short[]? Pcm;
        public bool IsLoop;
        public double Rate = 1.0;
        public float Gain;
        public double Phase;    // loops: the read cursor into the PCM (wraps)
        public double Position; // one-shots: the playback cursor (retires at the end)
        public bool Active;     // one-shots: in flight
    }
}
