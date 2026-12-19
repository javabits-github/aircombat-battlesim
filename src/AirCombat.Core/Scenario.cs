using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>Declarative description of a squadron to deploy.</summary>
public sealed class SquadronSpec
{
    /// <summary>Squadron name (used to derive the aircraft callsigns).</summary>
    public required string Name { get; init; }
    /// <summary>Which side the squadron fights for.</summary>
    public required Faction Faction { get; init; }
    /// <summary>The airframe type to field.</summary>
    public required AircraftModel Model { get; init; }
    /// <summary>
    /// The weapons/countermeasure loadout for each aircraft. Optional: when null, each
    /// aircraft carries its airframe's default weapons (<see cref="AircraftModel.CreateLoadout"/>),
    /// so each type fields its own realistic load. Set it to override (e.g. a special
    /// mission loadout for one squadron).
    /// </summary>
    public Loadout? Loadout { get; init; }
    /// <summary>Where the squadron starts (meters).</summary>
    public required Vec3 Start { get; init; }
    /// <summary>The initial order (defaults to Hold).</summary>
    public SquadronOrder Order { get; init; } = new();
    /// <summary>Pilot skill 0..1 for the squadron's aircraft.</summary>
    public double Skill { get; init; } = 0.55;
    /// <summary>How many aircraft to field.</summary>
    public int Count { get; init; } = 4;
    /// <summary>
    /// The preferred combat altitude (meters) the squadron holds during engagement.
    /// Optional: when null, the built-in default (<see cref="Squadron.DefaultCombatAltitude"/>)
    /// applies. A jet that bleeds below it (from combat-turn energy bleed) climbs back up,
    /// so the fight is held at a realistic altitude instead of skimming the deck.
    /// </summary>
    public double? CombatAltitude { get; init; }
    /// <summary>
    /// The squadron's rules of engagement (I3). Defaults to
    /// <see cref="Roe.HostilesOnly"/> (fire only on confirmed hostiles - the discipline
    /// every existing scenario flies under); set <see cref="Roe.WeaponsFree"/> to model a
    /// permissive ROE. Only meaningful when the scenario runs the IFF model
    /// (<see cref="Scenario.Iff"/>).
    /// </summary>
    public Roe Roe { get; init; } = Roe.HostilesOnly;
}

/// <summary>Kind of ground unit to deploy.</summary>
public enum GroundUnitKind
{
    /// <summary>A fixed early-warning radar.</summary>
    Radar,
    /// <summary>A surface-to-air missile site.</summary>
    SamSite,
}

/// <summary>Declarative description of a ground unit to deploy.</summary>
public sealed class GroundUnitSpec
{
    /// <summary>Unit name.</summary>
    public required string Name { get; init; }
    /// <summary>Which side the unit belongs to.</summary>
    public required Faction Faction { get; init; }
    /// <summary>Where to place the unit (meters).</summary>
    public required Vec3 Position { get; init; }
    /// <summary>Whether to deploy a radar or a SAM site (defaults to SamSite).</summary>
    public GroundUnitKind Kind { get; init; } = GroundUnitKind.SamSite;

    /// <summary>Radar range in m (early-warning radar range, or SAM fire-control radar range).</summary>
    public double RadarRange { get; init; } = 60_000;

    /// <summary>Antenna elevation above ground in m (affects the radar horizon).</summary>
    public double Height { get; init; } = 50;

    /// <summary>Missiles per battery (SAM sites only).</summary>
    public int Missiles { get; init; } = 8;

    /// <summary>Seconds to reload one missile (SAM sites only).</summary>
    public double ReloadTime { get; init; } = 90;

    /// <summary>
    /// Ground speed in m/s. 0 = fixed station (default); &gt;0 = a mobile ground vehicle
    /// (e.g. a truck-mounted SAM or radar) that drives around the map.
    /// </summary>
    public double MaxSpeed { get; init; }
}

/// <summary>Declarative description of a surface ship to deploy.</summary>
public sealed class ShipSpec
{
    /// <summary>Ship name.</summary>
    public required string Name { get; init; }
    /// <summary>Which side the ship belongs to.</summary>
    public required Faction Faction { get; init; }
    /// <summary>Where to place the ship (meters).</summary>
    public required Vec3 Position { get; init; }

    /// <summary>Heading (rad, 0 = north, clockwise).</summary>
    public double Heading { get; init; }

    /// <summary>Maximum speed in m/s.</summary>
    public double MaxSpeed { get; init; } = 15.0;

    /// <summary>Fuel capacity in kg.</summary>
    public double FuelCapacity { get; init; } = 100_000;

    /// <summary>
    /// Area-defence SAMs loaded at deployment (I2). 0 (the default) = <b>unarmed</b> -
    /// the M9-era ship: dark, no picture, no RNG draws (the golden's invariant). A
    /// positive value arms the ship with the generic "SAM" catalog type and switches its
    /// fire-control radar on (the build loop owns the wiring).
    /// </summary>
    public int Missiles { get; init; }

    /// <summary>Fire-control radar range in m (the area-defence picture, I2).</summary>
    public double RadarRange { get; init; } = 70_000;
}

/// <summary>
/// Declarative description of a piece of civilian (non-combatant) traffic to deploy (I3).
/// A civilian airframe carries <see cref="Air.Classification.Civilian"/>: the sensors stamp
/// it <see cref="Sensors.Identification.Neutral"/> regardless of coalition (the identification
/// is sensor-independent), it carries no weapons, and it flies a fixed transit (no pilot - the
/// pilot-less flight model holds its heading and altitude). It is the traffic the rules of
/// engagement are meant to protect: a permissive ROE that engages it commits a violation.
/// </summary>
public sealed class CivilianSpec
{
    /// <summary>Callsign prefix (the aircraft are "<c>Name 1</c>", "<c>Name 2</c>", ...).</summary>
    public required string Name { get; init; }
    /// <summary>
    /// Which side the traffic belongs to (attribution only - a civilian's identification is
    /// <see cref="Sensors.Identification.Neutral"/> whichever coalition it flies for). Defaults
    /// to <see cref="Faction.Blue"/>.
    /// </summary>
    public Faction Faction { get; init; } = Faction.Blue;
    /// <summary>The airframe type (any model - a transport, a patrol, a private jet).</summary>
    public required AircraftModel Model { get; init; }
    /// <summary>Where the traffic starts (meters; Z = the transit altitude).</summary>
    public required Vec3 Start { get; init; }
    /// <summary>The transit heading (rad, the <see cref="Vec3.HeadingOf"/> convention; 0 = north).</summary>
    public double Heading { get; init; }
    /// <summary>The transit speed (m/s).</summary>
    public double Speed { get; init; } = 200;
    /// <summary>How many aircraft to field.</summary>
    public int Count { get; init; } = 1;
}

/// <summary>
/// A battle setup: a map (by era or explicit), weather, the squadrons and ground
/// units to deploy. <see cref="Build"/> produces a runnable <see cref="BattleSimulation"/>.
/// </summary>
public sealed class Scenario
{
    /// <summary>Display name of the scenario.</summary>
    public required string Name { get; init; }

    /// <summary>Combat era - sets the default map size if no explicit area is given.</summary>
    public Era Era { get; init; } = Era.Modern;

    /// <summary>Optional explicit map (overrides the era default). Load one with MapLoader.</summary>
    public BattleArea? Area { get; init; }

    /// <summary>
    /// The missile types available in the battle (defaults to the four built-ins). Supply
    /// a catalog loaded from <c>data/missiles</c> to make the weapons data-driven; the
    /// airframes' default loadouts and the SAM sites resolve their missiles against it.
    /// </summary>
    public MissileCatalog MissileCatalog { get; init; } = MissileCatalog.Default;

    /// <summary>
    /// The base launch aggressiveness for the battle's pilots (0..1): the fraction of a
    /// missile's launch range at which a pilot fires. 1.0 = fire as soon as the target is
    /// in envelope; a lower value (e.g. 0.9) makes pilots wait until the target is closer
    /// before firing, trading reach for a better shot. Each pilot's own
    /// <see cref="AI.Pilot.LaunchRangePct"/> is derived from this base with a small
    /// per-pilot spread, so different pilots behave differently.
    /// </summary>
    public double LaunchRangePct { get; init; } = 1.0;

    /// <summary>
    /// The base sensor-range gate for the battle's pilots (0..1): the fraction of a
    /// pilot's own (weather-adjusted) radar range within which a long-range (radar-guided)
    /// missile may be launched. 1.0 = no gate (the missile's own launch range governs);
    /// a lower value makes pilots wait until the contact is within that fraction of their
    /// radar range before firing a radar-guided missile, so the target is well inside the
    /// sensor picture rather than at its edge. IR missiles are unaffected. The default
    /// 0.95 is a mild conservatism chosen from full-battle measurement: it keeps the
    /// realistic pitbull behaviour while matching the no-gate battle's lethality with a
    /// better hit rate and fewer wasted (expired) missiles. Each pilot's own
    /// <see cref="AI.Pilot.SensorRangePct"/> is derived from this base with a small
    /// per-pilot spread, so different pilots behave differently.
    /// </summary>
    public double SensorRangePct { get; init; } = 0.95;

    /// <summary>
    /// Whether this battle runs the IFF / identification model (I3). When <b>false</b> (the
    /// default - every existing scenario), the sensors detect only the opposing faction (the
    /// enemies-only invariant), contacts carry no identification, and the weapons gates are
    /// the bare faction checks: the battle is bit-for-bit the pre-I3 simulation, so the golden
    /// and every canonical leg are unchanged <i>by construction</i>. When <b>true</b>,
    /// same-coalition and civilian traffic are detected and stamped with an
    /// <see cref="Sensors.Identification"/>, and the ROE gates read it - enabling friendly /
    /// unknown / neutral contacts, the ROE-violation log, and (under a permissive ROE)
    /// blue-on-blue. A capability, not a per-entity flag: it is the scenario that decides
    /// whether identification is modelled at all.
    /// </summary>
    public bool Iff { get; init; }

    /// <summary>
    /// Return a copy of this scenario that uses the given map (e.g. a loaded heightmap
    /// map). The scenario's unit placements are scaled proportionally to the map's size
    /// relative to the size they were designed for (the current area if one is set, else
    /// the era default), so a battle keeps the same relative geometry on a larger or
    /// smaller map - e.g. the Skirmish's 40x40 placements spread to the corners of a
    /// 400x400 map instead of clustering in one corner. Altitude (Z) is left unchanged.
    /// </summary>
    public Scenario WithArea(BattleArea area)
    {
        // The size the placements were designed for: the current area if one is set (a
        // scenario's constructor keeps its area and placements consistent), else the era
        // default. Scaling relative to this keeps a re-sized map's geometry proportional,
        // and is a no-op (scale 1.0) when the map matches that size.
        var (designW, designD) = Area is { } a ? (a.Width, a.Depth) : BattleArea.SizeForEra(Era);
        var sx = area.Width / designW;
        var sy = area.Depth / designD;

        return new()
        {
            Name = Name,
            Era = Era,
            Area = area,
            Weather = Weather,
            Squadrons = Squadrons.Select(s => new SquadronSpec
            {
                Name = s.Name,
                Faction = s.Faction,
                Model = s.Model,
                Loadout = s.Loadout,
                Start = Scale(s.Start, sx, sy),
                Order = new SquadronOrder
                {
                    Kind = s.Order.Kind,
                    TargetId = s.Order.TargetId,
                    EscortId = s.Order.EscortId,
                    Point = s.Order.Point is { } p ? Scale(p, sx, sy) : null,
                },
                Skill = s.Skill,
                Count = s.Count,
                CombatAltitude = s.CombatAltitude,
                Roe = s.Roe,
            }).ToList(),
            GroundUnits = GroundUnits.Select(g => new GroundUnitSpec
            {
                Name = g.Name,
                Faction = g.Faction,
                Position = Scale(g.Position, sx, sy),
                Kind = g.Kind,
                RadarRange = g.RadarRange,
                Height = g.Height,
                Missiles = g.Missiles,
                ReloadTime = g.ReloadTime,
                MaxSpeed = g.MaxSpeed,
            }).ToList(),
            Ships = Ships.Select(sh => new ShipSpec
            {
                Name = sh.Name,
                Faction = sh.Faction,
                Position = Scale(sh.Position, sx, sy),
                Heading = sh.Heading,
                MaxSpeed = sh.MaxSpeed,
                FuelCapacity = sh.FuelCapacity,
                Missiles = sh.Missiles,
                RadarRange = sh.RadarRange,
            }).ToList(),
            Civilians = Civilians.Select(c => new CivilianSpec
            {
                Name = c.Name,
                Faction = c.Faction,
                Model = c.Model,
                Start = Scale(c.Start, sx, sy),
                Heading = c.Heading,
                Speed = c.Speed,
                Count = c.Count,
            }).ToList(),
            Seed = Seed,
            MissileCatalog = MissileCatalog,
            LaunchRangePct = LaunchRangePct,
            SensorRangePct = SensorRangePct,
            Iff = Iff,
        };
    }

    /// <summary>Scale a placement's horizontal coordinates (leaving altitude Z unchanged).</summary>
    private static Vec3 Scale(Vec3 v, double sx, double sy) => new(v.X * sx, v.Y * sy, v.Z);

    /// <summary>Return a copy of this scenario that uses the given missile catalog.</summary>
    public Scenario WithMissileCatalog(MissileCatalog catalog) => new()
    {
        Name = Name,
        Era = Era,
        Area = Area,
        Weather = Weather,
        Squadrons = Squadrons,
        GroundUnits = GroundUnits,
        Ships = Ships,
        Civilians = Civilians,
        Seed = Seed,
        MissileCatalog = catalog,
        LaunchRangePct = LaunchRangePct,
        SensorRangePct = SensorRangePct,
        Iff = Iff,
    };

    /// <summary>Return a copy of this scenario with the given base launch aggressiveness.</summary>
    public Scenario WithLaunchPct(double pct) => new()
    {
        Name = Name,
        Era = Era,
        Area = Area,
        Weather = Weather,
        Squadrons = Squadrons,
        GroundUnits = GroundUnits,
        Ships = Ships,
        Civilians = Civilians,
        Seed = Seed,
        MissileCatalog = MissileCatalog,
        LaunchRangePct = pct,
        SensorRangePct = SensorRangePct,
        Iff = Iff,
    };

    /// <summary>Return a copy of this scenario with the given base sensor-range gate.</summary>
    public Scenario WithSensorPct(double pct) => new()
    {
        Name = Name,
        Era = Era,
        Area = Area,
        Weather = Weather,
        Squadrons = Squadrons,
        GroundUnits = GroundUnits,
        Ships = Ships,
        Civilians = Civilians,
        Seed = Seed,
        MissileCatalog = MissileCatalog,
        LaunchRangePct = LaunchRangePct,
        SensorRangePct = pct,
        Iff = Iff,
    };

    /// <summary>
    /// Return a copy of this scenario that fights in the given weather (e.g. a
    /// <see cref="Weather.StormVarying"/> for a battle whose conditions change over time).
    /// </summary>
    public Scenario WithWeather(Weather weather) => new()
    {
        Name = Name,
        Era = Era,
        Area = Area,
        Weather = weather,
        Squadrons = Squadrons,
        GroundUnits = GroundUnits,
        Ships = Ships,
        Civilians = Civilians,
        Seed = Seed,
        MissileCatalog = MissileCatalog,
        LaunchRangePct = LaunchRangePct,
        SensorRangePct = SensorRangePct,
        Iff = Iff,
    };

    /// <summary>The weather for the battle (defaults to clear).</summary>
    public Weather Weather { get; init; } = Weather.Clear();
    /// <summary>The squadrons to deploy.</summary>
    public required List<SquadronSpec> Squadrons { get; init; }
    /// <summary>The ground units to deploy (defaults to none).</summary>
    public List<GroundUnitSpec> GroundUnits { get; init; } = new();
    /// <summary>The ships to deploy (defaults to none).</summary>
    public List<ShipSpec> Ships { get; init; } = new();
    /// <summary>
    /// The civilian (non-combatant) traffic to deploy (I3; defaults to none). Civilian
    /// airframes carry <see cref="Air.Classification.Civilian"/>, fly a fixed transit (no
    /// pilot), and are stamped <see cref="Sensors.Identification.Neutral"/> by the sensors -
    /// the traffic a permissive ROE must not engage. Only meaningful when the scenario runs
    /// the IFF model (<see cref="Iff"/>); with it off the traffic is still spawned, but the
    /// enemies-only sensors never see it (the pre-I3 invariant).
    /// </summary>
    public List<CivilianSpec> Civilians { get; init; } = new();
    /// <summary>The RNG seed (determinism - the same seed reproduces the same battle).</summary>
    public int Seed { get; init; } = 20_261_116;

    /// <summary>
    /// Build a runnable <see cref="BattleSimulation"/> from this scenario. When a
    /// <paramref name="campaign"/> is supplied (K3), any squadron whose faction + name the
    /// campaign carries state for fields its <b>survivors</b> instead of a fresh formation:
    /// the persisted aircraft spawn at the spec's start with the state they carry as-is
    /// (callsigns, fuel, stores, wounds, skill - hard attrition), and the spec's
    /// <see cref="SquadronSpec.Count"/> / <see cref="SquadronSpec.Loadout"/> /
    /// <see cref="SquadronSpec.Skill"/> yield to the record. A record with no survivors
    /// means the squadron was wiped and stays wiped; a squadron the campaign has no state
    /// for fields a fresh formation (the reinforcement path). With no campaign (every
    /// existing caller) the build is byte-for-byte the pre-K3 one, so the golden holds by
    /// construction.
    /// </summary>
    public BattleSimulation Build(Campaign? campaign = null)
    {
        var area = Area ?? MapLoader.ForEra(Era);
        var sim = new BattleSimulation(Seed) { Area = area, Weather = Weather, MissileCatalog = MissileCatalog, IffEnabled = Iff };

        foreach (var spec in Squadrons)
        {
            var squadron = new Squadron { Name = spec.Name, Faction = spec.Faction,
                CombatAltitude = spec.CombatAltitude ?? Squadron.DefaultCombatAltitude,
                Roe = spec.Roe };
            var home = area.BasePosition(spec.Faction);
            // Face the *opposite* faction's base (not our own): a squadron's initial
            // heading should point toward the enemy, so the battle starts converging.
            var enemyBase = area.BasePosition(spec.Faction == Faction.Blue ? Faction.Red : Faction.Blue);
            var towardEnemy = Vec3.HeadingOf(enemyBase - spec.Start);

            // K3 - the campaign overlay: persisted survivors replace the fresh spawn when
            // the campaign carries state for this squadron (faction + name). The record's
            // presence is the switch (an empty survivor list = wiped, stays wiped); the
            // spawn convention (start + formation offset, heading at the enemy, cruise
            // speed) is the scenario's - what carries is the airframe's state.
            var persisted = campaign?.GetSquadron(spec.Faction, spec.Name);
            if (persisted is not null)
            {
                for (var i = 0; i < persisted.Aircraft.Count; i++)
                {
                    var p = persisted.Aircraft[i];
                    var a = new Aircraft(sim.NextId())
                    {
                        Callsign = p.Callsign,
                        Faction = spec.Faction,
                        Model = p.Model,
                        Loadout = p.CreateLoadout(),
                        Pos = spec.Start + new Vec3(i * 150, 0, 0),
                        Heading = towardEnemy,
                        Speed = 300,
                        Skill = p.Skill,
                        Fuel = p.Fuel,
                        Integrity = p.Integrity,
                        Subsystems = new AircraftSubsystems
                        {
                            Engine = p.Engine,
                            Radar = p.Radar,
                            FlightControls = p.FlightControls,
                            Pilot = p.Pilot,
                        },
                    };
                    sim.Aircraft.Add(a);
                    squadron.Members.Add(a);
                }
            }
            else
            {
                for (var i = 0; i < spec.Count; i++)
                {
                    var a = new Aircraft(sim.NextId())
                    {
                        Callsign = $"{spec.Name} {i + 1}",
                        Faction = spec.Faction,
                        Model = spec.Model,
                        // An explicit loadout overrides; otherwise the aircraft carries its
                        // airframe's default weapons (a fresh copy per aircraft, its named
                        // missiles resolved against the battle's catalog).
                        Loadout = spec.Loadout?.Clone() ?? spec.Model.CreateLoadout(MissileCatalog),
                        Pos = spec.Start + new Vec3(i * 150, 0, 0),
                        Heading = towardEnemy,
                        Speed = 300,
                        Skill = spec.Skill,
                        Fuel = spec.Model.FuelCapacity,
                    };
                    sim.Aircraft.Add(a);
                    squadron.Members.Add(a);
                }
            }

            sim.Squadrons.Add(squadron);
            foreach (var m in squadron.Members)
            {
                // Per-pilot launch aggressiveness: the squadron leader (role 0) fires at
                // the full base fraction; each wingman is a step more conservative, so
                // different pilots in the same element behave differently (a leader takes
                // the edge-of-envelope shot while wingmen wait for a closer one). The
                // spread is small and deterministic, so the base value stays the dominant
                // knob and the battle stays reproducible.
                var role = squadron.RoleOf(m);
                var launchPct = Math.Clamp(LaunchRangePct - 0.05 * role, 0.5, 1.0);
                var sensorPct = Math.Clamp(SensorRangePct - 0.05 * role, 0.5, 1.0);
                // Skill-scaled reaction time (1-3 s): a top-skill pilot reacts in ~1 s, a
                // poor one in ~3 s. Pure function of skill, no RNG, so the battle stays
                // deterministic. (See AI.Pilot.ReactionTime.)
                var reaction = Math.Clamp(3.0 - m.Skill * 2.0, 1.0, 3.0);
                var pilot = new AI.Pilot { Aircraft = m, Squadron = squadron, LaunchRangePct = launchPct, SensorRangePct = sensorPct, ReactionTime = reaction };
                sim.AddPilot(pilot);
                sim.AddEwSuite(new EW.ElectronicWarfareSuite { Aircraft = m });
            }
            // Apply the scenario's initial order. This sets Squadron.Order (which
            // defaults to Hold) and notifies each pilot, so the leader enters Engage
            // and wingmen enter Loiter as intended.
            squadron.SetOrder(sim, spec.Order);
        }

        foreach (var spec in GroundUnits)
        {
            var mobile = spec.MaxSpeed > 0;
            GroundUnit g = spec.Kind == GroundUnitKind.Radar
                ? new GroundRadar(sim.NextId())
                {
                    Name = spec.Name, Faction = spec.Faction, Position = spec.Position,
                    Range = spec.RadarRange, Height = spec.Height,
                    MaxSpeed = spec.MaxSpeed, Fuel = mobile ? 800 : 0,
                }
                : new SamSite(sim.NextId(), MissileCatalog.Find("SAM") ?? MissileTypes.Sam, spec.Missiles)
                {
                    Name = spec.Name, Faction = spec.Faction, Position = spec.Position,
                    RadarRange = spec.RadarRange, Height = spec.Height, ReloadTime = spec.ReloadTime,
                    MaxSpeed = spec.MaxSpeed, Fuel = mobile ? 800 : 0,
                };
            sim.AddGroundUnit(g);
            // X2: place the unit on the terrain (Z = ground + antenna) from the first
            // tick, so the ground sensors see the correct elevation immediately.
            g.SyncToTerrain(sim);
        }

        foreach (var spec in Ships)
        {
            // I2: an armed ship carries the generic "SAM" catalog type for its area defence
            // and runs its fire-control radar (the scenario switches it on - the same
            // resolution the SAM sites use); an unarmed ship stays dark, exactly as the
            // M9-era ship was (no picture, no RNG draws - the golden's invariant).
            var sam = spec.Missiles > 0 ? MissileCatalog.Find("SAM") ?? MissileTypes.Sam : null;
            sim.Ships.Add(new Ship(sim.NextId(), spec.Missiles)
            {
                Name = spec.Name, Faction = spec.Faction, Pos = spec.Position,
                Heading = spec.Heading, MaxSpeed = spec.MaxSpeed,
                FuelCapacity = spec.FuelCapacity, Fuel = spec.FuelCapacity,
                Sam = sam,
                // The deployment magazine is the full load (I2): the area defence fires it
                // and reloads back up to it (ReloadTime per round - the SAM site's pattern).
                MaxMissiles = spec.Missiles,
                RadarRange = spec.RadarRange,
                RadarState = sam is not null ? RadarState.Search : RadarState.Off,
            });
        }

        foreach (var spec in Civilians)
        {
            // I3: civilian traffic - non-combatant aircraft (Classification.Civilian) with no
            // pilot. The pilot-less flight model holds their heading and altitude (a fixed
            // transit), they carry no weapons, and the sensors stamp them Neutral regardless of
            // coalition (the identification is sensor-independent). They are the traffic a
            // permissive ROE must not engage; a faction that deploys no military aircraft can
            // still field them, and they count toward its strength (a documented simplification -
            // no current scenario fields civilians alongside an all-civilian faction).
            for (var i = 0; i < spec.Count; i++)
            {
                var a = new Aircraft(sim.NextId())
                {
                    Callsign = $"{spec.Name} {i + 1}",
                    Faction = spec.Faction,
                    Classification = Classification.Civilian,
                    Model = spec.Model,
                    Loadout = new Loadout(0, 0, 0), // no weapons - traffic, not a combatant
                    Pos = spec.Start + new Vec3(i * 150, 0, 0),
                    Heading = spec.Heading,
                    Speed = spec.Speed,
                    Fuel = spec.Model.FuelCapacity,
                };
                sim.Aircraft.Add(a);
            }
        }

        // Record the starting strength so a faction that deploys no aircraft can't be
        // "wiped out" on tick one (L5).
        sim.RecordStartingAircraft();
        sim.RaiseEvent(SimEventType.Info, $"Battle start: {Name} — {sim.Weather.Summary}");
        return sim;
    }
}

/// <summary>Built-in scenarios.</summary>
public static class Scenarios
{
    /// <summary>
    /// Default prototype battle: two Fencer squadrons per faction in a 40x40 km WVR box.
    /// Blue advances on the center; Red meets them. One aircraft type, as per the prototype scope.
    /// The Fencer model is passed in (the core library is location-agnostic and does not
    /// resolve <c>data/aircraft</c> itself); callers load it from
    /// <c>data/aircraft/fencer.json</c>.
    ///
    /// The box is an explicit 40x40 (not the 400x400 modern era default): the Fencer's
    /// short-range weapons (8-18 km launch) and the watchable default terminal view fit the
    /// smaller box, and the prototype's 2000-tick tests expect the merge to happen within
    /// them. The multi-type <see cref="ModernBattle"/> and the real-world maps use the full
    /// 400x400 modern box, where the long-range BVR weapons need the space.
    /// </summary>
    public static Scenario Skirmish(AircraftModel fencer, int seed = 20_261_116)
    {
        var c = new Vec3(20_000, 20_000, 0); // center of the 40x40 WVR box
        // No explicit loadout: each Fencer carries its airframe's default weapons
        // (from fencer.json), so the prototype battle uses the data-driven load.

        return new Scenario
        {
            Name = "Skirmish",
            Era = Era.Modern,
            // An explicit 40x40 box (not the 400x400 modern era default) - see the summary.
            Area = BattleArea.ForEra(Era.Modern, 40_000),
            Weather = Weather.Clear(),
            Seed = seed,
            Squadrons = new List<SquadronSpec>
            {
                new()
                {
                    Name = "Viper", Faction = Faction.Blue, Model = fencer,
                    Start = new Vec3(5_000, 5_000, 8_000),
                    Order = new SquadronOrder { Kind = OrderKind.Engage, Point = c + new Vec3(0, 0, 9_000) },
                    Skill = 0.6,
                },
                new()
                {
                    Name = "Hawkeye", Faction = Faction.Blue, Model = fencer,
                    Start = new Vec3(6_000, 7_000, 10_000),
                    Order = new SquadronOrder { Kind = OrderKind.Hold },
                    Skill = 0.55,
                },
                new()
                {
                    Name = "Raptor", Faction = Faction.Red, Model = fencer,
                    Start = new Vec3(35_000, 35_000, 8_000),
                    Order = new SquadronOrder { Kind = OrderKind.Engage, Point = c + new Vec3(0, 0, 8_000) },
                    Skill = 0.5,
                },
                new()
                {
                    Name = "Ghostrider", Faction = Faction.Red, Model = fencer,
                    Start = new Vec3(34_000, 33_000, 10_000),
                    Order = new SquadronOrder { Kind = OrderKind.Engage, Point = c + new Vec3(0, 0, 10_000) },
                    Skill = 0.5,
                },
            },
            GroundUnits = StandardGroundUnits(),
            Ships = StandardShips(),
        };
    }

    /// <summary>
    /// A modern, multi-type air battle: fields twelve of the data-driven aircraft in the
    /// JSON roster in a balanced Blue/Red split (the Fencer is the skirmish default and is
    /// not fielded here). Era-appropriate (Modern) - the twelve airframes are all modern
    /// jets. Demonstrates the data-driven breadth: new types are added as JSON and fielded
    /// here without any per-type code.
    /// </summary>
    public static Scenario ModernBattle(IReadOnlyDictionary<string, AircraftModel> roster, int seed = 20_261_116, double scale = 1.0)
    {
        // A balanced split of the twelve types: US air-superiority/multirole on
        // Blue, the Russian types on Red. Any type missing from the roster is simply not
        // fielded.
        var blue = new[] { "F-22 Raptor", "F-35C Lightning II", "F-35A Lightning II", "F-15EX Eagle II", "F-16 Fighting Falcon", "F/A-18F Super Hornet" };
        var red = new[] { "Su-35S Flanker-E", "MiG-29 Fulcrum", "Su-30SM Flanker-H", "Su-34 Fullback", "MiG-31 Foxhound", "MiG-35 Fulcrum-E" };
        // 12 000 m (~39 400 ft, a FL400-class high-altitude BVR deployment) rather than the
        // 8 000 m this scenario opened at: the modern jets deploy and fight at cruise altitude,
        // and the higher start gives the missile energy model a richer launch regime (less climb
        // to spend, a longer effective envelope). centerAltitude tracks the deployment band's
        // midpoint (12 000 / 14 000 -> 13 000), the same relationship the 8 000 / 10 000 ->
        // 9 000 pairing had.
        return EraBattle(Era.Modern, "Modern", roster, blue, red, seed, scale,
            baseAltitude: 12_000, centerAltitude: 13_000, withGround: true);
    }

    /// <summary>
    /// A World War II multi-type air battle: eight propeller fighters in a balanced
    /// Blue/Red split (Allied on Blue, Axis on Red) in the small (10x10 km) WWII area.
    /// Pure air combat - no ground defenses or ships (the era predates them in this sim):
    /// guns-only props with no radar, no data link, and no countermeasures.
    /// </summary>
    public static Scenario WWII(IReadOnlyDictionary<string, AircraftModel> roster, int seed = 20_261_116, double scale = 1.0)
    {
        var blue = new[] { "P-51D Mustang", "Spitfire Mk IX", "F4U-4 Corsair", "Yak-9" };
        var red = new[] { "Bf 109 G-6", "Fw 190 A-8", "A6M5 Zero", "Bf 110 C-4" };
        return EraBattle(Era.WorldWarTwo, "WWII", roster, blue, red, seed, scale,
            baseAltitude: 3_000, centerAltitude: 4_000, withGround: false);
    }

    /// <summary>
    /// A cold-war multi-type air battle: eight early jets in a balanced Blue/Red split
    /// (US on Blue, Soviet on Red) in the 20x20 km cold-war area, with the standard
    /// ground defenses and ships. The jets carry the era's early missiles (AIM-9B,
    /// AIM-7B, AIM-4C, R-3, R-5) and have radar but no data link.
    /// </summary>
    public static Scenario ColdWar(IReadOnlyDictionary<string, AircraftModel> roster, int seed = 20_261_116, double scale = 1.0)
    {
        var blue = new[] { "F-86F Sabre", "F-4C Phantom II", "F-5E Tiger II", "F-104S Starfighter" };
        var red = new[] { "MiG-15bis", "MiG-21bis", "Su-15", "MiG-23ML" };
        return EraBattle(Era.ColdWar, "Cold War", roster, blue, red, seed, scale,
            baseAltitude: 6_000, centerAltitude: 7_000, withGround: true);
    }

    /// <summary>
    /// The shared multi-type era battle: fields the named types from the JSON roster in a
    /// balanced Blue/Red split in an era-sized area. The 40x40 modern placement geometry
    /// is scaled to the era box (<c>posScale = eraSize/40000*scale</c>), so the same
    /// relative layout works at every era size; a non-unit scale gets an explicit
    /// (proportionally scaled) area, while scale 1 uses the era default. Each type carries
    /// its own airframe's default weapons (from its JSON), so the airframes fight with
    /// distinct, era-appropriate loads.
    /// </summary>
    private static Scenario EraBattle(Era era, string eraLabel, IReadOnlyDictionary<string, AircraftModel> roster,
        string[] blue, string[] red, int seed, double scale,
        double baseAltitude, double centerAltitude, bool withGround)
    {
        var (size, _) = BattleArea.SizeForEra(era);
        var posScale = (size / 40_000) * scale; // map the 40x40 placement geometry to the era box
        var c = new Vec3(size / 2 * scale, size / 2 * scale, centerAltitude); // center of the (size*scale)^2 area, at altitude

        var squadrons = new List<SquadronSpec>();
        AddTypeSquadrons(squadrons, roster, blue, Faction.Blue, c, posScale, baseAltitude);
        AddTypeSquadrons(squadrons, roster, red, Faction.Red, c, posScale, baseAltitude);

        return new Scenario
        {
            Name = scale == 1.0 ? $"{eraLabel} Multi-Type" : $"{eraLabel} Multi-Type (×{scale:0} area)",
            Era = era,
            // The era default area is always the era size; a non-unit scale needs an
            // explicit (proportionally scaled) area so the placements line up with the box.
            Area = scale == 1.0 ? null : ScaledEraArea(era, scale),
            Weather = Weather.Clear(),
            Seed = seed,
            Squadrons = squadrons,
            // WWII is a pure air battle (the era predates ground defenses in this sim);
            // the later eras get the standard ground/ship deployment, scaled to the box.
            GroundUnits = withGround ? StandardGroundUnits(posScale) : new(),
            Ships = withGround ? StandardShips(posScale) : new(),
        };
    }

    /// <summary>
    /// An era-default area scaled by <paramref name="scale"/> in each dimension - e.g. a
    /// x0.1 modern battle is a 40x40 km WVR box (the default, x1, is the 400x400 km BVR
    /// box). The airfields keep the era default's fractional corner placement (10% / 90%).
    /// </summary>
    private static BattleArea ScaledEraArea(Era era, double scale)
    {
        var def = BattleArea.ForEra(era);
        var w = def.Width * scale;
        var d = def.Depth * scale;
        return new BattleArea
        {
            Name = def.Name,
            Era = def.Era,
            Width = w,
            Depth = d,
            BlueBase = new Vec3(w * 0.10, d * 0.10, 0),
            RedBase = new Vec3(w * 0.90, d * 0.90, 0),
            Terrain = def.Terrain,
            Geo = def.Geo,
        };
    }

    /// <summary>
    /// Add a squadron for each named type (skipping any missing from the roster), spread
    /// along a diagonal from the faction's corner toward the center. The horizontal
    /// positions are the 40x40 modern geometry scaled by <paramref name="scale"/>; the
    /// starting altitude is <paramref name="baseAltitude"/> (alternating +2 km per slot),
    /// so an era with lower ceilings (WWII props) can start lower than the modern jets.
    /// </summary>
    private static void AddTypeSquadrons(List<SquadronSpec> squadrons,
        IReadOnlyDictionary<string, AircraftModel> roster, string[] typeNames, Faction faction,
        Vec3 center, double scale, double baseAltitude = 8_000)
    {
        var slot = 0;
        foreach (var name in typeNames)
        {
            if (!roster.TryGetValue(name, out var model)) continue; // skip types not in the roster
            var x = (faction == Faction.Blue ? 5_000 + slot * 1_500 : 35_000 - slot * 1_500) * scale;
            var y = (faction == Faction.Blue ? 5_000 + slot * 1_500 : 35_000 - slot * 1_500) * scale;
            // "F-35C Lightning II" -> "F-35C". A short manufacturer prefix ("Bf 109 G-6")
            // takes two tokens ("Bf 109") so two types from the same maker don't share a
            // callsign.
            var tokens = name.Split(' ');
            var squadName = tokens.Length > 1 && tokens[0].Length <= 2
                ? $"{tokens[0]} {tokens[1]}"
                : tokens[0];
            squadrons.Add(new SquadronSpec
            {
                Name = squadName,
                Faction = faction,
                Model = model,
                // No explicit loadout: each aircraft carries its airframe's default weapons.
                Start = new Vec3(x, y, baseAltitude + (slot % 2) * 2_000),
                Order = new SquadronOrder { Kind = OrderKind.Engage, Point = center },
                Skill = 0.55,
                Count = 2,
            });
            slot++;
        }
    }

    /// <summary>
    /// The standard ground-defense deployment (two early-warning radars, two SAM batteries,
    /// two mobile truck-mounted SAMs) shared by the built-in scenarios.
    /// </summary>
    private static List<GroundUnitSpec> StandardGroundUnits(double scale = 1.0) => new()
    {
        new() { Name = "Blue Early Warning", Faction = Faction.Blue, Kind = GroundUnitKind.Radar,
                Position = new Vec3(4_000 * scale, 7_000 * scale, 0), RadarRange = 60_000, Height = 100 },
        new() { Name = "Blue SAM Battery", Faction = Faction.Blue, Kind = GroundUnitKind.SamSite,
                Position = new Vec3(9_000 * scale, 9_000 * scale, 0), Missiles = 8 },
        new() { Name = "Red Early Warning", Faction = Faction.Red, Kind = GroundUnitKind.Radar,
                Position = new Vec3(36_000 * scale, 33_000 * scale, 0), RadarRange = 60_000, Height = 100 },
        new() { Name = "Red SAM Battery", Faction = Faction.Red, Kind = GroundUnitKind.SamSite,
                Position = new Vec3(31_000 * scale, 31_000 * scale, 0), Missiles = 8 },
        // Mobile ground vehicles: truck-mounted SAMs that roam the map.
        new() { Name = "Blue Mobile SAM", Faction = Faction.Blue, Kind = GroundUnitKind.SamSite,
                Position = new Vec3(12_000 * scale, 4_000 * scale, 0), Missiles = 4, MaxSpeed = 20 },
        new() { Name = "Red Mobile SAM", Faction = Faction.Red, Kind = GroundUnitKind.SamSite,
                Position = new Vec3(28_000 * scale, 36_000 * scale, 0), Missiles = 4, MaxSpeed = 20 },
    };

    /// <summary>The standard surface-ship deployment shared by the built-in scenarios.</summary>
    private static List<ShipSpec> StandardShips(double scale = 1.0) => new()
    {
        new() { Name = "Blue Frigate", Faction = Faction.Blue,
                Position = new Vec3(2_000 * scale, 20_000 * scale, 0), Heading = 0, MaxSpeed = 15 },
        new() { Name = "Red Corvette", Faction = Faction.Red,
                Position = new Vec3(38_000 * scale, 20_000 * scale, 0), Heading = Math.PI, MaxSpeed = 20 },
    };
}
