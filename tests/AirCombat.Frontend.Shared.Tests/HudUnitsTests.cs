using AirCombat.Core;

namespace AirCombat.Frontend.Shared.Tests;

/// <summary>
/// The display-unit conversions' contract (the US/NATO feet + knots convention): the
/// exact SI definitions (1 ft = 0.3048 m, 1 kt = 1852 m / 3600 s), the instrument
/// readouts' rounding (the 10 ft altimeter step, whole knots), and the Mach derivation's
/// agreement with the flight model's own speed of sound.
/// </summary>
public class HudUnitsTests
{
    [Fact]
    public void The_Conversions_Match_The_Exact_Definitions()
    {
        // The constants are the definitions, not approximations: 1/0.3048 and 3600/1852.
        Assert.Equal(3.280839895013123, HudUnits.FeetPerMeter, 9);
        Assert.Equal(1.9438444924406046, HudUnits.KnotsPerMs, 9);

        Assert.Equal(3.280839895013123, HudUnits.Feet(1.0), 9);     // 1 m = 3.28084 ft
        Assert.Equal(1.9438444924406046, HudUnits.Knots(1.0), 9);   // 1 m/s = 1.94384 kt
        Assert.Equal(194.38444924406046, HudUnits.Knots(100.0), 6); // 100 m/s = 194.4 kt
        Assert.Equal(10_000.0, HudUnits.Feet(3048.0), 9);           // 3048 m = 10,000 ft exactly
    }

    [Fact]
    public void The_Readouts_Round_The_Way_The_Instruments_Do()
    {
        // The altimeter's step: 8000 m = 26,246.72 ft -> 26,250 ft (nearest 10 ft).
        Assert.Equal(26_250.0, HudUnits.AltitudeReadoutFt(8000.0));
        // The exact-foot case rounds to itself.
        Assert.Equal(10_000.0, HudUnits.AltitudeReadoutFt(3048.0));
        // The airspeed readout: whole knots (123.4 m/s = 239.87 kt -> 240 kt).
        Assert.Equal(240.0, HudUnits.SpeedReadoutKts(123.4));
        Assert.Equal(0.0, HudUnits.SpeedReadoutKts(0.0));
    }

    [Fact]
    public void Mach_Rides_The_Flight_Models_Own_Speed_Of_Sound()
    {
        // The same derivation Aircraft.FlightModel uses (FlightModel.SpeedOfSound at the
        // jet's altitude): at the sonic speed itself, Mach reads 1 — at any altitude.
        Assert.Equal(1.0, HudUnits.Mach(FlightModel.SpeedOfSound(0.0), 0.0), 9);
        Assert.Equal(1.0, HudUnits.Mach(FlightModel.SpeedOfSound(11_000.0), 11_000.0), 9);
        Assert.Equal(2.0, HudUnits.Mach(2 * FlightModel.SpeedOfSound(15_000.0), 15_000.0), 9);
    }
}
