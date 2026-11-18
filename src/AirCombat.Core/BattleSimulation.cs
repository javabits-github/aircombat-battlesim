using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>
/// The authoritative battle state and fixed-timestep loop. Owns all aircraft, missiles,
/// squadrons, ground units, the map and the weather. Deterministic for a given seed and
/// input sequence.
///
/// Tick order (matters):
///   1. air sensors      → own contact pictures (stealth, jamming, weather, terrain)
///   2. ground sensors   → radar contacts (horizon, terrain, stealth, jamming)
///   3. data link        → merge own + allied air + allied ground into each picture
///   4. EW suites        → RWR, MAW, countermeasures, jammer
///   5. ground AI        → SAM target selection + launch + reload
///   6. pilots           → tactics (use the merged picture + MAW)
///   7. physics          → flight model (weather, terrain)
///   8. weapons          → missile guidance + proximity fuse
///   9. wipeouts / end
/// </summary>
public sealed class BattleSimulation
{
    public double Time { get; private set; }
    public required BattleArea Area { get; init; }
    public Weather Weather { get; set; } = Weather.Clear();

    public List<Aircraft> Aircraft { get; } = new();
    public List<Missile> Missiles { get; } = new();
    public List<Squadron> Squadrons { get; } = new();
    public List<GroundUnit> GroundUnits { get; } = new();
    public List<Ship> Ships { get; } = new();
    public List<Bullet> Bullets { get; } = new();
    public List<SimEvent> Events { get; } = new();

    /// <summary>
    /// Every dynamic object in the battle as a unified <see cref="IEntity"/>: aircraft,
    /// missiles, ground units (stations + vehicles), ships and bullets. This is the view
    /// the terminal HUD, the TacView exporter and any future front-end consume.
    /// </summary>
    public IEnumerable<IEntity> AllEntities
    {
        get
        {
            foreach (var a in Aircraft) yield return a;
            foreach (var m in Missiles) yield return m;
            foreach (var g in GroundUnits) yield return g;
            foreach (var s in Ships) yield return s;
            foreach (var b in Bullets) yield return b;
        }
    }

    public Random Rng { get; }
    public WeaponsSystem Weapons { get; }
    public SensorSystem Sensors { get; }
    public DataLink DataLink { get; }
    public GroundSensorSystem GroundSensors { get; }
    public bool BattleOver { get; private set; }
    public string? Result { get; private set; }

    private int _nextId = 1;

    /// <summary>
    /// The next battle-wide unique entity id. Every dynamic object (aircraft, ground
    /// units, ships, missiles, bullets) draws its <see cref="IEntity.Id"/> from this
    /// single counter so ids never collide across kinds.
    /// </summary>
    public int NextId() => _nextId++;

    private readonly Dictionary<int, Pilot> _pilots = new();
    private readonly Dictionary<int, ElectronicWarfareSuite> _ewSuites = new();

    public BattleSimulation(int seed)
    {
        Rng = new Random(seed);
        Weapons = new WeaponsSystem(this);
        Sensors = new SensorSystem(this);
        DataLink = new DataLink(this);
        GroundSensors = new GroundSensorSystem(this);
    }

    public Pilot AddPilot(Pilot p)
    {
        _pilots[p.Aircraft.Id] = p;
        return p;
    }

    /// <summary>The pilot for an aircraft, or null if it has none (a pilot-less aircraft).</summary>
    public Pilot? GetPilot(int aircraftId) =>
        _pilots.TryGetValue(aircraftId, out var p) ? p : null;

    public ElectronicWarfareSuite AddEwSuite(ElectronicWarfareSuite s)
    {
        _ewSuites[s.Aircraft.Id] = s;
        return s;
    }

    public ElectronicWarfareSuite? GetEwSuite(int aircraftId) =>
        _ewSuites.TryGetValue(aircraftId, out var s) ? s : null;

    public GroundUnit AddGroundUnit(GroundUnit g)
    {
        GroundUnits.Add(g);
        return g;
    }

    public Aircraft? GetAircraft(int id) => Aircraft.FirstOrDefault(a => a.Id == id);

    public GroundUnit? GetGroundUnit(int id) => GroundUnits.FirstOrDefault(g => g.Id == id);

    public Ship? GetShip(int id) => Ships.FirstOrDefault(s => s.Id == id);

    public void RaiseEvent(SimEventType type, string message) =>
        Events.Add(new SimEvent(Time, type, message));

    /// <summary>A live, non-decoyed missile currently inbound on an aircraft, if any.</summary>
    public Missile? IncomingMissileOn(int aircraftId)
    {
        var a = GetAircraft(aircraftId);
        if (a is not { Alive: true }) return null;
        foreach (var m in Missiles)
        {
            if (m.State == MissileState.Dead || m.Decoyed || m.TargetId != aircraftId) continue;
            if ((m.Pos - a.Pos).Length < 7_000) return m;
        }
        return null;
    }

    /// <summary>The nearest live enemy SAM site whose launch envelope contains the aircraft.</summary>
    public SamSite? ThreateningSam(int aircraftId)
    {
        var a = GetAircraft(aircraftId);
        if (a is not { Alive: true }) return null;

        SamSite? best = null;
        var bestD = double.MaxValue;
        foreach (var g in GroundUnits)
        {
            if (g is not SamSite s || !s.Alive || s.Faction == a.Faction) continue;
            if (s.Missiles <= 0) continue;
            var d = (a.Pos - s.Position).Length;
            if (d < s.Missile.LaunchRange && d < bestD)
            {
                best = s;
                bestD = d;
            }
        }
        return best;
    }

    /// <summary>
    /// The faction's combined ground radar picture (best contact per target), used by
    /// SAM sites for target selection and shared with friendly aircraft via data link.
    /// </summary>
    public List<Contact> GroundPicture(Faction faction)
    {
        var dict = new Dictionary<int, Contact>();
        foreach (var g in GroundUnits)
        {
            if (!g.Alive || g.Faction != faction) continue;
            var contacts = g switch
            {
                GroundRadar gr => gr.Contacts,
                SamSite s => s.Contacts,
                _ => null,
            };
            if (contacts == null) continue;
            foreach (var c in contacts)
            {
                if (!dict.TryGetValue(c.TargetId, out var existing) || c.Quality > existing.Quality)
                    dict[c.TargetId] = c;
            }
        }
        return dict.Values.ToList();
    }

    public int AliveCount(Faction faction) => Aircraft.Count(a => a.Alive && a.Faction == faction);

    /// <summary>Advance the battle by one fixed step.</summary>
    public void Tick(double dt)
    {
        if (BattleOver) return;
        Time += dt;

        // 1. Air sensors.
        Sensors.UpdateContacts();

        // 2. Ground sensors.
        GroundSensors.Update();

        // 3. Data link.
        DataLink.Update();

        // 4. EW / self-protection.
        foreach (var ew in _ewSuites.Values) ew.Update(this);

        // 5. Ground AI + movement (mobile units drive; SAM sites run their fire control).
        foreach (var g in GroundUnits)
            g.Update(this, dt);

        // 5b. Surface ships steam.
        foreach (var s in Ships)
            s.Update(this, dt);

        // 6. Pilots decide.
        foreach (var p in _pilots.Values) p.Update(this, dt);

        // 7. Physics (weather + terrain).
        foreach (var a in Aircraft)
        {
            if (!a.Alive) continue;
            var wasAlive = a.Alive;
            var ground = Area.Terrain.HeightAt(a.Pos.X, a.Pos.Y);
            // A pilot-less aircraft (added without a pilot) flies wings-level, no climb.
            var pilot = _pilots.TryGetValue(a.Id, out var p) ? p : null;
            FlightModel.Step(a, pilot?.TurnCommand ?? 0.0, pilot?.ClimbCommand ?? 0.0, dt, Weather, ground);
            // The only way physics kills an aircraft is a terrain impact (missile
            // kills happen in the weapons step below), so a death here is a crash.
            if (wasAlive && !a.Alive)
                RaiseEvent(SimEventType.Crash, $"{a.Callsign} crashed into terrain");
        }

        // 8. Weapons.
        Weapons.StepMissiles(dt);
        Weapons.StepBullets(dt);

        // 9. Squadron wipeouts and battle end.
        foreach (var s in Squadrons)
        {
            if (s.IsWipedOut && !s.WipeoutReported)
            {
                s.WipeoutReported = true;
                RaiseEvent(SimEventType.Wipeout, $"Squadron {s.Name} wiped out");
            }
        }

        var blue = AliveCount(Faction.Blue);
        var red = AliveCount(Faction.Red);
        if (blue == 0 || red == 0)
        {
            BattleOver = true;
            Result = blue == 0 && red == 0 ? "Mutual destruction" : blue == 0 ? "Red wins" : "Blue wins";
            RaiseEvent(SimEventType.Wipeout, $"Battle over: {Result}");
        }
    }
}
