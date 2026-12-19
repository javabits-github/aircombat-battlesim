using AirCombat.Core.AI;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core;

/// <summary>
/// The authoritative battle state and fixed-timestep loop. Owns all aircraft, missiles,
/// squadrons, ground units, the map and the weather. Deterministic for a given seed and
/// input sequence.
///
/// Tick order (matters):
///   1. air sensors      -> own contact pictures (stealth, jamming, weather, terrain)
///   2. ground sensors   -> radar contacts (horizon, terrain, stealth, jamming)
///   3. data link        -> merge own + allied air + allied ground into each picture
///   4. EW suites        -> RWR, MAW, countermeasures, jammer
///   5. ground AI        -> SAM target selection + launch + reload
///   6. pilots           -> tactics (use the merged picture + MAW)
///   7. physics          -> flight model (weather, terrain)
///   8. weapons          -> missile guidance + proximity fuse
///   9. wipeouts / end
///
/// Jamming lag (X12, two ticks since T3.2(b)): the sensors (steps 1-2) read each target's
/// jammer state (<c>ew.Jamming</c>), but the EW suites that *set* that state run later
/// (step 4); and since T3.2(b) the suites set it from the pilot's jammer-scheduling
/// decision (<c>a.JammerOn</c>), which the pilots (step 6) write even later. So the
/// sensors act on the pilot's decision from *two* ticks ago. This is deliberate and
/// acceptable for a fixed-step sim (a jammer's state changes over seconds, not ticks).
/// Do NOT "fix" it by reordering the EW suites to run before the sensors: the RWR depends
/// on the sensor picture (step 3b), which depends on the jamming, which depends on the
/// RWR - reordering would close a feedback loop.
/// </summary>
public sealed class BattleSimulation
{
    /// <summary>Elapsed battle time (seconds).</summary>
    public double Time { get; private set; }
    /// <summary>The battle space (map) this battle is fought in.</summary>
    public required BattleArea Area { get; init; }
    /// <summary>Current weather (affects sensors and the flight model).</summary>
    public Weather Weather { get; set; } = Weather.Clear();

    /// <summary>All aircraft in the battle (both factions).</summary>
    public List<Aircraft> Aircraft { get; } = new();
    /// <summary>All missiles in flight.</summary>
    public List<Missile> Missiles { get; } = new();
    /// <summary>All squadrons.</summary>
    public List<Squadron> Squadrons { get; } = new();
    /// <summary>All ground units (radars, SAM sites, mobile vehicles).</summary>
    public List<GroundUnit> GroundUnits { get; } = new();
    /// <summary>All ships.</summary>
    public List<Ship> Ships { get; } = new();
    /// <summary>All gun bullets in flight.</summary>
    public List<Bullet> Bullets { get; } = new();
    /// <summary>The running log of battle events.</summary>
    public List<SimEvent> Events { get; } = new();

    /// <summary>
    /// Diagnostic records of midcourse datalink lock losses (see <see cref="LockLoss"/>).
    /// Populated by the weapons system when a radar-guided missile's datalink picture is
    /// lost and it goes pitbull. Never consumed by the simulation logic - for analysis only.
    /// </summary>
    public List<LockLoss> LockLosses { get; } = new();

    /// <summary>
    /// Diagnostic records of every weapon shot's terminal resolution (see <see cref="Shot"/>):
    /// each missile and gun round, with its launcher/target factions, outcome, and closest
    /// approach. Populated by the weapons system as shots resolve. Never consumed by the
    /// simulation logic - for analysis only (the T3.5 validation harness).
    /// </summary>
    public List<Shot> ShotRecords { get; } = new();

    /// <summary>
    /// Every dynamic object in the battle as a unified <see cref="IEntity"/>: aircraft,
    /// missiles, ground units (stations + vehicles), ships and bullets. This is the view
    /// the terminal HUD, the TacView exporter and any future front-end consume.
    /// </summary>
    public IEnumerable<IEntity> AllEntities
    {
        get
        {
            // Materialized snapshot (not a lazy iterator): the underlying lists are mutable,
            // so a lazy iterator would throw InvalidOperationException if they changed mid-
            // enumeration (e.g. a missile spawned while a consumer is iterating). A fresh
            // snapshot per access is safe and cheap at our entity counts.
            var list = new List<IEntity>(
                Aircraft.Count + Missiles.Count + GroundUnits.Count + Ships.Count + Bullets.Count);
            foreach (var a in Aircraft) list.Add(a);
            foreach (var m in Missiles) list.Add(m);
            foreach (var g in GroundUnits) list.Add(g);
            foreach (var s in Ships) list.Add(s);
            foreach (var b in Bullets) list.Add(b);
            return list;
        }
    }

    /// <summary>The seeded RNG - the single source of all randomness (determinism).</summary>
    public Random Rng { get; }
    /// <summary>
    /// The battle's RNG seed (K4) - battle metadata, stored inert: it seeds <see cref="Rng"/>
    /// and nothing else reads it, so no tick path, no RNG draw, and no outcome depends on
    /// exposing it. Consumers that label a battle (the after-action report, a replay header,
    /// a campaign mission record) read it off the sim instead of threading it separately.
    /// </summary>
    public int Seed { get; }
    /// <summary>
    /// The number of ticks the battle has run (M1 - the input log's tick index, 1-based:
    /// during a tick it is the index of the tick being run). Inert battle metadata, stored
    /// like <see cref="Seed"/>: no tick path, no RNG draw, and no outcome depends on it -
    /// the input-log snapshot and the replay driver read it to place player intent on the
    /// tick timeline.
    /// </summary>
    public int TickCount { get; private set; }
    /// <summary>
    /// The player-input log (M1 - the manual-flight seam): every player-intent channel -
    /// the manual flight values of the player's jets, their weapon / countermeasure /
    /// selection commands, and any squadron orders - recorded per tick (a sparse log: a tick
    /// with no player intent carries no entry). A replay file (format 2) captures it and a
    /// replay re-applies it (<see cref="ApplyInputs"/>), so a battle with a player jet is
    /// fully replayable from scenario + seed + the log. AI-driven battles never write to it.
    /// </summary>
    public List<InputLogEntry> InputLog { get; } = new();
    /// <summary>
    /// The missile types available in this battle (defaults to the four built-ins). This is
    /// the injection point for data-driven weapons: a scenario (or the terminal, from
    /// <c>data/missiles</c>) supplies a catalog, and the sensors, SAM sites, and airframes'
    /// default loadouts resolve their missiles against it.
    /// </summary>
    public MissileCatalog MissileCatalog { get; init; } = MissileCatalog.Default;
    /// <summary>
    /// Whether this battle runs the IFF / identification model (I3). <b>False</b> (the
    /// default - every existing scenario) keeps the enemies-only detection invariant and the
    /// bare faction weapons gates, so the battle is bit-for-bit the pre-I3 simulation.
    /// <b>True</b> turns on same-coalition / civilian detection, the contact identification,
    /// and the ROE gates (friendly / unknown / neutral contacts, the ROE-violation log, and
    /// blue-on-blue under a permissive ROE). Set from <see cref="Scenario.Iff"/> at build
    /// time; it is a battle-wide capability, not a per-entity flag.
    /// </summary>
    public bool IffEnabled { get; init; }
    /// <summary>The weapons system (missile launch, guidance, guns).</summary>
    public WeaponsSystem Weapons { get; }
    /// <summary>The air sensor system (radar / IR / visual).</summary>
    public SensorSystem Sensors { get; }
    /// <summary>The faction data link (shares contacts between allies).</summary>
    public DataLink DataLink { get; }
    /// <summary>The ground sensor system (ground radars).</summary>
    public GroundSensorSystem GroundSensors { get; }
    /// <summary>Whether the battle has reached a decisive outcome.</summary>
    public bool BattleOver { get; private set; }
    /// <summary>A human-readable result string once the battle is over (e.g. "Blue wins").</summary>
    public string? Result { get; private set; }

    // How many aircraft each faction had when the battle started (L5). -1 = unknown
    // (a directly-constructed sim that never called RecordStartingAircraft), in which
    // case the old "zero alive = wiped out" rule applies.
    private int _blueStartingAircraft = -1;
    private int _redStartingAircraft = -1;

    /// <summary>
    /// Records how many aircraft each faction currently has, as its starting strength.
    /// Call once after all aircraft are added (<see cref="Scenario.Build"/> does this).
    /// A faction that started with zero aircraft can never be "wiped out", so a
    /// one-sided battle (e.g. air vs. ground defenses) ends only when the side that
    /// actually had aircraft is destroyed - instead of ending on tick one.
    /// </summary>
    public void RecordStartingAircraft()
    {
        _blueStartingAircraft = AliveCount(Faction.Blue);
        _redStartingAircraft = AliveCount(Faction.Red);
    }

    private int _nextId = 1;

    /// <summary>
    /// The next battle-wide unique entity id. Every dynamic object (aircraft, ground
    /// units, ships, missiles, bullets) draws its <see cref="IEntity.Id"/> from this
    /// single counter so ids never collide across kinds.
    /// </summary>
    public int NextId() => _nextId++;

    private readonly Dictionary<int, Pilot> _pilots = new();
    private readonly Dictionary<int, ElectronicWarfareSuite> _ewSuites = new();
    // Insertion-ordered mirrors of the dictionaries above. Dictionary enumeration order is
    // stable in practice (insertion order, no removals) but not spec-guaranteed across
    // runtimes; the tick iterates these lists so determinism doesn't rest on it (L7).
    private readonly List<Pilot> _pilotOrder = new();
    private readonly List<ElectronicWarfareSuite> _ewOrder = new();
    // M1: the aircraft under manual control at the last input snapshot - the release
    // detector. A jet that left manual control (released, destroyed, or landed) gets an
    // explicit off-record, so a replay knows to hand it back to the AI. No RNG.
    private readonly HashSet<int> _manualPrev = new();
    // M1: suppresses order recording while a replay re-applies recorded entries (the
    // replayed session must not double-record the orders it re-issues; the flight and
    // command channels are logged by the tick snapshot regardless - the replayed session's
    // log mirrors the inputs it was fed).
    private bool _replayingInputs;

    /// <summary>Create a simulation with a seeded RNG and its subsystems. The <c>Area</c> is set in the object initializer.</summary>
    public BattleSimulation(int seed)
    {
        Seed = seed;
        Rng = new Random(seed);
        Weapons = new WeaponsSystem(this);
        Sensors = new SensorSystem(this);
        DataLink = new DataLink(this);
        GroundSensors = new GroundSensorSystem(this);
    }

    /// <summary>
    /// F1: observer-only launch-gate telemetry (see <see cref="LaunchGateStats"/>): the
    /// per-reason tally of every refused missile-launch attempt, across both gate layers.
    /// A pure side-channel - it reads the gate decisions and never mutates sim state, the
    /// event log, or the RNG, so the battle fingerprint and the replays are untouched by
    /// it; it is never an input to a decision.
    /// </summary>
    public LaunchGateStats LaunchGate { get; } = new();

    /// <summary>Register a pilot (keyed by its aircraft's id) and return it.</summary>
    public Pilot AddPilot(Pilot p)
    {
        _pilots[p.Aircraft.Id] = p;
        _pilotOrder.Add(p);
        return p;
    }

    /// <summary>The pilot for an aircraft, or null if it has none (a pilot-less aircraft).</summary>
    public Pilot? GetPilot(int aircraftId) =>
        _pilots.TryGetValue(aircraftId, out var p) ? p : null;

    /// <summary>
    /// I3: whether the squadron <paramref name="shooter"/> belongs to is permitted, by its rules
    /// of engagement, to release weapons at <paramref name="contact"/> - the identification the
    /// shooter's own picture carries decides (honest sensing: no truth read of the target). A
    /// pilot-less airframe defaults to <see cref="Roe.HostilesOnly"/>, the restrictive doctrine.
    /// The weapons release gates consult this (only when <see cref="IffEnabled"/>); the pilot's
    /// targeting gates call <see cref="RoeRules.Permits"/> with the squadron ROE directly.
    /// </summary>
    internal bool RoePermits(Aircraft shooter, Contact contact)
    {
        var roe = _pilots.TryGetValue(shooter.Id, out var p) ? p.Squadron.Roe : Roe.HostilesOnly;
        return RoeRules.Permits(roe, contact.Identification);
    }

    /// <summary>Register an EW suite (keyed by its aircraft's id) and return it.</summary>
    public ElectronicWarfareSuite AddEwSuite(ElectronicWarfareSuite s)
    {
        _ewSuites[s.Aircraft.Id] = s;
        _ewOrder.Add(s);
        return s;
    }

    /// <summary>The EW suite for an aircraft, or null if it has none.</summary>
    public ElectronicWarfareSuite? GetEwSuite(int aircraftId) =>
        _ewSuites.TryGetValue(aircraftId, out var s) ? s : null;

    // --- RWR tracking pictures (D3) ---------------------------------------------
    //
    // The RWR asks "is any enemy radar tracking me?" The naive answer scans every
    // enemy's contact list for my id - O(N^2*C) per tick. Instead we invert it once per
    // tick into two maps (tracked-aircraft-id -> the first tracker), so each suite's RWR
    // is an O(1) lookup. "First tracker" = earliest in the aircraft / ground-unit list,
    // which is exactly what the old per-aircraft scan (break on first match) reported.
    // A sensor only ever contacts enemies, so a recorded tracker is always hostile.

    private readonly Dictionary<int, int> _airRwrTracker = new();
    private readonly Dictionary<int, int> _groundRwrTracker = new();

    // The sensor generation bumps whenever the air or ground sensors run. The RWR maps
    // record the generation they were built for; an EW suite (or any reader) rebuilds
    // them only when the sensors have run since the last build. This keeps the maps
    // fresh whether the EW suite is driven by a full Tick or called directly (as the
    // unit tests do), without rebuilding once per suite.
    private int _sensorGen;
    private int _rwrBuiltForGen = -1;

    /// <summary>Increments each time the air or ground sensors produce a new picture.</summary>
    public void BumpSensorGeneration() => _sensorGen++;

    /// <summary>The sensor generation the RWR maps were last built for.</summary>
    public int RwrBuiltForGen => _rwrBuiltForGen;

    /// <summary>The current sensor generation.</summary>
    public int SensorGen => _sensorGen;

    /// <summary>
    /// Rebuild the RWR tracking maps from the current sensor pictures. Call after the
    /// air and ground sensors have run (the tick does this; an EW suite also calls it
    /// lazily when the sensors have run since the last build).
    /// </summary>
    public void BuildRwrPictures()
    {
        _rwrBuiltForGen = _sensorGen;
        _airRwrTracker.Clear();
        foreach (var e in Aircraft)
        {
            if (!e.Alive) continue;
            // Emission control (T2.4b): an aircraft with its radar off is not an emitter.
            // This matters for coasted contacts: a track last updated by the radar coasts
            // (labelled Source = Radar) for up to 3 s after the radar switches off, so
            // without this a silent stealth jet would keep appearing on the target's RWR
            // for the whole coast window after it went quiet.
            if (!e.RadarOn) continue;
            foreach (var c in e.OwnContacts)
            {
                if (c.Source != SensorType.Radar) continue;
                // First tracker wins: the old scan broke on the earliest matching enemy.
                if (!_airRwrTracker.ContainsKey(c.TargetId))
                    _airRwrTracker[c.TargetId] = e.Id;
            }
        }

        _groundRwrTracker.Clear();
        foreach (var g in GroundUnits)
        {
            if (!g.Alive) continue;
            var contacts = g switch
            {
                GroundRadar gr => gr.Contacts,
                SamSite s => s.Contacts,
                _ => null,
            };
            if (contacts == null) continue;
            foreach (var c in contacts)
                if (!_groundRwrTracker.ContainsKey(c.TargetId))
                    _groundRwrTracker[c.TargetId] = g.Id;
        }
    }

    /// <summary>The id of the (enemy) aircraft whose radar is tracking this one, or null.</summary>
    public int? GetAirRwrTracker(int aircraftId) =>
        _airRwrTracker.TryGetValue(aircraftId, out var id) ? id : null;

    /// <summary>The id of the (enemy) ground unit whose radar is tracking this one, or null.</summary>
    public int? GetGroundRwrTracker(int aircraftId) =>
        _groundRwrTracker.TryGetValue(aircraftId, out var id) ? id : null;

    /// <summary>Add a ground unit (radar, SAM site, or mobile vehicle) and return it.</summary>
    public GroundUnit AddGroundUnit(GroundUnit g)
    {
        GroundUnits.Add(g);
        return g;
    }

    // --- id indexes (D4) ---------------------------------------------------------
    //
    // GetAircraft/GetGroundUnit/GetShip are called O(N)x per tick (pilot target lookups,
    // weapons target/launcher lookups, EW), so a linear FirstOrDefault scan is O(N^2).
    // These indexes make each lookup O(1). Aircraft/ground/ships are added once (in
    // Scenario.Build) and never removed - they die (Alive=false) but stay in the lists -
    // so the lists only grow during setup and are stable during the battle. The indexes
    // are rebuilt lazily when the list count changes, which covers setup additions and any
    // test that mutates the lists directly, at O(N) cost only when the population changes.

    private Dictionary<int, Aircraft>? _aircraftById;
    private Dictionary<int, GroundUnit>? _groundUnitById;
    private Dictionary<int, Ship>? _shipById;

    /// <summary>The aircraft with the given id, or null if there is none.</summary>
    public Aircraft? GetAircraft(int id)
    {
        if (_aircraftById == null || _aircraftById.Count != Aircraft.Count)
        {
            _aircraftById = new Dictionary<int, Aircraft>(Aircraft.Count);
            foreach (var a in Aircraft) _aircraftById[a.Id] = a;
        }
        return _aircraftById.TryGetValue(id, out var hit) ? hit : null;
    }

    /// <summary>The ground unit with the given id, or null if there is none.</summary>
    public GroundUnit? GetGroundUnit(int id)
    {
        if (_groundUnitById == null || _groundUnitById.Count != GroundUnits.Count)
        {
            _groundUnitById = new Dictionary<int, GroundUnit>(GroundUnits.Count);
            foreach (var g in GroundUnits) _groundUnitById[g.Id] = g;
        }
        return _groundUnitById.TryGetValue(id, out var hit) ? hit : null;
    }

    /// <summary>The ship with the given id, or null if there is none.</summary>
    public Ship? GetShip(int id)
    {
        if (_shipById == null || _shipById.Count != Ships.Count)
        {
            _shipById = new Dictionary<int, Ship>(Ships.Count);
            foreach (var s in Ships) _shipById[s.Id] = s;
        }
        return _shipById.TryGetValue(id, out var hit) ? hit : null;
    }

    /// <summary>Append a timestamped event to the battle log.</summary>
    public void RaiseEvent(SimEventType type, string message) =>
        Events.Add(new SimEvent(Time, type, message));

    /// <summary>
    /// A live, non-decoyed missile currently inbound on an aircraft, if any - the MAW's
    /// picture of it. Two detection gates (TODO N4):
    /// <list type="bullet">
    /// <item><b>The seeker-active gate (N5)</b>: only a missile whose seeker is on
    /// (<see cref="MissileState.Seek"/>) is cued. A missile coasting on the launch aim
    /// (<see cref="MissileState.Coast"/>, the first 1.2 s) emits nothing a passive MAW
    /// can hear - the warning starts when the seeker activates, not at launch. Bombs
    /// (which never leave Coast) are consequently never MAW-cued: an unpowered weapon
    /// emits nothing, and a falling bomb is an RWR/pilot cue, not a missile-approach
    /// warning. (The gate reads the missile's own seeker state - for a semi-active the
    /// honest emission source is the launcher's illumination, which the model does not
    /// track; the seeker-active proxy is the defensible one within it.)</item>
    /// <item><b>The range band</b> (<see cref="Tuning.Ew.MawDetectionRange"/>): the true
    /// range threshold - a deliberate sensor model (a real MAW has a detection range),
    /// not a god-view leak: X10 made the missile's <i>position</i> honest; the band is
    /// only the detection threshold. N4 still defers the band varying by missile type,
    /// weather, or the airframe's own sensors.</item>
    /// </list>
    /// </summary>
    public Missile? IncomingMissileOn(int aircraftId)
    {
        var a = GetAircraft(aircraftId);
        if (a is not { Alive: true }) return null;
        foreach (var m in Missiles)
        {
            // N5: the seeker-active gate - Coast (pre-activation, silent) and Dead both
            // fail it; a decoyed missile is lost to the seeker and cues nothing.
            if (m.State != MissileState.Seek || m.Decoyed || m.TargetId != aircraftId) continue;
            if ((m.Pos - a.Pos).Length < Tuning.Ew.MawDetectionRange) return m;
        }
        return null;
    }

    /// <summary>
    /// The faction's combined ground radar picture (best contact per target), used by
    /// SAM sites for target selection and shared with friendly aircraft via data link.
    /// Sorted by target id: an explicit, total order (T3.4) - the picture feeds order-
    /// sensitive consumers (a SAM's nearest-target tie-break, the data link's merge), so
    /// its order is part of the determinism contract, not a Dictionary implementation
    /// detail.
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
        return dict.Values.OrderBy(c => c.TargetId).ToList();
    }

    /// <summary>How many of a faction's aircraft are still alive (including those landed at base).</summary>
    public int AliveCount(Faction faction) => Aircraft.Count(a => a.Alive && a.Faction == faction);

    /// <summary>
    /// How many of a faction's aircraft are still flying (alive and not landed at base).
    /// A landed jet is safe (not a loss) but no longer fighting, so it does not count
    /// toward a faction's active strength for the battle-end check.
    /// </summary>
    public int FlyingCount(Faction faction) => Aircraft.Count(a => a.Alive && !a.Landed && a.Faction == faction);

    /// <summary>
    /// Sample the weather field (T3.3) at a position: the conditions an entity at that point
    /// experiences - the wind shear at its altitude and the front's effect at its location,
    /// folded into the current (time-varying) values. This is the position-aware lookup that
    /// replaces reading the single global <see cref="Weather"/> for per-entity consumers
    /// (the flight model, the sensors, the missiles, the pilots). With no spatial variation
    /// (the default) it returns the global weather itself, so existing battles are unchanged.
    /// </summary>
    public Weather WeatherAt(Vec3 pos) => Weather.At(pos, Area.Width, Area.Depth);

    /// <summary>Advance the battle by one fixed step.</summary>
    public void Tick(double dt)
    {
        if (BattleOver) return;
        Time += dt;
        TickCount++;
        // M1: the input snapshot - the player's intent for this tick (manual flight values,
        // queued weapon commands, any release), recorded before anything reads it: the
        // pilots step below executes the same queue the log just captured. Every
        // player-intent channel lands here; omitting one would make a manual battle
        // non-replayable. Inert for AI-driven battles (the snapshot early-outs).
        SnapshotInputs();
        // Advance the weather clock in lockstep with the sim clock, so every consumer below
        // (sensors, physics, missiles) reads the same current conditions this tick. A no-op
        // on the values for static weather (zero amplitudes); deterministic either way.
        Weather.Advance(dt);

        // 1. Air sensors.
        Sensors.UpdateContacts();

        // 2. Ground sensors.
        GroundSensors.Update();

        // 3. Data link.
        DataLink.Update();

        // 3b. RWR tracking pictures (inverted sensor scan, D3) - built after the sensors
        //     so the EW suites below can read "who is tracking me" in O(1).
        BuildRwrPictures();

        // 4. EW / self-protection.
        foreach (var ew in _ewOrder) ew.Update(this);

        // 5. Ground AI + movement (mobile units drive; SAM sites run their fire control).
        foreach (var g in GroundUnits)
            g.Update(this, dt);

        // 5b. Surface ships steam.
        foreach (var s in Ships)
            s.Update(this, dt);

        // 6. Pilots decide.
        foreach (var p in _pilotOrder) p.Update(this, dt);

        // 7. Physics (weather + terrain).
        foreach (var a in Aircraft)
        {
            if (!a.Alive) continue;
            var wasLanded = a.Landed;
            var ground = Area.Terrain.HeightAt(a.Pos.X, a.Pos.Y);
            // A pilot-less aircraft (added without a pilot) flies wings-level, no climb,
            // no roll.
            var pilot = _pilots.TryGetValue(a.Id, out var p) ? p : null;
            // T3.3: the weather the jet feels is the field at its own position/altitude
            // (wind shear with height, the front at its location) - not the single global
            // conditions. With no spatial variation this is the global weather itself.
            FlightModel.Step(a, pilot?.TurnCommand ?? 0.0, pilot?.ClimbCommand ?? 0.0,
                pilot?.RollCommand ?? 0.0, dt, WeatherAt(a.Pos), ground);
            // The only way physics kills an aircraft is a terrain impact (weapon kills
            // - and I1's subsystem-loss crashes - happen in the weapons step below), so
            // a death here is a crash. The aircraft was alive at the top of the loop
            // (the continue above), so any death during the step is a crash.
            if (!a.Alive)
                RaiseEvent(SimEventType.Crash, $"{a.Callsign} crashed into terrain");
            // A controlled landing retires the jet (still Alive, but no longer flying).
            if (!wasLanded && a.Landed)
                RaiseEvent(SimEventType.Landed, $"{a.Callsign} landed at base");
        }

        // 7b. Aerial refueling (K1): a tanker offloads to the friendly receivers
        // holding station inside its envelope. After the physics (the positions are
        // the ones just flown) and before the weapons (a jet that tops off does not
        // flame out mid-engagement on the same tick). Pure state - no RNG, no events.
        Refueling.Step(this, dt);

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

        // A landed jet is safe (not a loss) but no longer flying, so the battle-end check
        // uses the *flying* count: a faction is done when it has no jets in the air (all
        // destroyed or all landed at base).
        var blue = FlyingCount(Faction.Blue);
        var red = FlyingCount(Faction.Red);
        // A faction that started with zero aircraft can never be wiped out (L5): a
        // one-sided battle ends only when the side that actually had aircraft is gone.
        var blueWiped = blue == 0 && (_blueStartingAircraft < 0 || _blueStartingAircraft > 0);
        var redWiped = red == 0 && (_redStartingAircraft < 0 || _redStartingAircraft > 0);
        if (blueWiped || redWiped)
        {
            BattleOver = true;
            if (blueWiped && redWiped)
            {
                // Both sides are done: if there were kills it is mutual destruction,
                // otherwise every jet made it home (a stand-down, not a battle lost).
                var kills = Events.Count(e => e.Type == SimEventType.Kill);
                Result = kills > 0 ? "Mutual destruction" : "Mutual stand-down";
            }
            else
            {
                // One side is done, the other still flies. The old rule labelled the
                // *other* side the winner whenever the done side's jets had all landed -
                // a stand-down mislabel: the landed side survived, and the exchange may
                // well have gone its way (measured: a 3-2 Blue kill win labelled "Red
                // wins" when every Blue jet had landed safely). Label by the d2 kill
                // convention (the one the W/L/T bands use, from the same source of truth -
                // the shot records): the side with more aircraft kills wins; a done side
                // whose wing was destroyed loses outright; on a kill tie the done side
                // "stands down" - nobody destroyed more than the other, the battle ended
                // because one wing withdrew.
                Result = blueWiped
                    ? LabelOneSidedEnd(AliveCount(Faction.Blue), doneIsBlue: true)
                    : LabelOneSidedEnd(AliveCount(Faction.Red), doneIsBlue: false);
            }
            RaiseEvent(SimEventType.Wipeout, $"Battle over: {Result}");
        }
    }

    /// <summary>
    /// The result label of a one-sided battle end (C1): <paramref name="doneAlive"/> is
    /// the done side's alive count (0 = its wing was destroyed; > 0 = every survivor
    /// landed - a stand-down, not a loss). A destroyed wing loses outright; a standing-
    /// down wing's outcome follows the kill exchange (the d2 convention, from the shot
    /// records - aircraft victims only, overkill deduped per victim), and a kill tie is
    /// a stand-down, not a win for either side.
    /// </summary>
    /// <param name="doneAlive">The done side's alive (landed-or-flying) aircraft count.</param>
    /// <param name="doneIsBlue">True when Blue is the done side, false when Red is.</param>
    private string LabelOneSidedEnd(int doneAlive, bool doneIsBlue)
    {
        if (doneAlive == 0)
            return doneIsBlue ? "Red wins" : "Blue wins"; // the done side's wing was destroyed

        var (blueKills, redKills) = AircraftKillTally();
        // blueKills = Red aircraft destroyed by Blue; redKills = Blue aircraft destroyed by Red.
        var doneKills = doneIsBlue ? blueKills : redKills;
        var otherKills = doneIsBlue ? redKills : blueKills;
        if (doneKills > otherKills)
            return doneIsBlue ? "Blue wins" : "Red wins"; // the done side won the exchange and survived
        if (doneKills < otherKills)
            return doneIsBlue ? "Red wins" : "Blue wins"; // the other side won the exchange
        return doneIsBlue ? "Blue stands down" : "Red stands down"; // a kill tie: nobody won
    }

    /// <summary>
    /// The per-faction aircraft-kill tally from the shot records - the same source of
    /// truth as the validation harness (<c>Validation/EngagementOutcome</c>): a kill
    /// shot's target is the victim, a ground-unit kill is not an aircraft loss, and
    /// overkill dedupes per victim (several kill shots can name one dying jet). Returns
    /// (BlueKills, RedKills) with the d2 convention: BlueKills = Red aircraft destroyed
    /// by Blue weapons. Diagnostic-free by construction (Shot records never touch the
    /// RNG), so it cannot perturb the deterministic battle.
    /// </summary>
    private (int BlueKills, int RedKills) AircraftKillTally()
    {
        var blueVictims = new HashSet<int>(); // Blue aircraft lost - Red's score
        var redVictims = new HashSet<int>();   // Red aircraft lost - Blue's score
        foreach (var s in ShotRecords)
        {
            if (s.Outcome != ShotOutcome.Kill || s.TargetId is not { } victimId) continue;
            var victim = GetAircraft(victimId);
            if (victim is null) continue; // a ground-unit kill, not an aircraft loss
            if (victim.Faction == Faction.Blue) blueVictims.Add(victimId);
            else redVictims.Add(victimId);
        }
        return (redVictims.Count, blueVictims.Count);
    }

    // --- M1: the player-input log (frontend-shared-core section M1) ------------------------------------
    // The seam that makes a battle with a player jet replayable: the tick snapshot records
    // every player-intent channel (manual flight, weapon / countermeasure / selection
    // commands, squadron orders), the replay file captures the log, and ApplyInputs feeds it
    // back tick for tick. Inert for AI-driven battles - no manual jet, no entries, nothing
    // on the tick path reads the log.

    /// <summary>
    /// Record this tick's player intent (called at the top of <see cref="Tick"/>, before any
    /// subsystem acts on it): the manual-flight snapshot of the player's jets, the weapon /
    /// countermeasure / selection commands they queued between ticks, and the release
    /// off-records of the jets that left manual control. A jet under manual control is
    /// recorded every tick it flies (the values are the session's); a jet that was manual
    /// last snapshot and is not now (released, destroyed, or landed) gets an explicit
    /// off-record, so a replay knows to hand it back to the AI.
    /// </summary>
    private void SnapshotInputs()
    {
        // Fast path: an AI-driven battle (nothing manual, nothing released) records nothing.
        if (_manualPrev.Count == 0 && !AnyPilotManual()) return;

        // Collect first, create the entry only when something was actually recorded - a
        // tick whose only "manual" pilot is a destroyed jet records nothing, not an empty
        // entry (the log stays sparse: one entry per tick that carries player intent).
        List<ManualFlightRecord>? flight = null;
        List<ManualCommandRecord>? commands = null;
        foreach (var a in Aircraft)
        {
            if (!_pilots.TryGetValue(a.Id, out var pilot)) continue;
            var manual = pilot.Manual;
            if (manual is not null && a.Alive && !a.Landed)
            {
                flight ??= new List<ManualFlightRecord>(2);
                flight.Add(new ManualFlightRecord
                {
                    Aircraft = a.Id,
                    Manual = true,
                    Turn = manual.Turn,
                    Climb = manual.Climb,
                    Roll = manual.Roll,
                    Throttle = manual.Throttle,
                    Afterburner = manual.Afterburner,
                });
                _manualPrev.Add(a.Id);
            }
            else if (_manualPrev.Remove(a.Id))
            {
                // Left manual control this tick - the explicit release record.
                flight ??= new List<ManualFlightRecord>(2);
                flight.Add(new ManualFlightRecord { Aircraft = a.Id, Manual = false });
            }
            if (pilot.PendingManualCommands.Count > 0)
            {
                commands ??= new List<ManualCommandRecord>(2);
                foreach (var kind in pilot.PendingManualCommands)
                    commands.Add(new ManualCommandRecord { Aircraft = a.Id, Kind = kind });
            }
        }
        if (flight is null && commands is null) return;
        var entry = GetOrCreateInputEntry(TickCount);
        if (flight is not null) entry.Flight.AddRange(flight);
        if (commands is not null) entry.Commands.AddRange(commands);
    }

    private bool AnyPilotManual()
    {
        foreach (var p in _pilots.Values)
            if (p.Manual is not null) return true;
        return false;
    }

    /// <summary>
    /// The log entry for <paramref name="tick"/>, creating it in place if needed (the log is
    /// kept in ascending tick order - binary-searched; orders can open an entry a tick early,
    /// before the tick's own snapshot runs).
    /// </summary>
    private InputLogEntry GetOrCreateInputEntry(int tick)
    {
        var lo = 0;
        var hi = InputLog.Count - 1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            var cmp = InputLog[mid].Tick.CompareTo(tick);
            if (cmp == 0) return InputLog[mid];
            if (cmp < 0) lo = mid + 1;
            else hi = mid - 1;
        }
        var entry = new InputLogEntry { Tick = tick };
        InputLog.Insert(lo, entry);
        return entry;
    }

    /// <summary>
    /// Record a player-issued squadron order in the input log (M1 - the wingman-orders
    /// channel; every player-intent channel lands in the log so a manual battle replays).
    /// Called by <see cref="Squadrons.Squadron.SetOrder"/>; skipped before the first tick
    /// (the scenario's initial orders are part of the scenario, not session input - a replay
    /// rebuilds them) and while a replay re-applies recorded entries.
    /// </summary>
    internal void RecordOrderInput(Squadrons.Squadron squadron, Squadrons.SquadronOrder order)
    {
        if (TickCount == 0 || _replayingInputs) return;
        var entry = GetOrCreateInputEntry(TickCount + 1);
        entry.Orders.Add(new OrderInputRecord
        {
            Squadron = squadron.Name,
            Faction = squadron.Faction,
            Kind = order.Kind,
            TargetId = order.TargetId,
            EscortId = order.EscortId,
            Point = order.Point is { } p ? new[] { p.X, p.Y, p.Z } : null,
        });
    }

    /// <summary>
    /// Re-apply one input-log entry (M1 - the replay driver): the recorded player intent for
    /// one tick - the manual flight values, the queued weapon / countermeasure / selection
    /// commands, and the squadron orders. Applied at the same tick boundary the session
    /// issued them, the same intent rebuilds the same battle (the replay verifies with
    /// <see cref="BattleFingerprint"/>). Order recording is suppressed while applying (the
    /// re-issued orders are already in the log).
    /// </summary>
    public void ApplyInputs(InputLogEntry entry)
    {
        _replayingInputs = true;
        try
        {
            foreach (var f in entry.Flight)
            {
                var pilot = GetPilot(f.Aircraft);
                if (pilot is null) continue;
                if (!f.Manual)
                {
                    pilot.Manual = null; // the release: the jet is the AI's again
                    continue;
                }
                pilot.Manual ??= new ManualInput();
                pilot.Manual.Turn = f.Turn;
                pilot.Manual.Climb = f.Climb;
                pilot.Manual.Roll = f.Roll;
                pilot.Manual.Throttle = f.Throttle;
                pilot.Manual.Afterburner = f.Afterburner;
            }
            foreach (var c in entry.Commands)
                GetPilot(c.Aircraft)?.QueueCommand(c.Kind);
            foreach (var o in entry.Orders)
            {
                var squadron = Squadrons.FirstOrDefault(
                    s => s.Name == o.Squadron && s.Faction == o.Faction);
                if (squadron is null) continue;
                squadron.SetOrder(this, new Squadrons.SquadronOrder
                {
                    Kind = o.Kind,
                    TargetId = o.TargetId,
                    EscortId = o.EscortId,
                    Point = o.Point is { Length: 3 } p ? new Vec3(p[0], p[1], p[2]) : null,
                });
            }
        }
        finally
        {
            _replayingInputs = false;
        }
    }
}
