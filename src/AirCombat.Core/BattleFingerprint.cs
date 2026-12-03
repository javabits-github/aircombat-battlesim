using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AirCombat.Core.Entities;

namespace AirCombat.Core;

/// <summary>
/// A stable, platform-independent fingerprint of a battle's outcome (T3.4). It hashes a
/// canonical serialization built from <see cref="CultureInfo.InvariantCulture"/> and
/// coarse (1 m) position rounding, so the same battle hashes identically on Windows and
/// Linux regardless of the machine's culture or ulp-level floating-point drift.
///
/// <para>The fingerprint captures two things: the <b>shape</b> of the battle (the sequence
/// of event types — exact enums, so culture- and float-independent) and the <b>durable
/// outcome</b> (every aircraft / ground / ship, sorted by id, with its alive status and
/// 1 m-rounded position) plus the headline result. Transient projectiles (missiles,
/// bullets) are excluded from the state part: their activity is already in the event
/// sequence, and their in-flight positions would only add fragility.</para>
///
/// <para>Used by the cross-platform determinism canary (a fixed-seed battle must hash to a
/// committed golden constant on every CI platform) and, from T3.5, the validation harness.
/// It is a pure observer: it reads sim state and never mutates it or touches the RNG, so
/// taking a fingerprint cannot change the battle.</para>
/// </summary>
public static class BattleFingerprint
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Compute the battle's fingerprint: a 64-char lowercase hex SHA-256 of the canonical
    /// serialization (event-type sequence + durable final state + result).
    /// </summary>
    public static string Of(BattleSimulation sim)
    {
        var sb = new StringBuilder(4096);

        // 1. The shape of the battle: the sequence of event types as their ordinal values.
        //    Exact enums — no culture, no floating point — so this part is bit-stable
        //    across platforms. Any added / removed / reordered event changes the hash.
        sb.Append('E');
        foreach (var e in sim.Events)
            sb.Append(';').Append((int)e.Type);
        sb.Append('\n');

        // 2. The durable outcome: every aircraft, ground unit and ship, sorted by id (a
        //    total order), with kind / faction / alive and its 1 m-rounded position.
        //    Invariant culture + 1 m rounding make this immune to the machine's culture
        //    and to accumulated ulp-level drift, while still pinning where each jet and
        //    unit ended up (a strong outcome signal).
        sb.Append('U');
        foreach (var e in sim.AllEntities
            .Where(e => e.Kind is EntityKind.Aircraft or EntityKind.GroundStation or EntityKind.GroundVehicle or EntityKind.Ship)
            .OrderBy(e => e.Id))
        {
            sb.Append(';').Append(e.Id).Append(':').Append((int)e.Kind).Append(':')
              .Append((int)e.Faction).Append(':').Append(e.Alive ? 1 : 0).Append(':')
              .Append(Meters(e.Pos.X)).Append(',').Append(Meters(e.Pos.Y)).Append(',').Append(Meters(e.Pos.Z));
        }
        sb.Append('\n');

        // 3. The headline result (who won / the stand-down).
        sb.Append('R').Append(':').Append(sim.Result ?? "-");

        return Sha256Hex(sb.ToString());
    }

    /// <summary>Round a coordinate to the nearest metre, invariant-culture formatted.</summary>
    private static string Meters(double v) => ((long)Math.Round(v)).ToString(Inv);

    private static string Sha256Hex(string s)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(s));
        var hex = new StringBuilder(bytes.Length * 2);
        foreach (var b in bytes)
            hex.Append(b.ToString("x2", Inv));
        return hex.ToString();
    }
}
