using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Squadrons;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.AI;

/// <summary>
/// The pilot's radio / communications step (Q5: split out of <see cref="Pilot"/> to keep the
/// god class manageable). The pilot reports only what its own sensors + data link show (honest
/// sensing): new contacts from its picture, the MAW's missile type, and its own state
/// transitions. No RNG is used, so the calls are a pure function of the (deterministic) state
/// and never shift the sim's RNG sequence (the battle dynamics are unchanged).
///
/// <para>The pilot owns one of these. It reads the pilot's live <see cref="Pilot.State"/>,
/// <see cref="Pilot.Aircraft"/>, and <see cref="Pilot.Squadron"/>, and owns the radio edge
/// state (what has been called, the gun/weapon edges). The combat logic (<c>DoAttack</c>)
/// reports its actions (a launch, gun fire) here via <see cref="SetLaunched"/> /
/// <see cref="SetFiringGuns"/>; <see cref="Call"/> turns them into radio events.</para>
/// </summary>
internal sealed class PilotRadio
{
    private readonly Pilot _pilot;

    public PilotRadio(Pilot pilot) => _pilot = pilot;

    // The enemy contacts this pilot has already reported. A contact is reported once per
    // appearance: it is "new" while it is in the picture but not yet in this set. (The
    // sensor's coasting window keeps a temporarily-masked target in the picture, so a
    // contact does not flicker in and out and re-trigger the call.)
    private readonly HashSet<int> _reportedContacts = new();
    // The missile type launched this tick (set in DoAttack, read by Call, cleared each
    // tick in BeginTick). Drives the "Fox N" launch call (via the type's FoxNumber). Not
    // squadron-deduped: each pilot calls its own launch.
    private MissileType? _launchedThisTick;
    // Whether the cannon fired this tick (set in DoAttack from FireGuns, cleared each tick
    // in BeginTick) and whether it fired last tick. The "Guns guns guns" call is made on the
    // transition into gun fire (firing this tick but not last) - the cannon fires
    // continuously, so it must not be repeated every tick. Not squadron-deduped.
    private bool _firingGuns;
    private bool _firingGunsLastTick;
    // Whether the jet has called "Bingo fuel" (latched: once it reaches its bingo level it
    // announces it once, never again - a pilot does not re-call bingo as its fuel estimate
    // fluctuates). No RNG, so it never shifts the sim's RNG sequence.
    private bool _hasCalledBingo;
    // Whether the jet has called its tanker diversion (K1): latched while it is in the
    // Refuel state, so the call is made once per diversion, not every tick of it. Unlike
    // the bingo latch (bingo -> RTB is terminal) the latch re-arms when the jet leaves the
    // Refuel state - a jet that tops off, resumes its mission, and diverts again calls
    // again. No RNG.
    private bool _hasCalledRefuel;
    // Whether the jet had air-to-air weapons last tick (null until the first tick, so a jet
    // that starts unarmed never calls it). The "Winchester" call fires on the armed -> unarmed
    // edge (had weapons last tick, none now), mirroring the Guns-call _firingGuns /
    // _firingGunsLastTick pattern. No RNG.
    private bool? _hadWeaponsLastTick;

    /// <summary>
    /// Reset the per-tick edges (called at the start of each tick, before the combat step).
    /// <see cref="SetLaunched"/> / <see cref="SetFiringGuns"/> then record whatever the
    /// combat step does this tick.
    /// </summary>
    public void BeginTick()
    {
        _launchedThisTick = null; // reset; DoAttack sets it if a missile launches this tick
        _firingGuns = false;      // reset; DoAttack sets it if the cannon fires this tick
    }

    /// <summary>
    /// Remember last tick's values for next tick's edge detection (called at the end of each
    /// tick, after <see cref="Call"/>).
    /// </summary>
    public void EndTick(Aircraft a)
    {
        _firingGunsLastTick = _firingGuns; // remember for next tick's gun-fire transition
        _hadWeaponsLastTick = a.Loadout.HasAirToAirWeapons; // remember for next tick's Winchester edge
    }

    /// <summary>Report that the pilot launched a missile this tick (drives the "Fox N" call).</summary>
    public void SetLaunched(MissileType type) => _launchedThisTick = type;

    /// <summary>Report whether the cannon fired this tick (drives the "Guns guns guns" call).</summary>
    public void SetFiringGuns(bool firing) => _firingGuns = firing;

    /// <summary>
    /// The radio step for one tick (called after the state settles, even on the early
    /// returns). Makes at most one tactical call (missile inbound &gt; new contact &gt; state
    /// transition) plus any launch / gun / bingo / winchester status calls.
    /// </summary>
    public void Call(BattleSimulation sim, PilotState prevState)
    {
        var a = _pilot.Aircraft;
        var ew = sim.GetEwSuite(a.Id);
        var threat = ew?.InboundMissile ?? sim.IncomingMissileOn(a.Id);

        // Always refresh the contact picture first, so the calls below (and the squadron
        // dedup set) reflect the current sensors even on a tick that ends in a Fox call.
        var newContact = UpdateReportedContacts(sim);

        // Tactical call (at most one): missile inbound > new contact > state transition.
        if (_pilot.State == PilotState.Evade && prevState != PilotState.Evade)
        {
            // Missile inbound / break: on the transition into Evade (safety-critical).
            RaiseRadio(sim, threat != null ? RadioCallKind.MissileInbound : RadioCallKind.Break,
                missile: threat?.Type.Name);
        }
        else if (newContact != null)
        {
            // New enemy contact: "bandit" for the first one the squadron reports, a
            // bearing report ("contact at X o'clock") for each later new contact.
            var clock = Radio.ClockPosition(a.Heading, a.Pos, newContact.EstimatedPosition);
            var kind = _pilot.Squadron.ReportedContacts.Count == 0 ? RadioCallKind.Bandit : RadioCallKind.Contact;
            RaiseRadio(sim, kind, clock: clock);
            _pilot.Squadron.ReportedContacts.Add(newContact.TargetId);
        }
        else
        {
            // State transition calls (weapons free/held, RTB, merging).
            var call = DecideTransitionCall(prevState, _pilot.State);
            if (call != null)
                RaiseRadio(sim, call.Value);
        }

        // Fox: a missile was launched this tick (DoAttack set _launchedThisTick). Made in
        // addition to the tactical call above; each pilot calls its own launch.
        if (_launchedThisTick is { } launched)
            RaiseRadio(sim, RadioCallKind.Fox, fox: launched.FoxNumber);

        // Guns: the cannon started firing this tick (firing now, not last tick). Made in
        // addition to the tactical call; called once per gun attack, not every tick.
        if (_firingGuns && !_firingGunsLastTick)
            RaiseRadio(sim, RadioCallKind.Guns);

        // Bingo fuel: the jet dropped below its (distance-aware) bingo level. A status call
        // made in addition to the tactical call; latched so it is called once, not every tick.
        // The level itself is the pilot's (shared with the RTB decision); we only raise the call.
        if (!_hasCalledBingo && a.Fuel < _pilot.BingoFuel(sim))
        {
            RaiseRadio(sim, RadioCallKind.Bingo);
            _hasCalledBingo = true;
        }

        // Tanker diversion (K1): the jet is diverting to a friendly tanker to top off. A
        // status call made in addition to the tactical call; latched so it is called once
        // per diversion, not every tick of it (re-arms when the jet leaves the state - a
        // jet that diverts twice calls twice).
        if (_pilot.State == PilotState.Refuel)
        {
            if (!_hasCalledRefuel)
            {
                RaiseRadio(sim, RadioCallKind.Refuel);
                _hasCalledRefuel = true;
            }
        }
        else
        {
            _hasCalledRefuel = false;
        }

        // Winchester: the jet just spent its last air-to-air weapon (armed -> unarmed edge).
        // Made in addition to the tactical call; called once, not every tick it is unarmed.
        var hasWeapons = a.Loadout.HasAirToAirWeapons;
        if (_hadWeaponsLastTick == true && !hasWeapons)
            RaiseRadio(sim, RadioCallKind.Winchester);
    }

    /// <summary>
    /// Refresh <see cref="_reportedContacts"/> to match the current contact picture and
    /// return the first enemy contact worth calling out (or null). Honest: iterates the
    /// pilot's own <see cref="Aircraft.Contacts"/> (sensors + data link), not truth. A
    /// contact is worth calling out only if it is new to this pilot *and* not already in
    /// <see cref="Squadron.ReportedContacts"/> - i.e. no one in the squadron has called it
    /// out yet (squadron dedup: one pilot per contact, no repeats).
    /// </summary>
    private Contact? UpdateReportedContacts(BattleSimulation sim)
    {
        var a = _pilot.Aircraft;
        var current = new HashSet<int>(a.Contacts.Count);
        Contact? newContact = null;
        foreach (var c in a.Contacts)
        {
            var target = sim.GetAircraft(c.TargetId);
            if (target is not { Alive: true } || target.Faction == a.Faction) continue;
            current.Add(c.TargetId);
            if (newContact == null
                && !_reportedContacts.Contains(c.TargetId)
                && !_pilot.Squadron.ReportedContacts.Contains(c.TargetId))
                newContact = c;
        }
        _reportedContacts.Clear();
        foreach (var id in current) _reportedContacts.Add(id);
        return newContact;
    }

    /// <summary>
    /// The radio call for a state transition, or null if none. Entering Evade is handled
    /// separately (missile inbound / break); leaving Attack to Reform is "weapons held".
    /// </summary>
    private static RadioCallKind? DecideTransitionCall(PilotState prev, PilotState now)
    {
        if (prev == now) return null;
        if (now == PilotState.Reform)
            return prev == PilotState.Attack ? RadioCallKind.WeaponsHeld : RadioCallKind.Reform;
        return now switch
        {
            PilotState.Attack => RadioCallKind.WeaponsFree,
            PilotState.Rtb => RadioCallKind.Rtb,
            _ => null,
        };
    }

    /// <summary>Raise a radio event: the callsign followed by the phrase (e.g. "Hawkeye 1: Bandit bandit").</summary>
    private void RaiseRadio(BattleSimulation sim, RadioCallKind kind, int clock = 12, string? missile = null, int fox = 1)
    {
        sim.RaiseEvent(SimEventType.Radio, $"{_pilot.Aircraft.Callsign}: {Radio.Phrase(kind, clock, missile, fox)}");
    }
}
