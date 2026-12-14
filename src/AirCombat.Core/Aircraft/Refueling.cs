namespace AirCombat.Core.Air;

/// <summary>
/// Aerial refueling (K1): a tanker offloads fuel to the friendly receivers holding
/// station inside the refueling envelope. The step is pure state — geometry (the
/// envelope), the tanker's own reserve as the offload floor, and the fixed rate —
/// with no RNG and no events, so a battle with tankers is exactly as deterministic
/// as one without, and the transfer is measurable (the fuel deltas are the pin).
///
/// <para>The model is deliberately minimal (decision 7's role-tagged aircraft): any
/// friendly, alive, non-landed airframe with headroom may receive — a fighter, an
/// AWACS, even another tanker — and a tanker offloads only what is above its own
/// <see cref="AircraftModel.FuelReserve"/> (it never offloads itself into bingo).
/// One pump, however many hoses: the rate (<see cref="Tuning.Refueling.RateKgPerSecond"/>)
/// is shared evenly between the receivers inside the envelope at once, each capped
/// by its headroom and the tanker's remaining offloadable fuel.</para>
/// </summary>
public static class Refueling
{
    /// <summary>
    /// Advance the transfer by one tick: every tanker with offloadable fuel moves
    /// <see cref="Tuning.Refueling.RateKgPerSecond"/>·dt (shared with its receivers)
    /// into the friendly aircraft inside <see cref="Tuning.Refueling.Envelope"/>.
    /// Called from <see cref="BattleSimulation.Tick"/> after the physics (the
    /// positions are the ones just flown) and before the weapons.
    /// </summary>
    public static void Step(BattleSimulation sim, double dt)
    {
        foreach (var tanker in sim.Aircraft)
        {
            if (tanker.Model.Role != AirframeRole.Tanker) continue;
            if (!tanker.Alive || tanker.Landed) continue;

            // The tanker's own reserve stays: it never offloads itself into bingo.
            var offloadable = tanker.Fuel - tanker.Model.FuelReserve;
            if (offloadable <= 0) continue;

            // The receivers in the envelope, in the aircraft list's (stable) order —
            // the transfer sequence is a pure function of the battle state, so the
            // battle stays deterministic (the same order the sensors and the pilots
            // iterate).
            List<Aircraft>? receivers = null;
            foreach (var receiver in sim.Aircraft)
            {
                if (receiver.Id == tanker.Id) continue;
                if (receiver.Faction != tanker.Faction) continue;
                if (!receiver.Alive || receiver.Landed) continue;
                if (receiver.Model.FuelCapacity - receiver.Fuel <= 0) continue;
                if (tanker.DistanceTo(receiver) > Tuning.Refueling.Envelope) continue;
                (receivers ??= new List<Aircraft>()).Add(receiver);
            }
            if (receivers is not { Count: > 0 }) continue;

            // One pump: the rate is shared evenly between the receivers at once,
            // each capped by its headroom and the tanker's remaining offloadable
            // fuel (a receiver that tops out stops taking; the rest keep the share).
            var share = Tuning.Refueling.RateKgPerSecond * dt / receivers.Count;
            foreach (var receiver in receivers)
            {
                var give = Math.Min(share,
                    Math.Min(receiver.Model.FuelCapacity - receiver.Fuel, offloadable));
                if (give <= 0) continue;
                tanker.Fuel -= give;
                receiver.Fuel += give;
                offloadable -= give;
            }
        }
    }
}
