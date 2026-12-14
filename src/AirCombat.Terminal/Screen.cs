namespace AirCombat.Terminal;

/// <summary>
/// The output surface for a front-end: writing the frame, cursor and window control, and the
/// alternate-screen buffer. The terminal implements this with the console
/// (<see cref="ConsoleScreen"/>); a future front-end (web/3D) implements it with its own
/// surface. This is the seam that lets the game loop run against any surface, not just the
/// console - the prerequisite for a second front-end.
/// </summary>
public interface IScreen
{
    /// <summary>True when output is redirected (piped to a file), so the full-screen redraw is skipped.</summary>
    bool IsOutputRedirected { get; }

    /// <summary>The visible window width in columns (a sensible default if it can't be read).</summary>
    int WindowWidth { get; }

    /// <summary>The visible window height in rows (a sensible default if it can't be read).</summary>
    int WindowHeight { get; }

    /// <summary>Write text to the surface (no newline added).</summary>
    void Write(string text);

    /// <summary>Clear the surface.</summary>
    void Clear();

    /// <summary>Move the cursor to (left, top).</summary>
    void SetCursorPosition(int left, int top);

    /// <summary>Switch to the alternate screen buffer (a clean, window-sized screen with no scrollback).</summary>
    void EnterAltScreen();

    /// <summary>Restore the primary screen buffer (the shell).</summary>
    void LeaveAltScreen();

    /// <summary>Flush the output.</summary>
    void Flush();

    /// <summary>
    /// Register a handler for the user requesting cancellation (Ctrl+C). The surface cancels
    /// the default (so the process is not killed mid-redraw) and then invokes the handler,
    /// which restores the screen and exits.
    /// </summary>
    void SetCancelHandler(Action handler);
}

/// <summary>
/// The input surface for a front-end: polling for and reading keys. The terminal implements
/// this with the console (<see cref="ConsoleInput"/>); a future front-end implements it with
/// its own input.
/// </summary>
public interface IInput
{
    /// <summary>True when a key is waiting to be read.</summary>
    bool KeyAvailable { get; }

    /// <summary>Read and return the next key's character (intercepted, so it is not echoed).</summary>
    char ReadKeyChar();
}

/// <summary>
/// The console implementation of <see cref="IScreen"/>. Internal: a second front-end
/// implements <see cref="IScreen"/> in its own assembly rather than reusing the console one.
/// </summary>
internal sealed class ConsoleScreen : IScreen
{
    public bool IsOutputRedirected => Console.IsOutputRedirected;

    // Console.WindowWidth/Height are unreliable off a real terminal, and they fail
    // differently per platform: on Windows they throw (no console), while on Linux they
    // return 0 (no terminal to query, and no terminfo data to fall back on - e.g. in CI).
    // Treat both as "unreadable" and fall back to a sensible size (the width matches
    // Program.FrameWidth). In practice these are only read on a real terminal, so the
    // fallback is purely defensive.
    public int WindowWidth
    {
        get
        {
            try
            {
                var width = Console.WindowWidth;
                return width > 0 ? width : 110;
            }
            catch { return 110; }
        }
    }

    public int WindowHeight
    {
        get
        {
            try
            {
                var height = Console.WindowHeight;
                return height > 0 ? height : 24;
            }
            catch { return 24; }
        }
    }

    public void Write(string text) => Console.Write(text);
    public void Clear() => Console.Clear();
    public void SetCursorPosition(int left, int top) => Console.SetCursorPosition(left, top);
    public void EnterAltScreen() => Console.Write("\x1b[?1049h");
    public void LeaveAltScreen() => Console.Write("\x1b[?1049l");
    public void Flush() => Console.Out.Flush();

    public void SetCancelHandler(Action handler)
    {
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true; // don't let the default kill the process mid-redraw
            handler();
        };
    }
}

/// <summary>
/// The console implementation of <see cref="IInput"/>. Internal: a second front-end
/// implements <see cref="IInput"/> in its own assembly rather than reusing the console one.
/// </summary>
internal sealed class ConsoleInput : IInput
{
    public bool KeyAvailable => Console.KeyAvailable;
    public char ReadKeyChar() => Console.ReadKey(intercept: true).KeyChar;
}
