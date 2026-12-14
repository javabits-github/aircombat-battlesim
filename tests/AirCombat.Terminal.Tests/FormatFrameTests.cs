using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for <see cref="FrameFitter.FormatFrame"/>, which pads/truncates every line of the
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
            + new string('x', 200) + "\n"   // longer than the width -> truncated
            + new string('y', 50) + "\n"    // shorter than the width -> padded
            + new string('z', 110);         // exactly the width -> unchanged
        var width = 110;

        var result = FrameFitter.FormatFrame(frame, width, height: 10);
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
        var result = FrameFitter.FormatFrame(frame, 110, height: 10);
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

        var result = FrameFitter.FormatFrame(frame, width, height: 10);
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
        var result = FrameFitter.FormatFrame("a\nb\n", 110, height: 10);
        Assert.False(result.EndsWith('\n'));
    }

    [Fact]
    public void Trailing_Empty_Line_Is_Dropped()
    {
        // RenderFrame ends with a newline, which Split turns into a trailing empty element;
        // it must be dropped so the frame is its content rows, not content + 1.
        var result = FrameFitter.FormatFrame("a\nb\n", 110, height: 10);
        var lines = result.Split('\n');
        Assert.Equal(2, lines.Length); // "a", "b" - not "a", "b", ""
    }

    [Fact]
    public void Frame_Is_Capped_To_The_Height()
    {
        // A frame taller than the window is trimmed to the window height, so it never scrolls.
        var frame = "l0\nl1\nl2\nl3\nl4"; // 5 lines
        var result = FrameFitter.FormatFrame(frame, 110, height: 3);
        var lines = result.Split('\n');
        Assert.Equal(3, lines.Length);
        Assert.Equal("l0".PadRight(110), lines[0]);
        Assert.Equal("l2".PadRight(110), lines[2]);
    }

    // --- ANSI-aware width (R1): escape sequences occupy no visible cells ---

    /// <summary>Strip ANSI escape sequences, leaving only the visible characters.</summary>
    private static string StripEscapes(string s)
    {
        var sb = new System.Text.StringBuilder();
        var i = 0;
        while (i < s.Length)
        {
            if (s[i] == '\x1b' && i + 1 < s.Length && s[i + 1] == '[')
            {
                var j = i + 2;
                while (j < s.Length && s[j] < 0x40) j++;
                i = j < s.Length ? j + 1 : s.Length; // skip the whole escape
            }
            else
            {
                sb.Append(s[i]);
                i++;
            }
        }
        return sb.ToString();
    }

    [Fact]
    public void Ansi_Escapes_Do_Not_Count_Toward_The_Width()
    {
        // A row that is exactly `width` *visible* cells but far longer in string length
        // because of a color escape before every cell (as a colored map row is). The old code
        // measured string length and truncated, clipping the rightmost visible cells - the
        // right-edge ghost. The fix must preserve every visible cell.
        const int width = 20;
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < width; i++)
        {
            sb.Append("\x1b[34m"); // an escape before every cell
            sb.Append('x');
        }
        var line = sb.ToString();
        Assert.True(line.Length > width); // the string is longer than the width (escapes)

        var result = FrameFitter.FitLine(line, width);

        Assert.Equal(width, StripEscapes(result).Length); // exactly `width` visible cells
        Assert.Equal(new string('x', width), StripEscapes(result)); // none were clipped
    }

    [Fact]
    public void A_Short_Colored_Line_Is_Padded_To_The_Width()
    {
        // A short colored line (a radio event: cyan, then a reset) is padded out to the frame
        // width in *visible* columns, with the padding in the default color (after the reset).
        var line = "\x1b[36mhello\x1b[0m"; // 5 visible cells
        var result = FrameFitter.FitLine(line, 10);

        Assert.Equal(10, StripEscapes(result).Length);
        Assert.StartsWith("hello", StripEscapes(result));
    }

    [Fact]
    public void A_Long_Colored_Line_Is_Truncated_At_A_Visible_Boundary()
    {
        // A colored line longer than the width is cut at a visible-character boundary (not a
        // string-character boundary, which would land mid-escape) and left in the default color.
        var line = "\x1b[34m" + new string('x', 30); // 30 visible cells
        var result = FrameFitter.FitLine(line, 20);

        Assert.Equal(20, StripEscapes(result).Length);
        Assert.Equal(new string('x', 20), StripEscapes(result));
        Assert.EndsWith("\x1b[0m", result); // ends in a clean (default) color state
    }
}
