using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The mixer (W3's endpoint-selection follow-up): the looped layers' resampling + gain, the
/// one-shots' play-once-then-retire lifecycle with the dogpile guard, the clamped sum, and the
/// reset the bridge drives on start / stop. Pure math - the platform half owns the device.
/// </summary>
public class CockpitMixerTests
{
    private const int Rate = 44100;

    private static short[] Ramp(int count, int step = 1000)
    {
        var pcm = new short[count];
        for (var i = 0; i < count; i++)
        {
            pcm[i] = (short)((i + 1) * step);
        }

        return pcm;
    }

    private static short[] ReadSamples(CockpitMixer mixer, int count)
    {
        var bytes = new byte[count * 2];
        var written = mixer.Read(bytes, 0, bytes.Length);
        Assert.Equal(bytes.Length, written);
        var samples = new short[count];
        for (var i = 0; i < count; i++)
        {
            samples[i] = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));
        }

        return samples;
    }

    private static CockpitMixer MixerWithLoop(short[] pcm, double rate = 1.0, float gain = 1.0f)
    {
        var mixer = new CockpitMixer(Rate);
        mixer.LoadLoop(CockpitAudioLayer.EngineRoar, pcm);
        mixer.SetLoopParameters(CockpitAudioLayer.EngineRoar, rate, gain);
        return mixer;
    }

    // --- Construction + validation ------------------------------------------------------------------

    [Fact]
    public void Constructor_RejectsANonPositiveSampleRate()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CockpitMixer(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CockpitMixer(-1));
    }

    [Fact]
    public void Read_IsSilence_WhenNothingIsLoaded()
    {
        var mixer = new CockpitMixer(Rate);

        Assert.All(ReadSamples(mixer, 16), s => Assert.Equal(0, s));
    }

    [Fact]
    public void Read_RejectsARangeOutsideTheBuffer()
    {
        var mixer = new CockpitMixer(Rate);
        var bytes = new byte[8];

        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Read(bytes, 4, 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.Read(bytes, -1, 2));
    }

    // --- The looped layers ---------------------------------------------------------------------------

    [Fact]
    public void Loop_AtRateOne_PassesThePcmThrough()
    {
        var pcm = Ramp(4);
        var mixer = MixerWithLoop(pcm);

        Assert.Equal(pcm, ReadSamples(mixer, 4)); // whole 16-bit frames round-trip at gain 1, rate 1
    }

    [Fact]
    public void Loop_Wraps_AcrossReadsAndBuffers()
    {
        var pcm = Ramp(4);
        var mixer = MixerWithLoop(pcm);

        var first = ReadSamples(mixer, 3);  // samples 0..2
        var second = ReadSamples(mixer, 3); // samples 3, then wraps to 0..1

        Assert.Equal([1000, 2000, 3000], first);
        Assert.Equal([4000, 1000, 2000], second);
    }

    [Fact]
    public void Loop_AtHigherRate_ResamplesFaster()
    {
        var pcm = Ramp(4); // 1000, 2000, 3000, 4000
        var mixer = MixerWithLoop(pcm, rate: 2.0);

        // Phase 0, 2, 4->0, 6->2: whole-step reads at the doubled rate.
        Assert.Equal([1000, 3000, 1000, 3000], ReadSamples(mixer, 4));
    }

    [Fact]
    public void Loop_Gain_ScalesAndSilences()
    {
        var pcm = Ramp(4, step: 4000); // 4000, 8000, 12000, 16000
        var half = MixerWithLoop(pcm, gain: 0.5f);
        var silent = MixerWithLoop(pcm, gain: 0.0f);

        Assert.Equal([2000, 4000, 6000, 8000], ReadSamples(half, 4));
        Assert.All(ReadSamples(silent, 4), s => Assert.Equal(0, s));
    }

    [Fact]
    public void Loop_GainClamps_ToUnit()
    {
        var mixer = MixerWithLoop(Ramp(4, step: 4000), gain: 5.0f);

        Assert.All(ReadSamples(mixer, 4), s => Assert.InRange(s, short.MinValue, short.MaxValue));
    }

    [Fact]
    public void SetLoopParameters_RejectsABadRateOrAWrongLayerKind()
    {
        var mixer = new CockpitMixer(Rate);
        mixer.LoadLoop(CockpitAudioLayer.EngineRoar, Ramp(4));

        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.SetLoopParameters(CockpitAudioLayer.EngineRoar, double.NaN, 1.0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.SetLoopParameters(CockpitAudioLayer.EngineRoar, -0.5, 1.0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.SetLoopParameters(CockpitAudioLayer.EngineRoar, 100.0, 1.0f));
        Assert.Throws<ArgumentException>(() => mixer.SetLoopParameters(CockpitAudioLayer.Gun, 1.0, 1.0f)); // a one-shot has no loop parameters
    }

    [Fact]
    public void EngineBeds_AreAllLoopLayers()
    {
        var mixer = new CockpitMixer(Rate);

        // Track A split the single engine hum into the jet's roar + whine pair and the prop bed:
        // all three are looped layers - the kind contract covers them like wind/warning always did.
        foreach (var layer in new[] { CockpitAudioLayer.EngineRoar, CockpitAudioLayer.EngineWhine, CockpitAudioLayer.EngineProp })
        {
            mixer.LoadLoop(layer, Ramp(4));
            mixer.SetLoopParameters(layer, 1.0, 0.5f);
            Assert.Throws<ArgumentException>(() => mixer.LoadOneShot(layer, Ramp(4)));
            Assert.Throws<ArgumentException>(() => mixer.TriggerOneShot(layer, 0.5f));
        }
    }

    [Fact]
    public void Load_RejectsTheWrongLayerKindAndAnEmptyBuffer()
    {
        var mixer = new CockpitMixer(Rate);

        Assert.Throws<ArgumentException>(() => mixer.LoadLoop(CockpitAudioLayer.Gun, Ramp(4)));
        Assert.Throws<ArgumentException>(() => mixer.LoadOneShot(CockpitAudioLayer.EngineRoar, Ramp(4)));
        Assert.Throws<ArgumentException>(() => mixer.LoadLoop(CockpitAudioLayer.EngineRoar, []));
        Assert.Throws<ArgumentNullException>(() => mixer.LoadOneShot(CockpitAudioLayer.Gun, null!));
    }

    // --- The one-shot transients ---------------------------------------------------------------------

    [Fact]
    public void OneShot_PlaysOnce_ThenRetires_AndRetriggers()
    {
        var mixer = new CockpitMixer(Rate);
        mixer.LoadOneShot(CockpitAudioLayer.Gun, [1000, 2000, 3000, 4000]);

        Assert.True(mixer.TriggerOneShot(CockpitAudioLayer.Gun, 1.0f));
        Assert.Equal([1000, 2000], ReadSamples(mixer, 2));
        Assert.Equal([3000, 4000], ReadSamples(mixer, 2));
        Assert.All(ReadSamples(mixer, 2), s => Assert.Equal(0, s)); // retired: silence

        Assert.True(mixer.TriggerOneShot(CockpitAudioLayer.Gun, 1.0f)); // the cadence gate may fire it again
        Assert.Equal([1000, 2000], ReadSamples(mixer, 2));
    }

    [Fact]
    public void OneShot_TriggerWhileInFlight_IsSkipped()
    {
        var mixer = new CockpitMixer(Rate);
        mixer.LoadOneShot(CockpitAudioLayer.Explosion, Ramp(8));

        Assert.True(mixer.TriggerOneShot(CockpitAudioLayer.Explosion, 1.0f));
        Assert.False(mixer.TriggerOneShot(CockpitAudioLayer.Explosion, 1.0f)); // no dogpile: the first plays out
        Assert.Equal([1000, 2000, 3000, 4000, 5000, 6000, 7000, 8000], ReadSamples(mixer, 8));
    }

    [Fact]
    public void OneShot_WithoutAPcm_Loaded_IsSkipped()
    {
        var mixer = new CockpitMixer(Rate);

        Assert.False(mixer.TriggerOneShot(CockpitAudioLayer.Radio, 0.25f)); // nothing loaded yet
    }

    [Fact]
    public void OneShot_DoesNotWrap_ItHoldsTheLastSampleThenStops()
    {
        var mixer = new CockpitMixer(Rate);
        mixer.LoadOneShot(CockpitAudioLayer.Hit, [1000, 2000]);
        mixer.TriggerOneShot(CockpitAudioLayer.Hit, 1.0f);

        // 4 requested samples for a 2-sample transient: position 0, 1, then 2 >= n retires it.
        Assert.Equal([1000, 2000, 0, 0], ReadSamples(mixer, 4));
    }

    [Fact]
    public void OneShot_RejectsALoopLayer()
    {
        var mixer = new CockpitMixer(Rate);

        Assert.Throws<ArgumentException>(() => mixer.TriggerOneShot(CockpitAudioLayer.Warning, 0.5f));
    }

    // --- The mix -------------------------------------------------------------------------------------

    [Fact]
    public void Mix_SumsLayers_AndClampsToTheSixteenBitRange()
    {
        var mixer = new CockpitMixer(Rate);
        var full = new short[4];
        full[0] = short.MaxValue;
        full[1] = short.MaxValue;
        full[2] = short.MaxValue;
        full[3] = short.MaxValue;
        mixer.LoadLoop(CockpitAudioLayer.EngineRoar, full);
        mixer.SetLoopParameters(CockpitAudioLayer.EngineRoar, 1.0, 1.0f);
        mixer.LoadLoop(CockpitAudioLayer.Wind, full);
        mixer.SetLoopParameters(CockpitAudioLayer.Wind, 1.0, 1.0f);

        // Two full-scale layers summing to double full scale: the clamp holds (no wraparound).
        Assert.Equal([short.MaxValue, short.MaxValue, short.MaxValue, short.MaxValue], ReadSamples(mixer, 4));
    }

    [Fact]
    public void Reset_ClearsThePhaseAndTheInFlightOnes()
    {
        var mixer = MixerWithLoop(Ramp(4));
        mixer.LoadOneShot(CockpitAudioLayer.Gun, Ramp(4));
        mixer.TriggerOneShot(CockpitAudioLayer.Gun, 1.0f);
        ReadSamples(mixer, 2); // the loop is at phase 2, the one-shot at position 2

        mixer.Reset();

        // The loop restarts at 0 and the one-shot is gone: if Reset had left it in flight at
        // position 2, its samples (3000, 4000) would ride on top of the loop's first two.
        Assert.Equal(Ramp(4), ReadSamples(mixer, 4));
    }

    [Fact]
    public void Mix_IsDeterministic()
    {
        static byte[] Render()
        {
            var mixer = new CockpitMixer(Rate);
            mixer.LoadLoop(CockpitAudioLayer.EngineRoar, WaveformSynth.EngineRoar(Rate));
            mixer.SetLoopParameters(CockpitAudioLayer.EngineRoar, 1.2, 0.6f);
            mixer.LoadOneShot(CockpitAudioLayer.Launch, WaveformSynth.Launch(Rate));
            mixer.TriggerOneShot(CockpitAudioLayer.Launch, 0.7f);
            var bytes = new byte[2048];
            mixer.Read(bytes, 0, bytes.Length);
            return bytes;
        }

        Assert.Equal(Render(), Render());
    }

    [Fact]
    public void Read_TrimsAnOddCount_ToAWholeFrame()
    {
        var mixer = MixerWithLoop(Ramp(4));
        var bytes = new byte[9];

        Assert.Equal(8, mixer.Read(bytes, 0, 9)); // one byte short of a frame: trimmed
    }
}
