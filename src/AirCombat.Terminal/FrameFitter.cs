namespace AirCombat.Terminal;

/// <summary>
/// Fits a rendered frame to the terminal window: sizes the map/event sections to the window
/// (<see cref="FitFrame"/>) and pads/truncates the frame's lines to the window's width and
/// height (<see cref="FormatFrame"/>). Pure string/geometry math with no console I/O -
/// extracted from <see cref="Program"/> so the width/height invariants are unit-testable in
/// isolation and the game loop stays focused on the loop.
/// </summary>
internal static class FrameFitter
{
    /// <summary>
    /// Size the frame to the console window. The frame is: header + map + "Squadrons:" +
    /// one line per squadron + "Events:" + event lines + controls. The map gets whatever
    /// rows are left after the chrome (which grows with the squadron count) and a 2-line
    /// margin; the event log shrinks if the window is too short for the map's floor. This
    /// must keep the frame within the window - a taller frame scrolls the console every
    /// frame and misaligns the full-screen redraw (this is what broke the 12-squadron
    /// modern scenario, whose chrome is 21 lines, not the ~15 the old constant assumed).
    /// </summary>
    internal static (int mapRows, int eventLines) FitFrame(int windowHeight, int squadronCount)
    {
        const int fixedChrome = 4; // header, "Squadrons:", "Events:", controls
        const int maxEvents = 5;
        const int minMapRows = 4;
        const int margin = 2;

        var budget = windowHeight - fixedChrome - squadronCount - margin; // rows for map + events
        var mapRows = Math.Max(minMapRows, budget - maxEvents);
        var eventLines = Math.Clamp(budget - mapRows, 1, maxEvents);
        return (mapRows, eventLines);
    }

    /// <summary>
    /// Pad/truncate each line to the frame width and cap the line count to the frame height,
    /// so a full redraw overwrites every cell of the window and no line wraps. Width is
    /// measured in *visible* columns (ANSI escape sequences occupy no cells - see
    /// <see cref="FitLine"/>), so a colored map row is never clipped at its right edge. The
    /// result has NO trailing newline: the cursor ends on the last row without a newline, so
    /// the terminal never scrolls. (A trailing newline that lands the cursor on the window's
    /// bottom row makes Windows Terminal nudge its viewport down one row per frame - the
    /// accumulating drift that ghosted the squadron block. Writing the last row's cells, with
    /// no newline after it, does not scroll.) Exposed (internal) so the width/height
    /// invariants are unit-testable.
    /// </summary>
    internal static string FormatFrame(string frame, int width, int height)
    {
        var raw = frame.Split('\n');
        // RenderFrame ends with a trailing newline, which Split turns into a final empty
        // element; drop it so the frame is exactly its content rows (not content + 1).
        if (frame.EndsWith('\n'))
            raw = raw[..^1];

        var count = Math.Min(raw.Length, height);
        var sb = new System.Text.StringBuilder(count * (width + 1));
        for (var i = 0; i < count; i++)
        {
            sb.Append(FitLine(raw[i].TrimEnd('\r'), width));
            if (i < count - 1)
                sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Fit a single line to exactly <paramref name="width"/> *visible* columns, accounting
    /// for ANSI escape sequences (which occupy no visible cells). A line shorter than the
    /// width is padded with spaces; a longer line is truncated at a visible-character
    /// boundary. The line is always left in the default color (a reset is appended if it
    /// ended in a non-default SGR state), so the padding and the next line start clean.
    /// </summary>
    /// <remarks>
    /// This is what makes the full-screen redraw overwrite every cell: without it,
    /// <see cref="FormatFrame"/> would measure the line's *string* length (which counts every
    /// escape byte) and clip the rightmost *visible* cells - ghosting the map's right edge,
    /// since a colored map row is `cols + (escape count)` string chars long.
    /// </remarks>
    internal static string FitLine(string line, int width)
    {
        var sb = new System.Text.StringBuilder(width + 8);
        var visible = 0;
        var nonDefault = false; // whether the current SGR state needs a reset at line end
        var i = 0;
        while (i < line.Length && visible < width)
        {
            var c = line[i];
            if (c == '\x1b' && i + 1 < line.Length && line[i + 1] == '[')
            {
                // Copy the whole CSI sequence (ESC '[' + params + final byte 0x40-0x7E).
                var j = i + 2;
                while (j < line.Length && line[j] < 0x40) j++; // params are 0x30-0x3F
                if (j < line.Length)
                {
                    sb.Append(line, i, j - i + 1); // include the final byte
                    if (line[j] == 'm')
                        nonDefault = !IsDefaultSgr(line, i + 2, j);
                    i = j + 1;
                }
                else
                {
                    // A truncated/malformed escape at the end of the line: copy the rest.
                    sb.Append(line, i, line.Length - i);
                    i = line.Length;
                }
            }
            else
            {
                sb.Append(c);
                visible++;
                i++;
            }
        }
        if (nonDefault)
            sb.Append("\x1b[0m"); // end the line in the default color
        if (visible < width)
            sb.Append(' ', width - visible); // pad short lines out to the frame width
        return sb.ToString();
    }

    /// <summary>
    /// Whether an SGR (Select Graphic Rendition) param list denotes the default state. The
    /// list is the text between <c>\x1b[</c> and the final <c>m</c> (e.g. "0", "34", "1;34").
    /// It is default only when every value is 0 (or the list is empty, which is a reset).
    /// </summary>
    private static bool IsDefaultSgr(string s, int start, int end)
    {
        for (var k = start; k < end; k++)
        {
            var c = s[k];
            if (c >= '1' && c <= '9')
                return false; // any non-zero digit -> a non-default attribute is set
        }
        return true;
    }
}
