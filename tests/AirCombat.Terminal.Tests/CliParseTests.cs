using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for the terminal app's command-line parsing (<see cref="Cli.Parse"/>). These pin the
/// arg-parsing behavior that the review found was untested (the L1/M8 bugs - dangling flags
/// and non-integer values - would be caught here).
/// </summary>
public class CliParseTests
{
    [Fact]
    public void No_Args_Gives_Defaults()
    {
        var (options, error) = Cli.Parse(Array.Empty<string>());

        Assert.Null(error);
        Assert.NotNull(options);
        Assert.False(options.NonInteractive);
        Assert.False(options.Validate);
        Assert.Equal(AirCombat.Core.Validation.ValidationMatrix.DefaultSeeds, options.Seeds);
        Assert.Null(options.MaxTicks);
        Assert.Equal(Cli.DefaultSeed, options.Seed);
        Assert.Null(options.TacviewFile);
        Assert.Null(options.MapPath);
        Assert.Equal(Cli.DefaultScenario, options.ScenarioName);
        Assert.Null(options.RecordFile);
        Assert.Null(options.ReplayFile);
    }

    [Fact]
    public void Validate_Flag_Is_Set()
    {
        var (options, error) = Cli.Parse(new[] { "--validate" });

        Assert.Null(error);
        Assert.True(options!.Validate);
        Assert.False(options.NonInteractive);
    }

    [Fact]
    public void Seeds_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--validate", "--seeds", "5" });

        Assert.Null(error);
        Assert.True(options!.Validate);
        Assert.Equal(5, options.Seeds);
    }

    [Fact]
    public void Seeds_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--seeds" });

        Assert.Null(options);
        Assert.Contains("expects a value", error);
    }

    [Fact]
    public void Seeds_With_NonInteger_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--seeds", "abc" });

        Assert.Null(options);
        Assert.Contains("positive integer", error);
    }

    [Fact]
    public void Seeds_Zero_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--seeds", "0" });

        Assert.Null(options);
        Assert.Contains("positive integer", error);
    }

    [Fact]
    public void NonInteractive_Flag_Is_Set()
    {
        var (options, error) = Cli.Parse(new[] { "--non-interactive" });

        Assert.Null(error);
        Assert.True(options!.NonInteractive);
    }

    [Fact]
    public void Ticks_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--ticks", "1000" });

        Assert.Null(error);
        Assert.Equal(1000, options!.MaxTicks);
    }

    [Fact]
    public void Ticks_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--ticks" });

        Assert.Null(options);
        Assert.Contains("expects a value", error);
    }

    [Fact]
    public void Ticks_With_NonInteger_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--ticks", "abc" });

        Assert.Null(options);
        Assert.Contains("integer", error);
    }

    [Fact]
    public void Seed_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--seed", "42" });

        Assert.Null(error);
        Assert.Equal(42, options!.Seed);
    }

    [Fact]
    public void Seed_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--seed" });

        Assert.Null(options);
        Assert.Contains("expects a value", error);
    }

    [Fact]
    public void Seed_With_NonInteger_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--seed", "xyz" });

        Assert.Null(options);
        Assert.Contains("integer", error);
    }

    [Fact]
    public void Tacview_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--tacview", "battle.acmi" });

        Assert.Null(error);
        Assert.Equal("battle.acmi", options!.TacviewFile);
    }

    [Fact]
    public void Tacview_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--tacview" });

        Assert.Null(options);
        Assert.Contains("expects a file path", error);
    }

    [Fact]
    public void Endgame_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--endgame", "endgame.csv" });

        Assert.Null(error);
        Assert.Equal("endgame.csv", options!.EndgameFile);
    }

    [Fact]
    public void Endgame_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--endgame" });

        Assert.Null(options);
        Assert.Contains("expects a file path", error);
    }

    [Fact]
    public void Map_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--map", "ridge" });

        Assert.Null(error);
        Assert.Equal("ridge", options!.MapPath);
    }

    [Fact]
    public void Map_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--map" });

        Assert.Null(options);
        Assert.Contains("expects a file path", error);
    }

    [Fact]
    public void Scenario_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--scenario", "modern" });

        Assert.Null(error);
        Assert.Equal("modern", options!.ScenarioName);
    }

    [Fact]
    public void Scenario_WWII_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--scenario", "wwii" });

        Assert.Null(error);
        Assert.Equal("wwii", options!.ScenarioName);
    }

    [Fact]
    public void Scenario_ColdWar_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--scenario", "coldwar" });

        Assert.Null(error);
        Assert.Equal("coldwar", options!.ScenarioName);
    }

    [Fact]
    public void Scenario_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--scenario" });

        Assert.Null(options);
        Assert.Contains("expects a value", error);
    }

    [Fact]
    public void SensorPct_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--sensor-pct", "0.9" });

        Assert.Null(error);
        Assert.Equal(0.9, options!.SensorPct);
    }

    [Fact]
    public void SensorPct_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--sensor-pct" });

        Assert.Null(options);
        Assert.Contains("expects a value", error);
    }

    [Fact]
    public void SensorPct_Out_Of_Range_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--sensor-pct", "1.5" });

        Assert.Null(options);
        Assert.Contains("(0,1]", error);
    }

    [Fact]
    public void Weather_Value_Is_Parsed()
    {
        var (options, error) = Cli.Parse(new[] { "--weather", "storm-varying" });

        Assert.Null(error);
        Assert.Equal("storm-varying", options!.WeatherName);
    }

    [Fact]
    public void Weather_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--weather" });

        Assert.Null(options);
        Assert.Contains("expects a value", error);
    }

    [Fact]
    public void Unknown_Argument_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--bogus" });

        Assert.Null(options);
        Assert.Contains("unknown argument", error);
        Assert.Contains("--bogus", error);
    }

    [Fact]
    public void A_Flag_Following_A_Bad_Value_Fails_On_The_Bad_Value()
    {
        // A dangling/invalid value must fail even when more flags follow it.
        var (options, error) = Cli.Parse(new[] { "--ticks", "abc", "--seed", "7" });

        Assert.Null(options);
        Assert.Contains("integer", error);
    }

    [Fact]
    public void Combined_Args_Are_All_Parsed()
    {
        var (options, error) = Cli.Parse(new[]
        {
            "--non-interactive", "--ticks", "500", "--seed", "7",
            "--scenario", "modern", "--map", "ridge", "--tacview", "out.acmi",
        });

        Assert.Null(error);
        Assert.NotNull(options);
        Assert.True(options.NonInteractive);
        Assert.Equal(500, options.MaxTicks);
        Assert.Equal(7, options.Seed);
        Assert.Equal("modern", options.ScenarioName);
        Assert.Equal("ridge", options.MapPath);
        Assert.Equal("out.acmi", options.TacviewFile);
    }

    // --- C6: replay record/playback ------------------------------------------------------

    [Fact]
    public void Record_And_Replay_Flags_Are_Set()
    {
        var (options, error) = Cli.Parse(new[]
        {
            "--non-interactive", "--record", "out.acrep", "--replay", "in.acrep",
        });

        Assert.Null(error);
        Assert.NotNull(options);
        Assert.Equal("out.acrep", options.RecordFile);
        Assert.Equal("in.acrep", options.ReplayFile);
    }

    [Fact]
    public void Record_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--record" });

        Assert.Null(options);
        Assert.Contains("--record", error);
    }

    [Fact]
    public void Replay_With_Missing_Value_Fails()
    {
        var (options, error) = Cli.Parse(new[] { "--replay" });

        Assert.Null(options);
        Assert.Contains("--replay", error);
    }

    // --- E4: version -----------------------------------------------------------------

    [Fact]
    public void Version_Flag_Is_Set()
    {
        var (options, error) = Cli.Parse(new[] { "--version" });

        Assert.Null(error);
        Assert.True(options!.ShowVersion);
        Assert.False(options.NonInteractive);
        Assert.False(options.Validate);
    }

    [Fact]
    public void Version_Combines_With_Other_Flags()
    {
        // --version is pure information: it parses alongside battle flags (Main
        // short-circuits on it before anything else runs).
        var (options, error) = Cli.Parse(new[] { "--version", "--non-interactive", "--ticks", "5", "--seed", "7" });

        Assert.Null(error);
        Assert.NotNull(options);
        Assert.True(options.ShowVersion);
        Assert.True(options.NonInteractive);
        Assert.Equal(5, options.MaxTicks);
        Assert.Equal(7, options.Seed);
    }
}
