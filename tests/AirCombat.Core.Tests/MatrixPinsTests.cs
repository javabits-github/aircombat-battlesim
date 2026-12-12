using AirCombat.Core.Validation;
using Xunit;

namespace AirCombat.Core.Tests;

/// <summary>
/// Locks the J5 cadence knob and the pin table (<see cref="MatrixPins"/>): the two
/// documented seed counts, the environment parse (default 100; anything unpinned fails
/// loudly instead of comparing against the wrong table), and coverage of every canonical
/// engagement at both cadences — so a new engagement or a third cadence cannot land
/// without its pins.
/// </summary>
public class MatrixPinsTests
{
    [Fact]
    public void Default_Is_The_Full_Baseline() =>
        Assert.Equal(MatrixPins.FullSeeds, MatrixPins.Parse(null));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_Is_The_Full_Baseline(string raw) =>
        Assert.Equal(MatrixPins.FullSeeds, MatrixPins.Parse(raw));

    [Theory]
    [InlineData("20", MatrixPins.PrSubsetSeeds)]
    [InlineData("100", MatrixPins.FullSeeds)]
    [InlineData(" 20 ", MatrixPins.PrSubsetSeeds)]
    public void Documented_Counts_Parse(string raw, int expected) =>
        Assert.Equal(expected, MatrixPins.Parse(raw));

    [Theory]
    [InlineData("7")]
    [InlineData("0")]
    [InlineData("1000")]
    public void Unpinned_Counts_Fail_Loudly(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MatrixPins.Parse(raw));
        Assert.Contains("no pin table", ex.Message);
    }

    [Theory]
    [InlineData("-20")]
    [InlineData("twenty")]
    [InlineData("20.0")]
    public void Non_Counts_Fail_Loudly(string raw)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MatrixPins.Parse(raw));
        Assert.Contains("not a positive integer", ex.Message);
    }

    [Fact]
    public void Coverage_Locks_Every_Cadence()
    {
        int[] cadences = [MatrixPins.PrSubsetSeeds, MatrixPins.FullSeeds];
        var names = CanonicalEngagements.All.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);

        foreach (var seeds in cadences)
        {
            foreach (var name in names)
            {
                Assert.True(MatrixPins.All.ContainsKey((seeds, name)),
                    $"missing {seeds}-seed pin for '{name}' — add it to MatrixPins");
            }
        }

        // No stale entries: every pin is a canonical engagement at a documented cadence.
        foreach (var (seeds, name) in MatrixPins.All.Keys)
        {
            Assert.Contains(seeds, cadences);
            Assert.Contains(name, names);
        }
    }

    [Fact]
    public void Unknown_Engagement_Fails_Loudly() =>
        Assert.Throws<InvalidOperationException>(() => MatrixPins.For("NoSuchEngagement"));
}
