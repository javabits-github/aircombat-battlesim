using System.Text.Json;
using System.Text.RegularExpressions;

namespace AirCombat.Core;

/// <summary>
/// A replay file (C6): the seed + input log of a headless battle, plus the recorded
/// outcome fingerprint. Under the determinism contract a battle is fully determined by
/// its inputs (scenario, seed, map, weather, the tuning knobs), so a replay file does
/// not record the battle itself — it records <i>how to rebuild it</i> and the
/// <see cref="BattleFingerprint"/> that proves the rebuild reproduced it byte-for-byte.
/// Replaying (rebuild from the inputs, re-run, re-hash) is therefore cheap: the file is
/// a few hundred bytes, and verification is one more run of the same deterministic sim.
///
/// <para>The fingerprint is the repo's canonical byte-identity hash — the same SHA-256
/// of the canonical serialization (event-type sequence + durable final state + result)
/// that the cross-platform determinism canary pins as a golden constant. A replay that
/// reproduces the recorded hash <i>is</i> the recorded battle; any drift (different
/// inputs, changed data files, a behaviour-changing code edit) flips the hash and the
/// replay fails verification.</para>
///
/// <para>Scope: headless (AI-driven) sessions only. An interactive session's keyboard
/// input is not part of the battle's determinable inputs, so it cannot be replayed from
/// a file — the terminal refuses to record one.</para>
///
/// <para>JSON on disk, camelCase keys, the same family as the data files (readable and
/// hand-editable; the loader is case-insensitive and validates every field, throwing
/// <see cref="InvalidDataException"/> on anything it will not accept). Example:</para>
/// <code>
/// {
///   "format": 1, "scenario": "modern", "seed": 20261116, "map": null, "weather": "storm",
///   "scale": 1.0, "launchPct": 1.0, "sensorPct": null,
///   "ticks": 4213, "simSeconds": 421.3, "eventCount": 812,
///   "result": "Blue victory", "fingerprint": "dd67b55d…"
/// }
/// </code>
/// </summary>
public sealed record ReplayFile
{
    /// <summary>
    /// The replay format this build writes and reads. Bumping it is a deliberate
    /// format change; older files then fail to load with a clear message instead of
    /// being misread.
    /// </summary>
    public const int CurrentFormat = 1;

    private static readonly Regex FingerprintHex = new("^[0-9a-f]{64}$", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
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

    /// <summary>The recorded <see cref="BattleFingerprint"/> — the byte-identity check a replay verifies against.</summary>
    public required string Fingerprint { get; init; }

    /// <summary>
    /// Capture a replay file for a battle that just ran: the inputs that rebuild it
    /// (passed through as recorded) plus the outcome read off the simulation — ticks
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
    }
}