using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for <see cref="Program.FormatFrame"/>, which pads/truncates every line of the
/// rendered frame to the frame width. The invariant under test: after formatting, every
/// line is exactly the frame width. Combined with the frame width never exceeding the
/// console window (see <c>RunInteractive</c>), this guarantees no line wraps and no residue
/// is left behind — a wider line wraps and shifts the whole frame (the squadron block
/// landing in the wrong place), and a shorter line leaves the previous frame's residue.
/// </summary>
public class FormatFrameTests
{
    [Fact]
    public void Every_Line_Becomes_Exactly_The_Width()
    {
        var frame = "short line\n"
            + new string('x', 200) + "\n"   // longer than the width → truncated
            + new string('y', 50) + "\n"    // shorter than the width → padded
            + new string('z', 110);         // exactly the width → unchanged
        var width = 110;

        var result = Program.FormatFrame(frame, width);
        var lines = result.Split('\n');

        // The frame ends with a newline, so the split has a trailing empty element.
        for (var i = 0; i < lines.Length - 1; i++)
            Assert.True(lines[i].Length == width, $"line {i} is {lines[i].Length} chars, expected {width}");
    }

    [Fact]
    public void Content_Is_Preserved_When_It_Fits()
    {
        var frame = "hello\nworld";
        var result = Program.FormatFrame(frame, 110);
        var lines = result.Split('\n');

        // Short lines are left-aligned and padded (content intact, not truncated).
        Assert.StartsWith("hello", lines[0]);
        Assert.StartsWith("world", lines[1]);
    }

    [Fact]
    public void Content_Is_Truncated_When_It_Exceeds_The_Width()
    {
        var frame = new string('x', 200);
        var width = 110;

        var result = Program.FormatFrame(frame, width);
        var lines = result.Split('\n');

        // The single line is cut to the width (no wrapping).
        Assert.Equal(width, lines[0].Length);
        Assert.Equal(new string('x', width), lines[0]);
    }
}
