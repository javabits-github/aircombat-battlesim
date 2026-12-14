using AirCombat.Terminal;

namespace AirCombat.Terminal.Tests;

/// <summary>
/// Tests for the console implementations of the front-end seam (<see cref="ConsoleScreen"/> /
/// <see cref="ConsoleInput"/>). Only the safe, non-blocking members are exercised: the window
/// size (always positive - the 110/24 fallback on redirected output, or the real size on a
/// terminal), the alternate-screen escape sequences, and the output passthrough.
/// <see cref="ConsoleInput.ReadKeyChar"/> is deliberately untested - it blocks waiting for a
/// key, which would hang the test host.
/// </summary>
public class ScreenTests
{
    // --- ConsoleScreen -----------------------------------------------------------------

    [Fact]
    public void IsOutputRedirected_Mirrors_The_Console()
    {
        Assert.Equal(Console.IsOutputRedirected, new ConsoleScreen().IsOutputRedirected);
    }

    [Fact]
    public void WindowWidth_Is_Positive()
    {
        Assert.True(new ConsoleScreen().WindowWidth > 0);
    }

    [Fact]
    public void WindowHeight_Is_Positive()
    {
        Assert.True(new ConsoleScreen().WindowHeight > 0);
    }

    [Fact]
    public void EnterAltScreen_Writes_The_Escape_Sequence()
    {
        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            new ConsoleScreen().EnterAltScreen();
            Assert.Equal("\x1b[?1049h", writer.ToString());
        }
        finally { Console.SetOut(oldOut); }
    }

    [Fact]
    public void LeaveAltScreen_Writes_The_Escape_Sequence()
    {
        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            new ConsoleScreen().LeaveAltScreen();
            Assert.Equal("\x1b[?1049l", writer.ToString());
        }
        finally { Console.SetOut(oldOut); }
    }

    [Fact]
    public void Write_Writes_The_Text()
    {
        var oldOut = Console.Out;
        var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            new ConsoleScreen().Write("hello");
            Assert.Equal("hello", writer.ToString());
        }
        finally { Console.SetOut(oldOut); }
    }

    // --- ConsoleInput ------------------------------------------------------------------

    [Fact]
    public void KeyAvailable_Throws_When_There_Is_No_Interactive_Console()
    {
        // ConsoleInput.KeyAvailable delegates to Console.KeyAvailable, which throws when the
        // console input is redirected (as in the test host) or there is no console. On a real
        // interactive terminal it returns a bool; assert the throw in the redirected case.
        if (!Console.IsInputRedirected)
            return; // on a real terminal KeyAvailable returns a bool; nothing to assert
        Assert.Throws<InvalidOperationException>(() => new ConsoleInput().KeyAvailable);
    }
}
