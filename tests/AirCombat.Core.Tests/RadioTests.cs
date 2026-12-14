using AirCombat.Core.AI;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Tests;

/// <summary>
/// Unit tests for the data-driven radio phrase system (<see cref="Radio"/>). These pin the
/// phrase table (each call kind maps to the right phrase, with placeholders substituted) and
/// the honest clock-position math (12 = ahead, 3 = right, 6 = behind, 9 = left, relative to
/// the pilot's own heading).
/// </summary>
public class RadioTests
{
    // --- Phrase table ----------------------------------------------------------

    [Fact]
    public void Phrase_Substitutes_The_Clock_Placeholder()
    {
        Assert.Equal("Contact at 6 o'clock", Radio.Phrase(RadioCallKind.Contact, clock: 6));
        Assert.Equal("Contact at 3 o'clock", Radio.Phrase(RadioCallKind.Contact, clock: 3));
    }

    [Fact]
    public void Phrase_Substitutes_The_Missile_Placeholder()
    {
        Assert.Equal("Maverick inbound", Radio.Phrase(RadioCallKind.MissileInbound, missile: "Maverick"));
        Assert.Equal("IR inbound", Radio.Phrase(RadioCallKind.MissileInbound, missile: "IR"));
    }

    [Fact]
    public void Phrase_Falls_Back_To_A_Generic_Missile_When_The_Name_Is_Missing()
    {
        Assert.Equal("missile inbound", Radio.Phrase(RadioCallKind.MissileInbound));
    }

    [Fact]
    public void Phrase_Substitutes_The_Fox_Placeholder()
    {
        Assert.Equal("Fox 1", Radio.Phrase(RadioCallKind.Fox, fox: 1));
        Assert.Equal("Fox 2", Radio.Phrase(RadioCallKind.Fox, fox: 2));
        Assert.Equal("Fox 3", Radio.Phrase(RadioCallKind.Fox, fox: 3));
    }

    public static TheoryData<MissileType, int> FoxNumbers => new()
    {
        { MissileTypes.Ir, 1 },
        { MissileTypes.Sarh, 2 },
        { MissileTypes.Arh, 3 },
        { MissileTypes.Sam, 0 },
    };

    [Theory]
    [MemberData(nameof(FoxNumbers))]
    public void FoxNumber_Maps_The_Guidance_Type_To_The_Fox_Call(MissileType type, int expected)
    {
        Assert.Equal(expected, type.FoxNumber);
    }

    [Theory]
    [InlineData(RadioCallKind.Bandit, "Bandit bandit")]
    [InlineData(RadioCallKind.Break, "Break break break")]
    [InlineData(RadioCallKind.WeaponsFree, "Weapons free")]
    [InlineData(RadioCallKind.WeaponsHeld, "Weapons held")]
    [InlineData(RadioCallKind.Rtb, "RTB, RTB")]
    [InlineData(RadioCallKind.Reform, "Merging, merging")]
    [InlineData(RadioCallKind.Guns, "Guns guns guns")]
    [InlineData(RadioCallKind.Bingo, "Bingo fuel")]
    [InlineData(RadioCallKind.Winchester, "Winchester")]
    public void Phrase_Returns_The_Static_Phrase_For_Kinds_Without_Placeholders(RadioCallKind kind, string expected)
    {
        Assert.Equal(expected, Radio.Phrase(kind));
    }

    // --- Clock position (honest: relative to the pilot's own heading) ----------

    private static readonly Vec3 Own = new(20_000, 20_000, 8_000);

    [Fact]
    public void ClockPosition_Dead_Ahead_Is_12()
    {
        // Facing north (heading 0); contact due north.
        Assert.Equal(12, Radio.ClockPosition(0, Own, Own + new Vec3(0, 5_000, 0)));
    }

    [Fact]
    public void ClockPosition_Due_Right_Is_3()
    {
        // Facing north; contact due east (90° clockwise = right).
        Assert.Equal(3, Radio.ClockPosition(0, Own, Own + new Vec3(5_000, 0, 0)));
    }

    [Fact]
    public void ClockPosition_Dead_Behind_Is_6()
    {
        // Facing north; contact due south.
        Assert.Equal(6, Radio.ClockPosition(0, Own, Own + new Vec3(0, -5_000, 0)));
    }

    [Fact]
    public void ClockPosition_Due_Left_Is_9()
    {
        // Facing north; contact due west (90° counter-clockwise = left).
        Assert.Equal(9, Radio.ClockPosition(0, Own, Own + new Vec3(-5_000, 0, 0)));
    }

    [Fact]
    public void ClockPosition_Is_Relative_To_The_Pilots_Heading()
    {
        // Facing east (heading 90°); a contact due east is dead ahead -> 12,
        // even though it is due right of a north-facing pilot.
        Assert.Equal(12, Radio.ClockPosition(Math.PI / 2, Own, Own + new Vec3(5_000, 0, 0)));
    }

    [Fact]
    public void ClockPosition_Wraps_Around_The_Back()
    {
        // Facing north; a contact 30° left of north (bearing 330°) is 11 o'clock.
        var contact = Own + Vec3.FromHeading(-Math.PI / 6) * 5_000;
        Assert.Equal(11, Radio.ClockPosition(0, Own, contact));
    }
}
