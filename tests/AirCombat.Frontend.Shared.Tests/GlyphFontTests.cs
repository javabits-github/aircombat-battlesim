using AirCombat.Frontend.Shared;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The procedural HUD font (<c>frontend-shared-core.md</c> section Shared conventions - no asset
/// pipeline): the glyph table's shape (7 rows x 5 cells, the classic dot-matrix grid), the
/// case-insensitive lookup, and the layout math both frontends' rasterizers share.
/// </summary>
public class GlyphFontTests
{
    [Fact]
    public void EveryGlyph_IsSevenRowsOfFiveCells()
    {
        // The table is hand-written data: the shape check is the typo guard (a row of the
        // wrong width or a missing row would corrupt the face silently at render time).
        foreach (var ch in "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .,:;-+=/%()<>!?'_[]#*")
        {
            Assert.True(GlyphFont.HasGlyph(ch), $"the table is missing '{ch}'");
            var rows = GlyphFont.Rows(ch);
            Assert.NotNull(rows);
            Assert.Equal(GlyphFont.GlyphHeight, rows!.Length);
            foreach (var row in rows)
            {
                Assert.Equal(GlyphFont.GlyphWidth, row.Length);
                Assert.Matches("^[.#]+$", row); // only lit / dark cells
            }
        }
    }

    [Fact]
    public void Lookup_IsCaseInsensitive()
    {
        Assert.True(GlyphFont.HasGlyph('a'));
        Assert.True(GlyphFont.HasGlyph('A'));
        Assert.True(GlyphFont.HasGlyph('7'));

        // The same glyph either way - the HUD renders uppercase; free text is safe.
        Assert.Equal(GlyphFont.Rows('A'), GlyphFont.Rows('a'));
    }

    [Fact]
    public void UnknownCharacters_HaveNoGlyph()
    {
        Assert.False(GlyphFont.HasGlyph('§')); // outside the table (a non-ASCII probe)
        Assert.Null(GlyphFont.Rows('§'));
        Assert.False(GlyphFont.HasGlyph('\n'));
    }

    [Fact]
    public void Space_IsAGlyph()
    {
        // Space carries a glyph (all-dark cells) so text with spaces rasterizes uniformly -
        // an unknown character would render as a space too, but space itself must be known.
        Assert.True(GlyphFont.HasGlyph(' '));
        var rows = GlyphFont.Rows(' ');
        Assert.All(rows!, row => Assert.Matches("^\\.{5}$", row));
    }

    [Fact]
    public void TextWidth_IsTheAdvancePerCharacter()
    {
        Assert.Equal(0.0, GlyphFont.TextWidth(""), 9);
        Assert.Equal(3 * GlyphFont.Advance, GlyphFont.TextWidth("ABC"), 9);
        Assert.Equal(6 * GlyphFont.Advance, GlyphFont.TextWidth("ABC", 2.0), 9); // scale doubles it
        Assert.Equal(14 * GlyphFont.Advance, GlyphFont.TextWidth("T+123.4S  SEED", 1.0), 9);
    }

    [Fact]
    public void Digits_AndTheHudVocabulary_AreCovered()
    {
        // The canonical HUD v1 list's own vocabulary must render: the tapes, the lamps, the
        // stores panel, the ticker.
        foreach (var word in new[]
        {
            "HDG", "SPD", "ALT", "FUEL", "GUN", "RWR", "MAW", "MANUAL", "AI", "SEED",
            "ENTER", "TAKES", "CONTROLS", "BATTLE", "OVER", "BLUE", "WINS", "AIM-120",
            "T+123.4S", "R 100KM", "FLR 30", "CHD 40", "TRACK 999", "0123456789",
        })
        {
            foreach (var ch in word)
            {
                Assert.True(GlyphFont.HasGlyph(ch), $"the HUD vocabulary needs '{ch}' (in '{word}')");
            }
        }
    }
}
