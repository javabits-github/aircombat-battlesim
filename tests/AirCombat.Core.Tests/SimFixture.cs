using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.EW;
using AirCombat.Core.Geo;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Core.Tests;

/// <summary>
/// Shared test fixtures for the whole core test suite: a conventional (non-stealth)
/// airframe, a standard flat-terrain test battle, and helpers to place aircraft and
/// fabricate sensor contacts. Every test file that needs a synthetic battle uses these
/// (via <c>using static SimFixture;</c>) instead of keeping its own copy, so the helpers
/// can't drift apart file by file.
///
/// The defaults match the historical per-file copies: a 40x40 km modern battle with the
/// bases at the 10% / 90% corners, clear weather, and a 300 m/s aircraft on 2 000 kg of
/// fuel. <see cref="Aircraft.Skill"/> defaults to 0.5 (the <c>Aircraft</c> default), so
/// setting it here is a no-op for tests that never tuned it.
/// </summary>
public static class SimFixture
{
    /// <summary>
    /// A conventional (non-stealth) airframe. <paramref name="radarRange"/> is the full
    /// model value by default; <paramref name="rcs"/>/ <paramref name="jammerRange"/> /
    /// <paramref name="jammerPower"/> / <paramref name="dataLink"/> /
    /// <paramref name="irstRange"/> / <paramref name="stealth"/> let a test express a
    /// stealth, jamming, no-datalink, IRST, or emission-control variant without a
    /// separate model. An unset <paramref name="jammerPower"/> falls back to the standard
    /// airborne jammer when a jammer range is declared (mirroring the JSON loader), so a
    /// model with <c>jammerRange &gt; 0</c> jams for real; a model without a jammer range
    /// has no power either, whatever <paramref name="jammerPower"/> says.
    /// <paramref name="militaryThrust"/> / <paramref name="maxThrust"/> lift the thrust
    /// (F3 seam): no airframe in the shipped catalog holds a real climb at the merge-speed
    /// band on the yo-yo up-leg's half throttle, so the climb-authority gate's positive
    /// path needs a thrust-rich fixture to exercise it.
    /// </summary>
    public static AircraftModel ConvModel(double radarRange = 45_000, double rcs = 1.0,
        double jammerRange = 0, bool dataLink = true, double irstRange = 0, bool stealth = false,
        double jammerPower = 0, double militaryThrust = 70_000, double maxThrust = 115_000,
        double length = 0, double wingspan = 0, double height = 0) => new()
    {
        Name = "Conv", Mass = 9500, WingArea = 42, Cd0 = 0.020, KInduced = 0.10,
        Length = length, Wingspan = wingspan, Height = height,
        MaxThrust = maxThrust, MilitaryThrust = militaryThrust, MaxG = 8, MaxSpeed = 590,
        StallSpeed = 130, FuelCapacity = 3200, Tsfc = 0.4288, FuelReserve = 400,
        MaxAltitude = 16_000, RadarRange = radarRange, VisualRange = 6_000,
        Rcs = rcs, JammerRange = jammerRange,
        JammerPower = jammerRange > 0 ? (jammerPower > 0 ? jammerPower : JammingPhysics.StandardPower) : 0.0,
        HasDataLink = dataLink, IrstRange = irstRange,
        Stealth = stealth,
    };

    /// <summary>
    /// A standard test battle: <paramref name="width"/>x <paramref name="depth"/> meters,
    /// bases at the 10% / 90% corners, flat terrain, clear weather. Pass
    /// <paramref name="weather"/> / <paramref name="terrain"/> to vary them.
    /// </summary>
    public static BattleSimulation NewSim(double width = 40_000, double depth = 40_000,
        Weather? weather = null, ITerrain? terrain = null) => new(1234)
    {
        Area = new BattleArea
        {
            Name = "Test", Era = Era.Modern, Width = width, Depth = depth,
            BlueBase = new Vec3(width * 0.10, depth * 0.10, 0),
            RedBase = new Vec3(width * 0.90, depth * 0.90, 0),
            Terrain = terrain ?? FlatTerrain.Instance,
            Geo = new GeoTransform(12.0, 115.0),
        },
        Weather = weather ?? Weather.Clear(),
    };

    /// <summary>
    /// An aircraft at <paramref name="pos"/> in <paramref name="faction"/>, 300 m/s, level,
    /// on a full tank (<paramref name="fuel"/> defaults to the model's capacity - the real
    /// scenarios start full, and since G3 mass is derived from fuel, a full tank keeps the
    /// fixture's mass equal to the model's baseline mass). <paramref name="model"/> defaults
    /// to <see cref="ConvModel"/>; <paramref name="loadout"/> defaults to empty.
    /// </summary>
    public static Aircraft NewAircraft(BattleSimulation sim, Faction faction, Vec3 pos,
        Loadout? loadout = null, AircraftModel? model = null,
        double heading = 0, double fuel = 3_200, double skill = 0.5) => new(sim.NextId())
    {
        Callsign = faction.ToString(),
        Faction = faction,
        Model = model ?? ConvModel(),
        Loadout = loadout ?? new Loadout(),
        Pos = pos,
        PrevPos = pos,
        PrevHeading = heading,
        PrevPitch = 0,
        PrevRoll = 0,
        // A synthetic aircraft has no captured flight step. Keep the previous-state
        // fields at the current pose, but mark them invalid so weapon geometry uses
        // the current envelope rather than inventing a swept path.
        PrevStateValid = false,
        Heading = heading,
        Speed = 300,
        Fuel = fuel,
        Skill = skill,
    };

    /// <summary>
    /// A sensor contact on <paramref name="target"/> as seen from <paramref name="from"/>,
    /// with a velocity estimate: the target flies at <paramref name="targetHeading"/>
    /// (rad, the heading convention) at <paramref name="speed"/> m/s. The IR launch gate
    /// (T4.3(b)) reads the estimated velocity to resolve the target's signature aspect, so
    /// tests of the aspect-scaled lock need a contact that carries one;
    /// <see cref="ContactOn"/> leaves it at zero (the unknown-aspect anchor).
    /// </summary>
    public static Contact ContactFlying(Aircraft target, Vec3 from, double targetHeading,
        double speed = 300, SensorType source = SensorType.Radar) => new()
    {
        TargetId = target.Id,
        EstimatedPosition = target.Pos,
        EstimatedVelocity = Vec3.FromHeading(targetHeading) * speed,
        Range = (target.Pos - from).Length,
        Quality = 1.0,
        Source = source,
    };

    /// <summary>
    /// A sensor contact on <paramref name="target"/> as seen from <paramref name="from"/>:
    /// the true position (a perfect estimate), the true range, full quality, from
    /// <paramref name="source"/>. Tests that need a noisy estimate override the fields.
    /// </summary>
    public static Contact ContactOn(Aircraft target, Vec3 from, SensorType source = SensorType.Radar) => new()
    {
        TargetId = target.Id,
        EstimatedPosition = target.Pos,
        Range = (target.Pos - from).Length,
        Quality = 1.0,
        Source = source,
    };

    /// <summary>The radio calls (message text) in the battle log, in order.</summary>
    public static List<string> RadioCalls(BattleSimulation sim) =>
        sim.Events.Where(e => e.Type == SimEventType.Radio).Select(e => e.Message).ToList();
}
