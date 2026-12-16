using System.Globalization;
using AirCombat.Core;
using AirCombat.Core.Sensors;
using AirCombat.Frontend.Shared;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AirCombat.Windows;

/// <summary>
/// Draws the HUD v1 (<c>frontend-shared-core.md</c> section HUD v1 spec - the canonical list:
/// artificial horizon + heading / speed / altitude tapes, radar scope, gunsight, weapon / fuel
/// state, RWR + MAW warnings, event ticker) and the W1 menu. Everything it draws comes from
/// the <see cref="HudFrame"/> the shared library assembled - the renderer is pure layout and
/// pixels (the no-asset-pipeline convention: procedural graphics, a procedural 5x7 font, no
/// content builds). All text is uppercase (the font's convention; free text is mapped
/// case-insensitively).
///
/// <para>Honest sensing holds at the pixel level: the scope draws only the frame's contacts
/// (the player's own picture), the warnings only the player's EW state - nothing else reaches
/// the screen.</para>
/// </summary>
internal sealed class HudRenderer : IDisposable
{
    // The palette: phosphor green for the primary picture, dim green for secondary, the
    // warning colors, and white for the fixed references.
    private static readonly Color Green = new(90, 230, 150);
    private static readonly Color Dim = new(45, 130, 90);
    private static readonly Color Red = new(255, 70, 70);
    private static readonly Color Amber = new(255, 190, 70);
    private static readonly Color Friendly = new(90, 170, 255);
    private static readonly Color White = new(235, 235, 235);

    // The layout constants (1600x900 window; the renderer is windowed 16:9 per the plan).
    // The design size is the coordinate space every draw below speaks; W5's TV mode scales it
    // into the desktop monitor's rectangle of the spanning window (the region transform).
    private const int DesignWidth = 1600;
    private const int DesignHeight = 900;
    private const int ScreenCenterX = 800;
    private const int ScreenCenterY = 470;
    private const double HorizonPitchPxPerDeg = 3.0;
    private const int HorizonLength = 560;
    private const double HeadingPxPerDeg = 8.0;
    // The tapes speak the display units — feet + knots, the US/NATO cockpit convention
    // (the shared HudUnits): the frame is SI, the conversion rides HudUnits, and the px
    // constants keep the metric tapes' physical span (0.25 px/m -> px/ft, 2 px/m/s -> px/kt).
    private const double AltitudePxPerFt = 0.25 / HudUnits.FeetPerMeter;
    private const double SpeedPxPerKt = 2.0 / HudUnits.KnotsPerMs;
    private const double GunsightPxPerDeg = 10.0;
    private const int ScopeCenterX = 230;
    private const int ScopeCenterY = 700;
    private const int ScopeRadius = 160;

    private const double Scale = 2.0; // the text scale for the primary picture

    private static readonly string[] DiamondSym = ["..#..", ".#.#.", "#...#", ".#.#.", "..#.."];
    private static readonly string[] CircleSym = [".###.", "#...#", "#...#", "#...#", ".###."];
    private static readonly string[] SquareSym = ["#####", "#...#", "#...#", "#...#", "#####"];
    private static readonly string[] TriangleSym = ["..#..", "..#..", ".###.", ".###.", "#####"];

    private readonly Texture2D _pixel;
    private readonly SpriteBatch _batch;

    public HudRenderer(GraphicsDevice graphicsDevice)
    {
        _pixel = new Texture2D(graphicsDevice, 1, 1);
        _pixel.SetData([Color.White]);
        _batch = new SpriteBatch(graphicsDevice);
    }

    // --- The menu ------------------------------------------------------------------------------

    /// <summary>Draws the W1 menu: the seed picker, the airframe picker, the launch line, and
    /// any startup error.</summary>
    public void DrawMenu(MenuState menu)
    {
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend);

        TextCenter("AIRCOMBAT", ScreenCenterX, 170, 6.0, Green);
        TextCenter("WINDOWS COCKPIT - W1", ScreenCenterX, 260, 2.0, Dim);

        if (menu.Error is { } error)
        {
            TextCenter("ERROR : " + Trunc(error, 90), ScreenCenterX, 700, 2.0, Red);
        }
        else
        {
            TextCenter($"SEED  {menu.Seed}      LEFT/RIGHT : +/-1      R : RANDOM", ScreenCenterX, 420, 2.0, Green);

            var airframe = Trunc(menu.SelectedAirframe, 26);
            var counter = menu.Airframes.Count == 0 ? "" : $"   {menu.AirframeIndex + 1} / {menu.Airframes.Count}";
            TextCenter($"AIRFRAME  {airframe}{counter}      UP/DOWN : CYCLE", ScreenCenterX, 480, 2.0, Green);

            TextCenter("ENTER : LAUNCH BATTLE", ScreenCenterX, 580, 2.0, Green);
            TextCenter("ESC : QUIT      S : CONTROLS      O : AUDIO", ScreenCenterX, 620, 2.0, Dim);
            TextCenter("IN FLIGHT : T TAKE CONTROLS   Y RELEASE   P PAUSE   V 3D VIEW   F COCKPIT   M TV MODE", ScreenCenterX, 700, 2.0, Dim);
        }

        _batch.End();
    }

    // --- The settings screen (W2 remap) ---------------------------------------------------------

    /// <summary>Draws the controls remap screen: one row per bound action (the action's name and
    /// its slot), the selected row boxed, the remap wait's banner, the status line, and the key
    /// hints. The rows come from <see cref="RemapState"/> - the renderer is pure layout, like the
    /// rest of the picture.</summary>
    public void DrawRemap(RemapState remap)
    {
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend);

        TextCenter("CONTROLS", ScreenCenterX, 80, 4.0, Green);

        var source = remap.LoadedFromDisk ? "SAVED FILE" : "DEFAULT PRESET";
        TextCenter($"PROFILE  {Trunc(remap.Working.Name.ToUpperInvariant(), 30)}   ({source})", ScreenCenterX, 140, 2.0, Dim);

        // One row per bound action; the selected row is boxed.
        var rowY = 200;
        for (var i = 0; i < remap.Actions.Count; i++)
        {
            var action = remap.Actions[i];
            var binding = remap.Working.Find(action);
            var slot = binding?.Slot.ToString() ?? "(unbound)";

            if (i == remap.Cursor)
            {
                Box(360, rowY - 10, 880, 32, remap.WaitingAction is null ? Green : Amber);
            }

            Text(action.ToString(), 380, rowY, 2.0, i == remap.Cursor ? White : Green);
            Text(slot, 900, rowY, 2.0, i == remap.Cursor ? White : Dim);
            rowY += 34;
        }

        if (remap.WaitingAction is { } waiting)
        {
            TextCenter($"PRESS ANY CONTROL TO BIND  {waiting}", ScreenCenterX, 700, 2.0, Amber);
            TextCenter("ESC / BACK : CANCEL", ScreenCenterX, 736, 2.0, Dim);
        }
        else if (remap.Message is { } message)
        {
            TextCenter(Trunc(message.ToUpperInvariant(), 70), ScreenCenterX, 700, 2.0, White);
        }

        TextCenter("UP/DOWN : SELECT    LEFT/RIGHT : CYCLE SLOT    ENTER / A : REMAP", ScreenCenterX, 800, 2.0, Dim);
        TextCenter("R / X : DEFAULTS    S / B : SAVE    ESC / BACK : MENU", ScreenCenterX, 836, 2.0, Dim);

        _batch.End();
    }

    // --- The audio output screen (W3's endpoint-selection follow-up) ---------------------------------

    /// <summary>Draws the audio output screen: the system-default row, one row per active render
    /// endpoint (the device manager's order), the selected row boxed, the status line, and the key
    /// hints - the remap screen's layout, one list. The rows come from <see cref="AudioState"/> -
    /// the renderer is pure layout, like the rest of the picture.</summary>
    public void DrawAudio(AudioState audio)
    {
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend);

        TextCenter("AUDIO OUTPUT", ScreenCenterX, 80, 4.0, Green);

        var source = audio.LoadedFromDisk ? "SAVED FILE" : "FOLLOWS SYSTEM DEFAULT";
        TextCenter($"ENDPOINT  ({source})", ScreenCenterX, 140, 2.0, Dim);

        if (audio.Endpoints.Count == 0)
        {
            TextCenter("NO ACTIVE RENDER ENDPOINTS FOUND", ScreenCenterX, 200, 2.0, Amber);
        }

        var rowY = 240;
        for (var row = 0; row < audio.RowCount; row++)
        {
            if (row == audio.Cursor)
            {
                Box(360, rowY - 10, 880, 32, Green);
            }

            Text(Trunc(audio.RowLabel(row), 44), 380, rowY, 2.0, row == audio.Cursor ? White : Dim);
            rowY += 34;
        }

        if (audio.Message is { } message)
        {
            TextCenter(Trunc(message.ToUpperInvariant(), 70), ScreenCenterX, 700, 2.0, White);
        }

        TextCenter("UP/DOWN : SELECT    S / B : SAVE    ESC / BACK : MENU", ScreenCenterX, 800, 2.0, Dim);
        TextCenter("THE CHOICE APPLIES ON THE NEXT LAUNCH / RESUME", ScreenCenterX, 836, 2.0, Dim);

        _batch.End();
    }

    // --- The HUD --------------------------------------------------------------------------------

    /// <summary>
    /// Draws one HUD frame - the canonical v1 list, in the plan's layout: tapes at the edges, the
    /// horizon + gunsight at the center, the scope bottom-left, the stores bottom-right, the
    /// warning lamps top-left, the ticker bottom-center. <paramref name="region"/> (W5's TV mode)
    /// places the picture in the desktop monitor's rectangle of the spanning window: the 1600x900
    /// design is scaled into the rectangle by the batch's transform matrix (applied to every
    /// sprite's pixel coordinates before the projection - the batch's own contract), over a black
    /// backing so it reads the same as over a black clear. Null region: the W1-W4 full-window
    /// behavior, byte-identical (no transform).
    /// </summary>
    public void DrawHud(HudFrame frame, float timeSeconds, bool paused, bool battleOver, LayoutRect? region = null)
    {
        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, transformMatrix: RegionTransform(region));

        if (region is not null)
        {
            // The region's own background: the design rectangle filled black in native
            // coordinates (the transform carries it into the region) - the HUD never reads over
            // the spanning window's sky clear.
            Rect(0, 0, DesignWidth, DesignHeight, Color.Black);
        }

        DrawTitle();
        DrawStatus(frame);
        DrawHeadingTape(frame);
        DrawAltitudeTape(frame);
        DrawSpeedTape(frame);
        DrawHorizon(frame);
        DrawGunsight(frame);
        DrawScope(frame);
        DrawStores(frame);
        DrawWarnings(frame, timeSeconds);
        DrawTicker(frame);

        if (paused)
        {
            TextCenter("PAUSED", ScreenCenterX, 380, 4.0, White);
            TextCenter("P : RESUME", ScreenCenterX, 450, 2.0, Dim);
        }

        if (battleOver && frame.BattleResult is { } result)
        {
            TextCenter(result.ToUpperInvariant(), ScreenCenterX, 300, 4.0, Green);
            TextCenter("ENTER : MENU", ScreenCenterX, 380, 2.0, Dim);
        }

        _batch.End();
    }

    /// <summary>
    /// Draws a transient notice (W5's TV-mode feedback - "needs a second display", "the TV went
    /// away"): amber, centered near the bottom, over an opaque backing so it reads over the
    /// event ticker while it lasts. <paramref name="region"/> places it like <see cref="DrawHud"/>'s
    /// (the desktop monitor's rectangle of the spanning window); null: the full window.
    /// </summary>
    public void DrawNotice(string notice, LayoutRect? region = null)
    {
        var text = notice.ToUpperInvariant();
        var width = (int)GlyphFont.TextWidth(text, 2.0);

        _batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, transformMatrix: RegionTransform(region));
        Rect(ScreenCenterX - width / 2 - 12, 838, width + 24, 34, Color.Black);
        TextCenter(text, ScreenCenterX, 846, 2.0, Amber);
        _batch.End();
    }

    /// <summary>
    /// The region transform (W5): scale the design picture into the rectangle, then place it -
    /// XNA's row-vector composition applies the leftmost matrix first, so scale-then-translate is
    /// <c>CreateScale * CreateTranslation</c> (the same shape the batch's own text path builds:
    /// M11/M22 scale, M41/M42 translation). Null region: null transform (the identity default).
    /// </summary>
    private static Matrix? RegionTransform(LayoutRect? region) =>
        region is not { } r
            ? null
            : Matrix.CreateScale(r.Width / (float)DesignWidth, r.Height / (float)DesignHeight, 1.0f)
              * Matrix.CreateTranslation(r.X, r.Y, 0.0f);

    // --- The picture's pieces --------------------------------------------------------------------

    private void DrawTitle() => Text("AIRCOMBAT : MODERN (COCKPIT)", 30, 24, Scale, Dim);

    private void DrawStatus(HudFrame frame)
    {
        var right = 1570;
        TextRight($"T+{frame.BattleTime.ToString("F1", CultureInfo.InvariantCulture)}S   SEED {frame.Seed}", right, 24, Scale, Green);
        TextRight(frame.Callsign + "   " + Trunc(frame.Airframe, 18), right, 52, Scale, Green);
        var mode = frame.IsManual ? "MANUAL" : "AI";
        var selected = SelectedLabel(frame);
        TextRight(selected is null ? mode : $"{mode}   SEL : {selected}", right, 80, Scale, frame.IsManual ? Green : Dim);
    }

    private static string? SelectedLabel(HudFrame frame)
    {
        foreach (var c in frame.Contacts)
        {
            if (c.IsSelected)
            {
                return Trunc(c.Label, 16);
            }
        }

        return null;
    }

    private void DrawHeadingTape(HudFrame frame)
    {
        const int centerY = 64;
        const int halfWidth = 240; // +/-30° at 8 px/deg

        Line(ScreenCenterX, centerY, halfWidth * 2, 2, 0.0, Dim);

        foreach (var tick in HudMath.TapeTicks(frame.HeadingDeg, 30, 5))
        {
            var delta = HudMath.CompassDeltaDeg(frame.HeadingDeg, tick);
            var x = ScreenCenterX + (int)Math.Round(delta * HeadingPxPerDeg);
            if (Math.Abs(x - ScreenCenterX) > halfWidth)
            {
                continue;
            }

            var major = Math.IEEERemainder(tick, 10) == 0;
            var height = major ? 14 : 8;
            Line(x, centerY + height / 2 + 1, 2, height, 0.0, Dim); // a vertical tick: width 2, height h
            if (major)
            {
                var label = ((int)tick % 360 + 360) % 360;
                TextCenter(label.ToString("D3", CultureInfo.InvariantCulture), x, centerY + 18, 1.0, Green);
            }
        }

        // The current heading, boxed at the tape's center.
        var heading = (int)Math.Round(frame.HeadingDeg) % 360;
        var text = heading.ToString("D3", CultureInfo.InvariantCulture);
        var width = (int)GlyphFont.TextWidth(text, 2.0);
        Box(ScreenCenterX - width / 2 - 6, 28, width + 12, 24, Green);
        TextCenter(text, ScreenCenterX, 33, 2.0, Green);
    }

    private void DrawAltitudeTape(HudFrame frame)
    {
        const int lineX = 230;
        const int centerY = 450;
        const int halfHeight = 250; // +/-3280 ft at ~0.076 px/ft — the metric tape's span

        Line(lineX, centerY, 2, halfHeight * 2, 0.0, Dim); // the tape's vertical line (width 2, the span tall)

        var altitudeFt = HudUnits.Feet(frame.AltitudeM);
        foreach (var tick in HudMath.TapeTicks(altitudeFt, halfHeight / AltitudePxPerFt, 200))
        {
            var y = centerY + (int)Math.Round((altitudeFt - tick) * AltitudePxPerFt);
            if (Math.Abs(y - centerY) > halfHeight)
            {
                continue;
            }

            var major = Math.IEEERemainder(tick, 1000) == 0;
            var length = major ? 14 : 8;
            Line(lineX - length / 2 - 1, y, length, 2, 0.0, Dim);
            if (major)
            {
                Text(tick.ToString("F0", CultureInfo.InvariantCulture), lineX - length - 46, y - 7, 1.0, Green);
            }
        }

        var altitude = ((int)HudUnits.AltitudeReadoutFt(frame.AltitudeM)).ToString(CultureInfo.InvariantCulture);
        Box(150, centerY - 12, 74, 24, Green);
        Text(altitude, 156, centerY - 7, 2.0, Green);
    }

    private void DrawSpeedTape(HudFrame frame)
    {
        const int lineX = 1370;
        const int centerY = 450;
        const int halfHeight = 250; // +/-243 kt at ~1.03 px/kt — the metric tape's span

        Line(lineX, centerY, 2, halfHeight * 2, 0.0, Dim); // the tape's vertical line (width 2, the span tall)

        var speedKts = HudUnits.Knots(frame.SpeedMs);
        foreach (var tick in HudMath.TapeTicks(speedKts, halfHeight / SpeedPxPerKt, 20))
        {
            var y = centerY + (int)Math.Round((speedKts - tick) * SpeedPxPerKt);
            if (Math.Abs(y - centerY) > halfHeight)
            {
                continue;
            }

            var major = Math.IEEERemainder(tick, 100) == 0;
            var length = major ? 14 : 8;
            Line(lineX + length / 2 + 1, y, length, 2, 0.0, Dim);
            if (major && tick >= 0)
            {
                Text(tick.ToString("F0", CultureInfo.InvariantCulture), lineX + length + 6, y - 7, 1.0, Green);
            }
        }

        var speed = ((int)HudUnits.SpeedReadoutKts(frame.SpeedMs)).ToString(CultureInfo.InvariantCulture);
        Box(1382, centerY - 12, 62, 24, Green);
        Text(speed, 1388, centerY - 7, 2.0, Green);
    }

    private void DrawHorizon(HudFrame frame)
    {
        // The horizon line: pitch offsets it vertically (nose up pushes it down the screen),
        // roll rotates it about the screen center (right wing down -> the line rotates
        // counter-clockwise, so the screen rotation is -roll).
        var offsetY = (int)Math.Round(frame.PitchDeg * HorizonPitchPxPerDeg);
        var rollRad = -frame.RollDeg * HudMath.RadPerDeg;
        Line(ScreenCenterX, ScreenCenterY + offsetY, HorizonLength, 3, rollRad, Green);

        // The fixed reference at the screen center (the aircraft's own mark).
        Rect(ScreenCenterX - 22, ScreenCenterY - 1, 44, 3, White);
        Rect(ScreenCenterX - 1, ScreenCenterY - 4, 3, 9, White);

        TextCenter(
            $"PTCH {frame.PitchDeg.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture)}   ROLL {frame.RollDeg.ToString("+000;-000;000", CultureInfo.InvariantCulture)}",
            ScreenCenterX, ScreenCenterY + 130, 1.0, Dim);
    }

    private void DrawGunsight(HudFrame frame)
    {
        // The reticle: a small ring, a center dot, and the four ticks.
        Circle(ScreenCenterX, ScreenCenterY, 22, Dim);
        Rect(ScreenCenterX - 1, ScreenCenterY - 1, 3, 3, Green);
        Line(ScreenCenterX, ScreenCenterY - 30, 2, 8, 0.0, Dim);
        Line(ScreenCenterX, ScreenCenterY + 30, 2, 8, 0.0, Dim);
        Line(ScreenCenterX - 30, ScreenCenterY, 8, 2, 0.0, Dim);
        Line(ScreenCenterX + 30, ScreenCenterY, 8, 2, 0.0, Dim);

        // The selected track's pip: its bearing / elevation off the boresight, clamped to the
        // gunsight's field (a clamped pip draws dim - the target is off the sight).
        foreach (var c in frame.Contacts)
        {
            if (!c.IsSelected)
            {
                continue;
            }

            var px = ScreenCenterX + (int)Math.Round(Math.Clamp(c.RelativeBearingDeg * GunsightPxPerDeg, -260, 260));
            var py = ScreenCenterY - (int)Math.Round(Math.Clamp(c.ElevationDeg * GunsightPxPerDeg, -200, 200));
            var clamped = Math.Abs(c.RelativeBearingDeg) > 26 || Math.Abs(c.ElevationDeg) > 20;
            var color = clamped ? Dim : Green;

            Rect(px - 5, py - 5, 11, 2, color);
            Rect(px - 5, py + 4, 11, 2, color);
            Rect(px - 5, py - 5, 2, 11, color);
            Rect(px + 4, py - 5, 2, 11, color);
            Text($"{(c.RangeM / 1000.0).ToString("F1", CultureInfo.InvariantCulture)}KM", px + 14, py - 7, 1.0, color);
        }
    }

    private void DrawScope(HudFrame frame)
    {
        // The rings, the crosshair, and the own-ship mark.
        Circle(ScopeCenterX, ScopeCenterY, ScopeRadius, Dim);
        Circle(ScopeCenterX, ScopeCenterY, ScopeRadius * 2 / 3, Dim);
        Circle(ScopeCenterX, ScopeCenterY, ScopeRadius / 3, Dim);
        Line(ScopeCenterX, ScopeCenterY, ScopeRadius * 2, 1, 0.0, Dim); // the horizontal crosshair
        Line(ScopeCenterX, ScopeCenterY, 1, ScopeRadius * 2, 0.0, Dim); // the vertical one
        Symbol(TriangleSym, ScopeCenterX, ScopeCenterY, Green, 2); // own ship, nose up

        // The contacts - the honest picture only, heading-up (the frame's scope positions).
        foreach (var c in frame.Contacts)
        {
            var x = ScopeCenterX + (int)Math.Round(c.Scope.X * ScopeRadius);
            var y = ScopeCenterY + (int)Math.Round(c.Scope.Y * ScopeRadius);
            var color = ScopeColor(c);
            Symbol(ScopeSymbol(c.Identification), x, y, color, 2);

            if (c.IsSelected)
            {
                Bracket(x, y, White); // the selection brackets
            }

            if (c.Scope.Out)
            {
                // Beyond the current range: a tick pointing out of the ring, along the
                // contact's scope direction (the screen angle of its normalized position).
                var nx = (int)Math.Round(c.Scope.X * (ScopeRadius + 8));
                var ny = (int)Math.Round(c.Scope.Y * (ScopeRadius + 8));
                Line(x + nx / 2, y + ny / 2, 8, 2, Math.Atan2(c.Scope.Y, c.Scope.X), color);
            }
        }

        var rangeKm = frame.ScopeRangeM / 1000.0;
        Text($"RNG {rangeKm.ToString("F0", CultureInfo.InvariantCulture)}KM   N {frame.Contacts.Count}", ScopeCenterX - 100, ScopeCenterY + ScopeRadius + 14, 1.0, Dim);
        var selected = SelectedLabel(frame);
        if (selected is not null)
        {
            Text($"SEL : {selected}", ScopeCenterX - 100, ScopeCenterY + ScopeRadius + 30, 1.0, Green);
        }
    }

    private static Color ScopeColor(HudContactFrame c) => c.Identification switch
    {
        Identification.Hostile => Red,
        Identification.Friendly => Friendly,
        Identification.Unknown => Amber,
        _ => White, // Neutral
    };

    private static string[] ScopeSymbol(Identification identification) => identification switch
    {
        Identification.Hostile => DiamondSym,
        Identification.Friendly => CircleSym,
        Identification.Unknown => SquareSym,
        _ => TriangleSym, // Neutral
    };

    private void DrawStores(HudFrame frame)
    {
        const int x = 1250;
        var y = 560;
        const int step = 24;

        // Fuel: the percent + a bar that reddens as the tank empties.
        var fuelPct = frame.FuelFraction * 100.0;
        Text($"FUEL {fuelPct.ToString("F0", CultureInfo.InvariantCulture)}%", x, y, Scale, Green);
        var barX = x + 150;
        Rect(barX, y + 4, 124, 14, Dim);
        var fill = (int)Math.Round(120 * frame.FuelFraction);
        var fuelColor = frame.FuelFraction > 0.5 ? Green : frame.FuelFraction > 0.2 ? Amber : Red;
        if (fill > 0)
        {
            Rect(barX + 2, y + 6, fill, 10, fuelColor);
        }

        y += step;
        Text($"GUN {frame.GunAmmo}", x, y, Scale, Green);
        y += step;
        Text($"FLR {frame.Flares}   CHD {frame.Chaff}", x, y, Scale, Green);
        y += step;
        Text($"INTG {(frame.Integrity * 100.0).ToString("F0", CultureInfo.InvariantCulture)}%", x, y, Scale, frame.Integrity > 0.5 ? Green : Amber);
        y += step;

        // The carried racks (the frame's stores - spent racks are already dropped).
        var shown = Math.Min(frame.Stores.Count, 4);
        for (var i = 0; i < shown; i++)
        {
            var store = frame.Stores[i];
            var fox = store.FoxNumber > 0 ? $" ({store.FoxNumber})" : "";
            Text($"{Trunc(store.Name, 14)}  X{store.Count}{fox}", x, y, Scale, Green);
            y += step;
        }

        if (frame.Stores.Count > shown)
        {
            Text($"+{frame.Stores.Count - shown} MORE", x, y, Scale, Dim);
        }
    }

    private void DrawWarnings(HudFrame frame, float timeSeconds)
    {
        // The lamps blink at 2 Hz while active (the render clock - display-only, the sim never
        // sees it); dim green while quiet. The MAW lamp carries the inbound bearing when the
        // suite has an estimate (the warning points the way the threat is).
        var blink = (int)(timeSeconds * 2) % 2 == 0;
        const int x = 30;
        var y = 60;
        const int step = 30;

        Text("RWR", x, y, Scale, frame.Warnings.Rwr && blink ? Red : Dim);
        y += step;
        var mawText = frame.Warnings.InboundBearingDeg is { } bearing
            ? $"MAW {bearing.ToString("+0;-0;0", CultureInfo.InvariantCulture)}"
            : "MAW";
        Text(mawText, x, y, Scale, frame.Warnings.InboundMissile && blink ? Red : Dim);
        y += step;
        Text("GND", x, y, Scale, frame.Warnings.GroundRwr && blink ? Amber : Dim);
    }

    private void DrawTicker(HudFrame frame)
    {
        // The battle's most recent events, oldest first (the newest at the bottom), colored by
        // kind - the same feed the audio / haptics cues trigger off, so what is read and what
        // is heard stay in step.
        const int x = 430;
        const int bottom = 880;
        const int lineHeight = 18;
        var lines = Math.Min(frame.Ticker.Count, 4);
        for (var i = 0; i < lines; i++)
        {
            var line = frame.Ticker[frame.Ticker.Count - 1 - i]; // newest last in the frame -> drawn bottom-up
            var color = line.Type switch
            {
                SimEventType.Kill or SimEventType.Crash or SimEventType.Wipeout or SimEventType.Sunk or SimEventType.Fuel => Red,
                SimEventType.Launch or SimEventType.Hit or SimEventType.Miss or SimEventType.Decoy => Amber,
                _ => Dim,
            };
            var text = Trunc($"T+{line.Time.ToString("F1", CultureInfo.InvariantCulture)} {line.Message.ToUpperInvariant()}", 115);
            Text(text, x, bottom - (i + 1) * lineHeight, 1.0, color);
        }
    }

    // --- The primitives -------------------------------------------------------------------------

    private void Text(string s, int x, int y, double scale, Color color)
    {
        var px = x;
        foreach (var ch in s)
        {
            var rows = GlyphFont.Rows(ch);
            if (rows is not null)
            {
                for (var r = 0; r < rows.Length; r++)
                {
                    var row = rows[r];
                    for (var c = 0; c < row.Length; c++)
                    {
                        if (row[c] == '#')
                        {
                            _batch.Draw(_pixel, new Rectangle(px + (int)(c * scale), y + (int)(r * scale), (int)scale, (int)scale), color);
                        }
                    }
                }
            }

            px += (int)(GlyphFont.Advance * scale);
        }
    }

    private void TextRight(string s, int rightX, int y, double scale, Color color) =>
        Text(s, rightX - (int)GlyphFont.TextWidth(s, scale), y, scale, color);

    private void TextCenter(string s, int centerX, int y, double scale, Color color) =>
        Text(s, centerX - (int)(GlyphFont.TextWidth(s, scale) / 2), y, scale, color);

    private void Rect(int x, int y, int width, int height, Color color) =>
        _batch.Draw(_pixel, new Rectangle(x, y, width, height), color);

    private void Box(int x, int y, int width, int height, Color color)
    {
        Rect(x, y, width, 2, color);
        Rect(x, y + height - 2, width, 2, color);
        Rect(x, y, 2, height, color);
        Rect(x + width - 2, y, 2, height, color);
    }

    /// <summary>A line centered at (<paramref name="cx"/>, <paramref name="cy"/>) with the given
    /// length, thickness, and rotation (radians, clockwise-positive - the screen convention).</summary>
    private void Line(int cx, int cy, int length, int thickness, double rotationRad, Color color)
    {
        var rect = new Rectangle(0, 0, length, thickness);
        _batch.Draw(
            _pixel,
            new Vector2(cx, cy),
            rect,
            color,
            (float)rotationRad,
            new Vector2(length / 2f, thickness / 2f),
            1f,
            SpriteEffects.None,
            0f);
    }

    private void Circle(int cx, int cy, int radius, Color color)
    {
        for (var deg = 0; deg < 360; deg += 3)
        {
            var rad = deg * Math.PI / 180.0;
            var x = cx + (int)Math.Round(radius * Math.Sin(rad));
            var y = cy - (int)Math.Round(radius * Math.Cos(rad));
            _batch.Draw(_pixel, new Rectangle(x, y, 2, 2), color);
        }
    }

    /// <summary>A 5x5 glyph symbol centered at (<paramref name="cx"/>, <paramref name="cy"/>).</summary>
    private void Symbol(string[] pattern, int cx, int cy, Color color, int scale)
    {
        var size = pattern.Length * scale;
        var left = cx - size / 2;
        var top = cy - size / 2;
        for (var r = 0; r < pattern.Length; r++)
        {
            var row = pattern[r];
            for (var c = 0; c < row.Length; c++)
            {
                if (row[c] == '#')
                {
                    _batch.Draw(_pixel, new Rectangle(left + c * scale, top + r * scale, scale, scale), color);
                }
            }
        }
    }

    /// <summary>The four corner brackets around a scope contact (the selection).</summary>
    private void Bracket(int cx, int cy, Color color)
    {
        const int half = 9;
        const int arm = 4;
        Rect(cx - half, cy - half, arm, 2, color);
        Rect(cx - half, cy - half, 2, arm, color);
        Rect(cx + half - arm, cy - half, arm, 2, color);
        Rect(cx + half - 2, cy - half, 2, arm, color);
        Rect(cx - half, cy + half - 2, arm, 2, color);
        Rect(cx - half, cy + half - arm, 2, arm, color);
        Rect(cx + half - arm, cy + half - 2, arm, 2, color);
        Rect(cx + half - 2, cy + half - arm, 2, arm, color);
    }

    private static string Trunc(string s, int maxChars) =>
        s.Length <= maxChars ? s : s[..(maxChars - 1)] + ">";

    public void Dispose()
    {
        _batch.Dispose();
        _pixel.Dispose();
        GC.SuppressFinalize(this);
    }
}
