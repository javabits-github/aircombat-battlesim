using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AirCombat.Core;

/// <summary>
/// A replay file (C6): the seed + input log of a headless battle, plus the recorded
/// outcome fingerprint. Under the determinism contract a battle is fully determined by
/// its inputs (scenario, seed, map, weather, the tuning knobs), so a replay file does
/// not record the battle itself - it records <i>how to rebuild it</i> and the
/// <see cref="BattleFingerprint"/> that proves the rebuild reproduced it byte-for-byte.
/// Replaying (rebuild from the inputs, re-run, re-hash) is therefore cheap: the file is
/// a few hundred bytes, and verification is one more run of the same deterministic sim.
///
/// <para>The fingerprint is the repo's canonical byte-identity hash - the same SHA-256
/// of the canonical serialization (event-type sequence + durable final state + result)
/// that the cross-platform determinism canary pins as a golden constant. A replay that
/// reproduces the recorded hash <i>is</i> the recorded battle; any drift (different
/// inputs, changed data files, a behaviour-changing code edit) flips the hash and the
/// replay fails verification.</para>
///
/// <para><b>Format 2 (M1)</b> adds the per-tick <see cref="Inputs">player-input log</see>:
/// the manual flight values, weapon / countermeasure / selection commands, and squadron
/// orders of a session with a player jet - the missing piece that makes such a session
/// replayable (the sim records it as it runs; <see cref="BattleSimulation.ApplyInputs"/>
/// re-applies it tick for tick, and the fingerprint verifies the rebuild byte-for-byte).
/// An AI-driven battle records no inputs; the field is an empty list. Format 1 files (the
/// pre-M1 headless record) fail to load with the format message rather than being
/// silently misread.</para>
///
/// <para>Scope: the input log covers every player-intent channel the manual-flight seam
/// exposes, so a <i>seam-driven</i> session replays from its file. The terminal's
/// interactive mode still refuses to record: its keyboard controls are not wired to the
/// seam's flight/weapon channels (the front-end tracks land that wiring), so an
/// interactive session is not yet a seam-driven one - its orders ride the log via
/// <see cref="Squadrons.Squadron.SetOrder"/>, but the recording feature stays headless.</para>
///
/// <para>JSON on disk, camelCase keys, the same family as the data files (readable and
/// hand-editable; the loader is case-insensitive and validates every field, throwing
/// <see cref="InvalidDataException"/> on anything it will not accept). Example:</para>
/// <code>
/// {
///   "format": 2, "scenario": "modern", "seed": 20261116, "map": null, "weather": "storm",
///   "scale": 1.0, "launchPct": 1.0, "sensorPct": null,
///   "ticks": 4213, "simSeconds": 421.3, "eventCount": 812,
///   "result": "Blue victory", "fingerprint": "dd67b55d...",
///   "inputs": [
///     { "tick": 12,
///       "flight": [ { "aircraft": 7, "manual": true, "turn": 0.4, "climb": 0.0, "roll": 0.0,
///                      "throttle": 1.0, "afterburner": true } ],
///       "commands": [ { "aircraft": 7, "kind": "LaunchIr" } ],
///       "orders": [] }
///   ]
/// }
/// </code>
/// </summary>
public sealed record ReplayFile
{
    /// <summary>
    /// The replay format this build writes and reads. Bumping it is a deliberate
    /// format change; older files then fail to load with a clear message instead of
    /// being misread. (2: M1 added the per-tick player-input log.)
    /// </summary>
    public const int CurrentFormat = 2;

    private static readonly Regex FingerprintHex = new("^[0-9a-f]{64}$", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        // The input log's enums (the command kinds, the order kinds) read and write as
        // strings - the same readable convention as the scenario / campaign files.
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    // --- The inputs: everything that rebuilds the battle -------------------------------

    /// <summary>The replay format version (see <see cref="CurrentFormat"/>).</summary>
    public required int Format { get; init; }

    /// <summary>The scenario name the battle was built from (a <c>--scenario</c> value).</summary>
    public required string Scenario { get; init; }

    /// <summary>The battle seed.</summary>
    public required int Seed { get; init; }

    /// <summary>The map argument (a <c>--map</c> path or bare name), or null for the scenario's map.</summary>
    public string? Map { get; init; }

    /// <summary>The weather preset name (a <c>--weather</c> value), or null for the scenario's default.</summary>
    public string? Weather { get; init; }

    /// <summary>Area scale factor (the <c>--scale</c> value).</summary>
    public double Scale { get; init; } = 1.0;

    /// <summary>Base launch aggressiveness (the <c>--launch-pct</c> value).</summary>
    public double LaunchPct { get; init; } = 1.0;

    /// <summary>Base sensor-range gate (the <c>--sensor-pct</c> value), or null for the scenario's default.</summary>
    public double? SensorPct { get; init; }

    // --- The recorded outcome: what the replay must reproduce --------------------------

    /// <summary>Ticks the recorded session ran (the <c>--ticks</c> cap if one applied, else the natural end).</summary>
    public required int Ticks { get; init; }

    /// <summary>Sim seconds elapsed in the recorded session (<see cref="BattleSimulation.Time"/>).</summary>
    public double SimSeconds { get; init; }

    /// <summary>Events in the recorded session's log (<see cref="BattleSimulation.Events"/>).</summary>
    public int EventCount { get; init; }

    /// <summary>The recorded headline result (who won / the stand-down), or null if the battle was still running.</summary>
    public string? Result { get; init; }

    /// <summary>The recorded <see cref="BattleFingerprint"/> - the byte-identity check a replay verifies against.</summary>
    public required string Fingerprint { get; init; }

    /// <summary>
    /// The per-tick player-input log (format 2 - M1): every player-intent channel the
    /// session carried - the manual flight values of the player's jets, their weapon /
    /// countermeasure / selection commands, and any squadron orders - in ascending tick
    /// order. A replay re-applies it tick for tick
    /// (<see cref="BattleSimulation.ApplyInputs"/>); an AI-driven battle records none
    /// (an empty list).
    /// </summary>
    public List<InputLogEntry> Inputs { get; init; } = new();

    /// <summary>
    /// Capture a replay file for a battle that just ran: the inputs that rebuild it
    /// (passed through as recorded) plus the outcome read off the simulation - ticks
    /// run, elapsed sim seconds, event count, result, and the fingerprint. The
    /// parameter order matches <c>Program.CreateSim</c>'s, so a record call site reads
    /// like the build call it mirrors.
    /// </summary>
    public static ReplayFile From(BattleSimulation sim, int ticksRun, string scenario, int seed,
        string? map, double scale, double launchPct, double? sensorPct, string? weather) => new()
    {
        Format = CurrentFormat,
        Scenario = scenario,
        Seed = seed,
        Map = map,
        Scale = scale,
        LaunchPct = launchPct,
        SensorPct = sensorPct,
        Weather = weather,
        Ticks = ticksRun,
        SimSeconds = sim.Time,
        EventCount = sim.Events.Count,
        Result = sim.Result,
        Fingerprint = BattleFingerprint.Of(sim),
        // M1: the player-input log as it stands at capture (a shallow copy of the list -
        // the entries are append-only and never mutated after the fact, so sharing them
        // is safe; the copy keeps later ticks of a still-running battle out of the file).
        Inputs = sim.InputLog.ToList(),
    };

    /// <summary>
    /// Load and validate a replay file. Throws <see cref="FileNotFoundException"/> if
    /// the file does not exist and <see cref="InvalidDataException"/> if it is not valid
    /// JSON, is of an unsupported format, or carries a field this build will not accept
    /// (the same ranges the command line enforces).
    /// </summary>
    public static ReplayFile Load(string path) => LoadJson(File.ReadAllText(path));

    /// <summary>Load and validate a replay file from its JSON text (see <see cref="Load"/>).</summary>
    public static ReplayFile LoadJson(string json)
    {
        ReplayFile file;
        try
        {
            file = JsonSerializer.Deserialize<ReplayFile>(json, ReadOptions)
                   ?? throw new InvalidDataException("Replay file JSON is empty.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Replay file is not valid: {ex.Message}", ex);
        }

        file.Validate();
        return file;
    }

    /// <summary>
    /// Write the replay file as indented camelCase JSON (the same readable style as the
    /// data files). Throws <see cref="IOException"/> if the path is not writable.
    /// </summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, WriteOptions));

    /// <summary>
    /// Does this file's recorded fingerprint match the battle's? The replay check: a
    /// rebuilt-and-replayed simulation whose <see cref="BattleFingerprint"/> equals the
    /// recorded one <i>is</i> the recorded battle, byte-for-byte (the hash covers the
    /// event-type sequence, the durable final state, and the result).
    /// </summary>
    public bool Matches(BattleSimulation sim) => Fingerprint == BattleFingerprint.Of(sim);

    /// <summary>Validate every field; throws <see cref="InvalidDataException"/> on the first problem.</summary>
    private void Validate()
    {
        if (Format != CurrentFormat)
            throw new InvalidDataException(
                $"Unsupported replay format {Format} (this build reads format {CurrentFormat}).");
        if (string.IsNullOrWhiteSpace(Scenario))
            throw new InvalidDataException("Replay file is missing the scenario name.");
        if (Ticks < 0)
            throw new InvalidDataException($"Replay file has a negative tick count ({Ticks}).");
        if (Scale <= 0)
            throw new InvalidDataException($"Replay file has a non-positive scale ({Scale}).");
        if (LaunchPct is <= 0 or > 1)
            throw new InvalidDataException($"Replay file has a launch-pct outside (0,1] ({LaunchPct}).");
        if (SensorPct is < 0 or > 1)
            throw new InvalidDataException($"Replay file has a sensor-pct outside (0,1] ({SensorPct}).");
        if (SimSeconds < 0)
            throw new InvalidDataException($"Replay file has a negative sim-seconds ({SimSeconds}).");
        if (EventCount < 0)
            throw new InvalidDataException($"Replay file has a negative event count ({EventCount}).");
        if (!FingerprintHex.IsMatch(Fingerprint))
            throw new InvalidDataException(
                $"Replay file has a malformed fingerprint ('{Fingerprint}'): expected 64 lowercase hex characters.");
        ValidateInputs();
    }

    /// <summary>
    /// Validate the player-input log (format 2 - M1): every entry's tick is >= 1 and unique
    /// (the log is one entry per tick), the aircraft ids name real entities (>= 1 - ids are
    /// drawn from the battle-wide counter starting at 1), the throttle settings are in
    /// 0..1, a Move order's point is a triple, and an order names its squadron. Command
    /// kinds and order kinds are enums: the loader rejects an unknown value at parse time
    /// (a <see cref="InvalidDataException"/> from the JSON reader), so no extra check here.
    /// </summary>
    private void ValidateInputs()
    {
        var seenTicks = new HashSet<int>();
        for (var i = 0; i < Inputs.Count; i++)
        {
            var entry = Inputs[i];
            if (entry.Tick < 1)
                throw new InvalidDataException($"Input log entry {i} has a tick below 1 ({entry.Tick}).");
            if (!seenTicks.Add(entry.Tick))
                throw new InvalidDataException($"Input log has more than one entry for tick {entry.Tick}.");
            foreach (var f in entry.Flight)
            {
                if (f.Aircraft < 1)
                    throw new InvalidDataException(
                        $"Input log tick {entry.Tick} has a flight record for aircraft id {f.Aircraft} (ids start at 1).");
                if (f.Throttle is < 0 or > 1)
                    throw new InvalidDataException(
                        $"Input log tick {entry.Tick} has a throttle outside 0..1 ({f.Throttle}).");
            }
            foreach (var c in entry.Commands)
            {
                if (c.Aircraft < 1)
                    throw new InvalidDataException(
                        $"Input log tick {entry.Tick} has a command for aircraft id {c.Aircraft} (ids start at 1).");
            }
            foreach (var o in entry.Orders)
            {
                if (string.IsNullOrWhiteSpace(o.Squadron))
                    throw new InvalidDataException($"Input log tick {entry.Tick} has an order with no squadron name.");
                if (o.Point is { } p && p.Length != 3)
                    throw new InvalidDataException(
                        $"Input log tick {entry.Tick} has an order point that is not a triple.");
            }
        }
    }
}