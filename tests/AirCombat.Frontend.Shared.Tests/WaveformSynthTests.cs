using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The procedural PCM synth (W3): deterministic, bounded, non-silent buffers for every cockpit
/// cue. These pin the math the Windows (XAudio2) and iOS bridges both play  -  no platform audio
/// types, just samples.
/// </summary>
public class WaveformSynthTests
{
    [Fact]
    public void EngineRoar_IsDeterministic_AndSeedShaped()
    {
        var a = WaveformSynth.EngineRoar(sampleRate: 8000, durationSeconds: 0.25, seed: 42);
        var b = WaveformSynth.EngineRoar(sampleRate: 8000, durationSeconds: 0.25, seed: 42);
        var c = WaveformSynth.EngineRoar(sampleRate: 8000, durationSeconds: 0.25, seed: 99);

        Assert.Equal(a, b); // deterministic
        Assert.NotEqual(a, c); // the seed shapes the noise bed
        Assert.Equal(2000, a.Length); // 0.25 s at 8 kHz
        Assert.Contains(a, s => Math.Abs((int)s) > 500); // audible, not silence
        Assert.All(a, s => Assert.InRange(s, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void EngineWhine_IsDeterministic_AndLoopsOneCycle()
    {
        var a = WaveformSynth.EngineWhine(sampleRate: 44100, frequencyHz: 2000.0);
        var b = WaveformSynth.EngineWhine(sampleRate: 44100, frequencyHz: 2000.0);

        Assert.Equal(a, b); // deterministic
        Assert.Equal(22, a.Length); // one cycle at 44100/2000, rounded
        Assert.Contains(a, s => Math.Abs((int)s) > 1000); // actually audible, not silence
        Assert.All(a, s => Assert.InRange(s, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void EngineWhine_DominantFrequencyIsHigh_NotAHum()
    {
        // The "not a WWII hum" pin: loop the one-cycle buffer many times (so the seam crossings
        // count too) and read the dominant frequency off the zero-crossing rate - it must sit
        // near the 2 kHz native, far above any engine-hum territory.
        var buf = WaveformSynth.EngineWhine(sampleRate: 44100, frequencyHz: 2000.0);
        var dominantHz = EquivalentToneHz(Repeat(buf, 16), 44100);
        Assert.InRange(dominantHz, 1500.0, 2600.0);
    }

    [Fact]
    public void EngineRoar_IsBassDominant_UnderTheWhine()
    {
        // The character pair, measured spectrally (zero-crossing rate is a tone proxy only - on
        // filtered noise the residual ripple overstates it): the roar keeps most of its energy
        // below 500 Hz (the combustion body), the whine keeps almost none (the turbine tone).
        var roar = WaveformSynth.EngineRoar(sampleRate: 44100, durationSeconds: 0.5);
        var whine = WaveformSynth.EngineWhine(sampleRate: 44100, frequencyHz: 2000.0);
        var roarLow = LowBandEnergyFraction(roar, 44100);
        var whineLow = LowBandEnergyFraction(whine, 44100);
        Assert.InRange(roarLow, 0.75, 1.0);
        Assert.InRange(whineLow, 0.0, 0.25);
        Assert.True(roarLow > whineLow);
    }

    [Fact]
    public void EngineProp_IsDeterministic_AndSeedShaped()
    {
        var a = WaveformSynth.EngineProp(sampleRate: 8000, durationSeconds: 0.25, seed: 7);
        var b = WaveformSynth.EngineProp(sampleRate: 8000, durationSeconds: 0.25, seed: 7);
        var c = WaveformSynth.EngineProp(sampleRate: 8000, durationSeconds: 0.25, seed: 88);

        Assert.Equal(a, b); // deterministic
        Assert.NotEqual(a, c); // the seed shapes the noise beds
        Assert.Equal(2000, a.Length); // 0.25 s at 8 kHz
        Assert.Contains(a, s => Math.Abs((int)s) > 500); // audible, not silence
        Assert.All(a, s => Assert.InRange(s, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void EngineProp_ChopsAudibly_AndStaysBassDominant()
    {
        // The prop's character, both halves: the ~8 Hz chop envelope really modulates the bed's
        // loudness (a windowed-RMS swing across the block - the window is deliberately well
        // inside one chop period so it can't average the envelope away), and the spectrum stays
        // bass-dominant (a prop drone, not a whine).
        var buf = WaveformSynth.EngineProp(sampleRate: 44100, durationSeconds: 1.0);
        var swing = WindowedRmsSwing(buf, 882); // 20 ms windows; the chop period is ~125 ms
        Assert.True(swing > 2.5, $"the chop should modulate loudness (measured {swing:F2}x)");
        Assert.InRange(LowBandEnergyFraction(buf, 44100), 0.6, 1.0);
    }

    [Fact]
    public void Wind_IsDeterministic_AndHasNoSeamDropout()
    {
        var a = WaveformSynth.Wind(sampleRate: 8000, durationSeconds: 0.2, seed: 123);
        var b = WaveformSynth.Wind(sampleRate: 8000, durationSeconds: 0.2, seed: 123);
        var c = WaveformSynth.Wind(sampleRate: 8000, durationSeconds: 0.2, seed: 999);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(1600, a.Length);
        Assert.Contains(a, s => Math.Abs((int)s) > 500); // audible, not silence

        // No seam dropout: the quietest 10 ms window must stay near the middle window's level.
        // The old fade-to-zero edges dropped the loop toward silence once per period (~54% -
        // a "choo-choo" chuff at the wind's playback rate, hand-verification 2026-12-14); the
        // power-preserving crossfade loop leaves only the hiss's own fluctuation (~0.85+).
        var ratio = QuietestToMiddleRms(a, 80); // 10 ms windows at 8 kHz
        Assert.True(ratio > 0.7, $"the loop must not dip at its seam (quietest/middle = {ratio:F2})");
    }

    [Fact]
    public void Gun_IsShortTransient_DecaysToSilence()
    {
        var buf = WaveformSynth.Gun(sampleRate: 8000, durationSeconds: 0.08);
        Assert.Equal(640, buf.Length);
        var startEnergy = Energy(buf, 0, 80);
        var endEnergy = Energy(buf, buf.Length - 80, 80);
        Assert.True(startEnergy > endEnergy * 4, "gun should decay fast");
    }

    [Fact]
    public void Launch_RisesThenFalls()
    {
        var buf = WaveformSynth.Launch(sampleRate: 8000, durationSeconds: 0.35);
        Assert.Equal(2800, buf.Length);
        // Swell envelope: middle louder than the first few samples.
        var head = Energy(buf, 0, 100);
        var mid = Energy(buf, buf.Length / 2, 100);
        Assert.True(mid > head);
    }

    [Fact]
    public void Explosion_IsLongerAndLouderThanHit()
    {
        var boom = WaveformSynth.Explosion(sampleRate: 8000, durationSeconds: 0.7);
        var hit = WaveformSynth.Hit(sampleRate: 8000, durationSeconds: 0.18);
        Assert.True(boom.Length > hit.Length);
        Assert.True(Peak(boom) >= Peak(hit));
    }

    [Fact]
    public void WarningTone_IsDeterministic_AndBounded()
    {
        var a = WaveformSynth.WarningTone(sampleRate: 8000, frequencyHz: 880.0, durationSeconds: 0.12);
        var b = WaveformSynth.WarningTone(sampleRate: 8000, frequencyHz: 880.0, durationSeconds: 0.12);
        Assert.Equal(a, b);
        Assert.Contains(a, s => Math.Abs((int)s) > 1000); // actually audible, not silence
        Assert.All(a, s => Assert.InRange(s, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void ToSample_Clamps()
    {
        Assert.Equal(short.MaxValue, WaveformSynth.ToSample(2.0));
        Assert.Equal(short.MinValue, WaveformSynth.ToSample(-2.0));
        Assert.Equal(0, WaveformSynth.ToSample(0.0));
    }

    [Fact]
    public void InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.EngineRoar(durationSeconds: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.EngineWhine(frequencyHz: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.EngineProp(durationSeconds: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.Gun(durationSeconds: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.WarningTone(frequencyHz: double.NaN));
    }

    private static double Energy(short[] buffer, int start, int count)
    {
        double sum = 0;
        for (var i = start; i < start + count && i < buffer.Length; i++)
        {
            sum += (double)buffer[i] * buffer[i];
        }

        return sum / count;
    }

    private static int Peak(short[] buffer)
    {
        var peak = 0;
        foreach (var s in buffer)
        {
            peak = Math.Max(peak, Math.Abs((int)s));
        }

        return peak;
    }

    private static short[] Repeat(short[] buffer, int times)
    {
        var looped = new short[buffer.Length * times];
        for (var i = 0; i < looped.Length; i++)
        {
            looped[i] = buffer[i % buffer.Length];
        }

        return looped;
    }

    private static double ZeroCrossingRate(short[] buffer)
    {
        var crossings = 0;
        for (var i = 0; i < buffer.Length - 1; i++)
        {
            if ((buffer[i] >= 0) != (buffer[i + 1] >= 0))
            {
                crossings++;
            }
        }

        return (double)crossings / Math.Max(1, buffer.Length - 1);
    }

    /// <summary>The zero-crossing rate read as a tone frequency (Hz) - a dominant-frequency proxy
    /// for clean tones only (on filtered noise the residual ripple overstates it).</summary>
    private static double EquivalentToneHz(short[] buffer, int sampleRate)
    {
        return ZeroCrossingRate(buffer) * sampleRate / 2.0;
    }

    /// <summary>The fraction of a buffer's energy below <paramref name="cutoffHz"/> (a one-pole
    /// analysis low-pass) - a simple spectral-character measure: bass beds keep most of it,
    /// tonal highs keep little.</summary>
    private static double LowBandEnergyFraction(short[] buffer, int sampleRate, double cutoffHz = 500.0)
    {
        var alpha = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / sampleRate);
        var total = 0.0;
        var passed = 0.0;
        double y = 0.0;
        foreach (var s in buffer)
        {
            var x = (double)s / 32768.0;
            y += (x - y) * alpha;
            total += x * x;
            passed += y * y;
        }

        return total > 0 ? passed / total : 0.0;
    }

    /// <summary>The quietest window's RMS relative to the middle window's - how much the buffer
    /// dips in its seam region (the old wind's fade-to-zero edges read ~0.5; a power-preserving
    /// crossfade loop reads ~0.85+, leaving only the noise's own fluctuation).</summary>
    private static double QuietestToMiddleRms(short[] buffer, int window)
    {
        var min = double.MaxValue;
        for (var s = 0; s + window <= buffer.Length; s += window)
        {
            var sum = 0.0;
            for (var i = s; i < s + window; i++)
            {
                sum += (double)buffer[i] * buffer[i];
            }

            var rms = Math.Sqrt(sum / window);
            min = Math.Min(min, rms);
        }

        var midStart = buffer.Length / 2 - window / 2;
        var midSum = 0.0;
        for (var i = midStart; i < midStart + window; i++)
        {
            midSum += (double)buffer[i] * buffer[i];
        }

        var mid = Math.Sqrt(midSum / window);
        return mid > 0 ? min / mid : 0.0;
    }

    /// <summary>The loudest-to-quietest windowed-RMS ratio across the buffer - how much the
    /// bed's loudness swings (the prop's chop envelope shows up here).</summary>
    private static double WindowedRmsSwing(short[] buffer, int window)
    {
        var max = double.MinValue;
        var min = double.MaxValue;
        for (var s = 0; s + window <= buffer.Length; s += window)
        {
            var sum = 0.0;
            for (var i = s; i < s + window; i++)
            {
                sum += (double)buffer[i] * buffer[i];
            }

            var rms = Math.Sqrt(sum / window);
            max = Math.Max(max, rms);
            min = Math.Min(min, rms);
        }

        return min > 0 ? max / min : double.PositiveInfinity;
    }
}
