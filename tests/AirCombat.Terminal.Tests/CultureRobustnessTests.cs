using System.Globalization;
using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Terminal;
using static AirCombat.Core.Tests.SimFixture;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// T3.4(f): the terminal app runs on the user's machine, whose console culture may be
/// comma-decimal. Two contracts are pinned here: (1) the CLI parses its numeric arguments
/// in the invariant culture, so <c>--scale 0.5</c> works on every machine (before the fix
/// a de-DE machine rejected it), and (2) the rendered frame is byte-identical under a
/// comma-decimal culture and the invariant culture (the frame-structure tests assert on
/// its strings, and the player sees them).
/// </summary>
public class CultureRobustnessTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>A comma-decimal culture, or null when the runtime is in invariant mode.</summary>
    private static CultureInfo? TryCommaDecimal()
    {
        try { return new CultureInfo("de-DE"); }
        catch (CultureNotFoundException) { return null; }
    }

    [Fact]
    public void Cli_Parses_Decimal_Arguments_In_Any_Culture()
    {
        var de = TryCommaDecimal();
        if (de is null) return; // invariant mode: nothing to verify
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = de;
            var (options, error) = Cli.Parse(new[] { "--scale", "0.5", "--launch-pct", "0.9", "--sensor-pct", "1.0" });

            Assert.Null(error);
            // Exact equality is safe: parsing "0.5"/"0.9"/"1.0" yields the same double as the literal.
            Assert.Equal(0.5, options!.Scale);
            Assert.Equal(0.9, options.LaunchPct);
            Assert.Equal(1.0, options.SensorPct);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void RenderFrame_Is_Culture_Independent()
    {
        var de = TryCommaDecimal();
        if (de is null) return; // invariant mode: nothing to verify

        var sim = NewSim(weather: Weather.Storm());
        var leader = new Aircraft(sim.NextId())
        {
            Callsign = "Blue 1",
            Faction = Faction.Blue,
            Model = ConvModel(),
            Loadout = new Loadout(),
            Pos = new Vec3(12_345, 20_000, 12_345), // altitude >= 1000 m forces digit grouping in de-DE
            Heading = 0,
            Speed = 300,
            Fuel = 2_000,
        };
        var squadron = new Squadron { Name = "Viper", Faction = Faction.Blue };
        squadron.Members.Add(leader);
        sim.Squadrons.Add(squadron);
        sim.Events.Add(new SimEvent(12.3, SimEventType.Info, "event"));

        var r = new IsoRenderer(sim, 110, 24, useColor: false);

        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = Invariant;
            var invariantFrame = r.RenderFrame(selectedSquadron: 0, speed: 2.5);
            CultureInfo.CurrentCulture = de;
            var deFrame = r.RenderFrame(selectedSquadron: 0, speed: 2.5);
            Assert.True(deFrame == invariantFrame,
                $"the rendered frame must be identical in the invariant and de-DE cultures (invariant: '{invariantFrame}', de-DE: '{deFrame}').");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
