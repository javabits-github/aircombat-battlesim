using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for <see cref="Program.FormatFrame"/>, which pads/truncates every line of the
/// rendered frame to the frame width and caps the line count to the frame height. The
/// invariants under test: (1) every line is exactly the frame width, so no line wraps and no
/// residue is left behind; (2) the result has NO trailing newline, so the cursor ends on the
/// last row without a newline that would make the terminal scroll (the accumulating drift that
/// ghosted the squadron block); (3) a frame taller than the window is capped to the window
/// height, so it never scrolls the console.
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

        var result = Program.FormatFrame(frame, width, height: 10);
        var lines = result.Split('\n');

        // No trailing newline, so the split is exactly the 4 content lines.
        Assert.Equal(4, lines.Length);
        for (var i = 0; i < lines.Length; i++)
            Assert.True(lines[i].Length == width, $"line {i} is {lines[i].Length} chars, expected {width}");
    }

    [Fact]
    public void Content_Is_Preserved_When_It_Fits()
    {
        var frame = "hello\nworld";
        var result = Program.FormatFrame(frame, 110, height: 10);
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

        var result = Program.FormatFrame(frame, width, height: 10);
        var lines = result.Split('\n');

        // The single line is cut to the width (no wrapping).
        Assert.Equal(width, lines[0].Length);
        Assert.Equal(new string('x', width), lines[0]);
    }

    [Fact]
    public void No_Trailing_Newline()
    {
        // The frame must not end with a newline: a trailing newline that lands the cursor on
        // the window's bottom row makes the terminal scroll (the accumulating drift).
        var result = Program.FormatFrame("a\nb\n", 110, height: 10);
        Assert.False(result.EndsWith('\n'));
    }

    [Fact]
    public void Trailing_Empty_Line_Is_Dropped()
    {
        // RenderFrame ends with a newline, which Split turns into a trailing empty element;
        // it must be dropped so the frame is its content rows, not content + 1.
        var result = Program.FormatFrame("a\nb\n", 110, height: 10);
        var lines = result.Split('\n');
        Assert.Equal(2, lines.Length); // "a", "b" — not "a", "b", ""
    }

    [Fact]
    public void Frame_Is_Capped_To_The_Height()
    {
        // A frame taller than the window is trimmed to the window height, so it never scrolls.
        var frame = "l0\nl1\nl2\nl3\nl4"; // 5 lines
        var result = Program.FormatFrame(frame, 110, height: 3);
        var lines = result.Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.Equal("l0".PadRight(110), lines[0]);
        Assert.Equal("l2".PadRight(110), lines[2]);
    }
}
