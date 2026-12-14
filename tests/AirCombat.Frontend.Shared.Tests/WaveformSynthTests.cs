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
    public void Engine_IsLoopableAndNonSilent()
    {
        var a = WaveformSynth.Engine(sampleRate: 8000, frequencyHz: 110.0);
        var b = WaveformSynth.Engine(sampleRate: 8000, frequencyHz: 110.0);

        Assert.Equal(a, b); // deterministic
        Assert.Equal(73, a.Length); // one cycle at 8000/110, rounded
        Assert.Contains(a, s => s != 0);
        Assert.All(a, s => Assert.InRange(s, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void Wind_IsDeterministic_AndFadesEdges()
    {
        var a = WaveformSynth.Wind(sampleRate: 8000, durationSeconds: 0.2, seed: 123);
        var b = WaveformSynth.Wind(sampleRate: 8000, durationSeconds: 0.2, seed: 123);
        var c = WaveformSynth.Wind(sampleRate: 8000, durationSeconds: 0.2, seed: 999);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(1600, a.Length);
        // Edge fade: the very first sample is attenuated to (near) silence.
        Assert.InRange(Math.Abs((int)a[0]), 0, Math.Abs((int)a[a.Length / 2]) + 50);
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
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.Engine(sampleRate: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => WaveformSynth.Engine(frequencyHz: 0));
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
}
