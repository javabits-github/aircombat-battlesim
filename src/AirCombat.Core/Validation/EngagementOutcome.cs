using AirCombat.Core.Air;

namespace AirCombat.Core.Validation;

/// <summary>
/// How one weapon type performed in a battle: the shots it fired, the kills it scored,
/// and the implied Pk (kills per shot). <see cref="DamagingHits"/> counts the shots that
/// damaged a target (a <see cref="ShotOutcome.Kill"/> or <see cref="ShotOutcome.Hit"/>),
/// which is the honest "is this weapon effective at all" signal: one hit deals only
/// 0.5-0.9 of a target's 1.0 integrity, so a weapon that wounds repeatedly can finish
/// nothing and still be perfectly live (the dead-weapon guard must not call it dead).
///
/// <para><b>Gate agreement (T4.1c).</b> <see cref="GatePredicted"/> counts the shots
/// launched through the no-escape fire gate (the gate's two-body intercept predicted they
/// would reach the target); <see cref="GateReached"/> counts those that did (a
/// <see cref="ShotOutcome.Hit"/>, <see cref="ShotOutcome.Kill"/>, or
/// <see cref="ShotOutcome.Miss"/> - the missile closed to the proximity fuze gate, whether
/// or not the terminal Pk roll succeeded). The difference is the gate/flyout
/// disagreement: shots the gate blessed that expired short. Force-launched (canary)
/// shots, SAMs, ARMs, and gun rounds are not gate predictions and count in none of
/// these. <see cref="GateDisagreement"/> is the expired-short fraction of the gate's
/// predictions (null when the weapon made no gate prediction) - the number that drives
/// the gate's calibration.</para>
///
/// <para><b>Overkill (C5).</b> <c>TargetLost</c> counts shots whose <i>launch</i>
/// designation was destroyed by a different shot (a sibling kill) before this one
/// resolved - the shot was overkill, not a dead flyout. The dead-weapon guard (T4.1d)
/// reads it as its exemption: a weapon with zero damaging hits fails <i>unless</i> every
/// one of its shots lost its designation this way - the salvo killed the designated
/// target before the follow-ons could reach it (C5: AGM-88E - the battery died to an
/// AGM-88C first, so the E's zero damage is salvo economics, not an unreachable flyout).
/// Any shot that faced a surviving target still trips the guard, so a genuinely dead
/// weapon stays detectable.</para>
/// </summary>
public sealed record WeaponOutcome(int Shots, int Kills, int DamagingHits = 0, int GatePredicted = 0, int GateReached = 0, int TargetLost = 0)
{
    /// <summary>Kills per shot (0 when the weapon never fired).</summary>
    public double Pk => Shots == 0 ? 0.0 : (double)Kills / Shots;

    /// <summary>
    /// Gate-predicted shots that expired short (never reached the target): the
    /// gate/flyout disagreement. Every gate-predicted shot either reached the target or
    /// expired short, so this is <c>GatePredicted - GateReached</c>.
    /// </summary>
    public int GateExpiredShort => GatePredicted - GateReached;

    /// <summary>
    /// The fraction of the gate's predictions that expired short (0..1), or null when the
    /// weapon made no gate prediction (nothing to disagree with).
    /// </summary>
    public double? GateDisagreement => GatePredicted == 0 ? null : (double)GateExpiredShort / GatePredicted;
}

/// <summary>
/// The outcome of one engagement battle (a single seed of a canonical engagement): who
/// destroyed whom, how each weapon performed, and where every aircraft ended up. The
/// single seed's result is deterministic (the determinism canaries pin same-seed => same
/// battle), so the aggregate over seeds is a fixed number the validation bands compare
/// against.
///
/// <para><b>Source of truth.</b> Kills and Pk come from the battle's diagnostic
/// <see cref="Shot"/> records, not from parsing the display-only event messages: bullet
/// hits raise no events at all (a silent <c>ApplyDamage</c>), so gun Pk would be
/// unobservable from the event stream. The final state (flying / landed / crashed) comes
/// from the aircraft list: a dead jet that no kill shot names is a crash (terrain impact
/// - <c>FlightModel.Destroy</c> records no cause on the entity, so the shot records are
/// the only kill attribution), and a landed jet is safe (not a loss).</para>
/// </summary>
public sealed record EngagementOutcome
{
    /// <summary>The engagement name (the bands key).</summary>
    public required string Engagement { get; init; }

    /// <summary>The seed this battle was built with.</summary>
    public required int Seed { get; init; }

    /// <summary>Battle time at the end (seconds).</summary>
    public required double Duration { get; init; }

    /// <summary>Whether the battle ended early (one side wiped out) rather than at the tick cap.</summary>
    public required bool DecisiveEnd { get; init; }

    /// <summary>Red aircraft destroyed by Blue weapons.</summary>
    public required int BlueKills { get; init; }

    /// <summary>Blue aircraft destroyed by Red weapons.</summary>
    public required int RedKills { get; init; }

    /// <summary>Blue aircraft lost to crashes (terrain impact, not destroyed by a weapon).</summary>
    public required int BlueCrashes { get; init; }

    /// <summary>Red aircraft lost to crashes (terrain impact, not destroyed by a weapon).</summary>
    public required int RedCrashes { get; init; }

    /// <summary>Blue aircraft still flying at the end.</summary>
    public required int BlueFlying { get; init; }

    /// <summary>Red aircraft still flying at the end.</summary>
    public required int RedFlying { get; init; }

    /// <summary>Blue aircraft that landed at base (safe, not a loss).</summary>
    public required int BlueLanded { get; init; }

    /// <summary>Red aircraft that landed at base (safe, not a loss).</summary>
    public required int RedLanded { get; init; }

    /// <summary>
    /// Red ground units destroyed by Blue weapons (C4 combined-arms: the SEAD mission
    /// metric - a SAM-site kill, not an aircraft loss). Optional (default 0) so the
    /// hand-built aggregates that predate the field stay source-compatible.
    /// </summary>
    public int BlueGroundKills { get; init; }

    /// <summary>Blue ground units destroyed by Red weapons (always 0 for the one-sided
    /// combined-arms engagements, whose defending side fields no aircraft).</summary>
    public int RedGroundKills { get; init; }

    /// <summary>
    /// Red ships sunk by Blue weapons (I2 naval strike: the mission metric - a ship sink,
    /// not an aircraft loss). Optional (default 0) so the hand-built aggregates that
    /// predate the field stay source-compatible.
    /// </summary>
    public int BlueShipsSunk { get; init; }

    /// <summary>Blue ships sunk by Red weapons (always 0 for the naval-strike engagement,
    /// whose defending side fields ships only - ships do not shoot at ships).</summary>
    public int RedShipsSunk { get; init; }

    /// <summary>The first kill's battle time (seconds), or null if no kills were scored.</summary>
    public double? TimeToFirstKill { get; init; }

    /// <summary>Per-weapon performance, keyed by the weapon's name (e.g. "AIM-120D", "gun").</summary>
    public IReadOnlyDictionary<string, WeaponOutcome> Weapons { get; init; } = new Dictionary<string, WeaponOutcome>();

    /// <summary>Total kills on both sides.</summary>
    public int TotalKills => BlueKills + RedKills;

    /// <summary>
    /// The kill exchange ratio (Blue kills / Red kills), with the d2 canary's convention:
    /// 1.0 when neither side killed, +∞ when Blue killed and Red did not.
    /// </summary>
    public double KillRatio =>
        RedKills == 0 ? (BlueKills > 0 ? double.PositiveInfinity : 1.0) : (double)BlueKills / RedKills;

    /// <summary>
    /// Compute the outcome of a finished battle. A kill shot's target is the <i>victim</i>,
    /// so the victims are tallied by faction and the outcome's BlueKills/RedKills are the
    /// <i>killer's</i> tallies (the d2 convention: BlueKills = Red aircraft destroyed by
    /// Blue). Aircraft kills tally here; ground-unit kills (C4 combined-arms - a SAM-site
    /// kill, not an aircraft loss) tally separately in <see cref="BlueGroundKills"/>/
    /// <see cref="RedGroundKills"/>, and ship sinks (I2 naval strike) in
    /// <see cref="BlueShipsSunk"/>/<see cref="RedShipsSunk"/>; a dead jet no kill shot
    /// names is a crash (terrain impact - <c>FlightModel.Destroy</c> records no cause on
    /// the entity); a landed jet is safe.
    /// </summary>
    public static EngagementOutcome FromSimulation(string engagement, int seed, BattleSimulation sim)
    {
        // The victims, by faction: a kill shot's target is the aircraft that died, so
        // blueVictims are Blue aircraft (killed by Red) and redVictims are Red aircraft
        // (killed by Blue). The outcome's BlueKills/RedKills are the *killer's* tallies -
        // the d2 convention: BlueKills = Red aircraft destroyed by Blue.
        var blueVictims = new HashSet<int>();
        var redVictims = new HashSet<int>();
        var blueGroundVictims = new HashSet<int>(); // C4: Red ground units destroyed by Blue
        var redGroundVictims = new HashSet<int>();  // C4: Blue ground units destroyed by Red
        var blueShipVictims = new HashSet<int>();   // I2: Red ships sunk by Blue
        var redShipVictims = new HashSet<int>();    // I2: Blue ships sunk by Red
        double? firstKill = null;
        var weapons = new Dictionary<string, (int Shots, int Kills, int Damaging, int GatePredicted, int GateReached, int TargetLost)>();

        // C5: overkill evidence for the dead-weapon guard's exemption - the shot indices
        // (into ShotRecords) that killed each target. A shot whose *launch* designation
        // was destroyed by a different shot before this one resolved was overkill, not a
        // dead flyout (the guard exempts a weapon only when every one of its shots lost
        // its designation this way).
        var killIdxByTarget = new Dictionary<int, List<int>>();
        for (var i = 0; i < sim.ShotRecords.Count; i++)
        {
            var k = sim.ShotRecords[i];
            if (k.Outcome == ShotOutcome.Kill && k.TargetId is { } kid)
            {
                if (!killIdxByTarget.TryGetValue(kid, out var idxList))
                    killIdxByTarget[kid] = idxList = new List<int>();
                idxList.Add(i);
            }
        }

        for (var i = 0; i < sim.ShotRecords.Count; i++)
        {
            var s = sim.ShotRecords[i];
            // Tuples are value types: read the running tally, mutate the copy, write it
            // back - otherwise the dictionary entry would keep the stale value. (Per-weapon
            // kills count every kill shot; the aircraft tallies below dedupe victims, so in
            // an overkill case the per-weapon total can exceed TotalKills.)
            var w = weapons.TryGetValue(s.WeaponName, out var existing)
                ? existing
                : (Shots: 0, Kills: 0, Damaging: 0, GatePredicted: 0, GateReached: 0, TargetLost: 0);
            w.Shots++;
            if (s.Outcome == ShotOutcome.Kill)
                w.Kills++;
            if (s.Outcome is ShotOutcome.Kill or ShotOutcome.Hit)
                w.Damaging++;
            // C5: overkill evidence - the missile is no longer pursuing its launch
            // designation (an ARM re-selected away or went dark when the designated
            // emitter died), and a *different* shot destroyed that designation at or
            // before this shot resolved. A non-ARM missile never diverges from its
            // launch designation (only an ARM's seeker re-selects; a decoy re-lock
            // restores the same id), so a genuinely dead weapon's shots never count
            // here and the T4.1d guard stays honest.
            if (s.LaunchTargetId is { } lid
                && (s.TargetId is null || s.TargetId.Value != lid)
                && killIdxByTarget.TryGetValue(lid, out var killers))
            {
                foreach (var k in killers)
                    if (k != i && sim.ShotRecords[k].Time <= s.Time)
                    {
                        w.TargetLost++;
                        break;
                    }
            }
            // T4.1c: the gate/flyout agreement diagnostic. A gate-predicted shot either
            // reached the target (Hit / Kill / Miss - it closed to the proximity fuze gate,
            // whether or not the terminal Pk roll succeeded) or expired short; the split
            // is the disagreement that drives the gate's calibration.
            if (s.GatePredictedHit)
            {
                w.GatePredicted++;
                if (s.Outcome is ShotOutcome.Hit or ShotOutcome.Kill or ShotOutcome.Miss)
                    w.GateReached++;
            }
            weapons[s.WeaponName] = w;

            if (s.Outcome != ShotOutcome.Kill || s.TargetId is not { } victimId)
                continue;
            var victim = sim.GetAircraft(victimId);
            if (victim is null)
            {
                // C4 combined-arms: not an aircraft - a ground-unit kill (a SAM-site kill).
                // Entity ids are battle-wide unique (H1), so the null aircraft lookup is
                // unambiguous; a ground unit dies on its first kill shot, so the set is a
                // cheap overkill guard mirroring the aircraft tallies.
                if (sim.GetGroundUnit(victimId) is { } groundVictim)
                {
                    if (groundVictim.Faction == Faction.Red) blueGroundVictims.Add(victimId);
                    else redGroundVictims.Add(victimId);
                }
                else if (sim.GetShip(victimId) is { } shipVictim)
                {
                    // I2 naval strike: not a ground unit either - a ship sink (the AShM's
                    // mission kill). A ship sinks on its first kill shot (Alive -> false),
                    // so the set is the cheap overkill guard the other tallies carry.
                    if (shipVictim.Faction == Faction.Red) blueShipVictims.Add(victimId);
                    else redShipVictims.Add(victimId);
                }
                continue;
            }
            if (firstKill is null || s.Time < firstKill.Value)
                firstKill = s.Time;
            if (victim.Faction == Faction.Blue) blueVictims.Add(victimId);
            else redVictims.Add(victimId);
        }

        var (blueFlying, blueLanded, blueCrashes) = Tally(Faction.Blue);
        var (redFlying, redLanded, redCrashes) = Tally(Faction.Red);

        var weaponOutcomes = new Dictionary<string, WeaponOutcome>(weapons.Count);
        foreach (var (name, (shots, kills, damaging, gatePredicted, gateReached, targetLost)) in weapons)
            weaponOutcomes[name] = new WeaponOutcome(shots, kills, damaging, gatePredicted, gateReached, targetLost);

        return new EngagementOutcome
        {
            Engagement = engagement,
            Seed = seed,
            Duration = sim.Time,
            DecisiveEnd = sim.BattleOver,
            BlueKills = redVictims.Count,   // Red aircraft destroyed by Blue weapons
            RedKills = blueVictims.Count,   // Blue aircraft destroyed by Red weapons
            BlueCrashes = blueCrashes,
            RedCrashes = redCrashes,
            BlueFlying = blueFlying,
            RedFlying = redFlying,
            BlueLanded = blueLanded,
            RedLanded = redLanded,
            BlueGroundKills = blueGroundVictims.Count,
            RedGroundKills = redGroundVictims.Count,
            BlueShipsSunk = blueShipVictims.Count,
            RedShipsSunk = redShipVictims.Count,
            TimeToFirstKill = firstKill,
            Weapons = weaponOutcomes,
        };

        (int Flying, int Landed, int Crashes) Tally(Faction f)
        {
            int flying = 0, landed = 0, crashes = 0;
            var kills = f == Faction.Blue ? blueVictims : redVictims;
            foreach (var a in sim.Aircraft)
            {
                if (a.Faction != f) continue;
                if (a.Alive && a.Landed) landed++;
                else if (a.Alive) flying++;
                else if (!kills.Contains(a.Id)) crashes++; // dead, but no kill shot named it
            }
            return (flying, landed, crashes);
        }
    }
}
