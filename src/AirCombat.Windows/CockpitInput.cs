using AirCombat.Core.AI;
using Microsoft.Xna.Framework.Input;

namespace AirCombat.Windows;

/// <summary>
/// The W1 keyboard mapping: raw keys → <see cref="ManualInput"/> flight commands + the
/// M1 weapon/command intents. This is the thin playable fallback the W1 skeleton flies with —
/// W2 replaces it with the shared input mapper (gamepad first: dead zones, smoothing,
/// calibration, remapping — the same <see cref="ManualInput"/> output, one seam serving both
/// frontends). The commands themselves ride the landed M1 seam: flight values are written to
/// the jet's <see cref="ManualInput"/> every frame (the sim reads them at the tick boundary),
/// discrete intents queue via <see cref="Pilot.QueueCommand"/> and execute through the same
/// honest weapon gates the AI's shots use.
///
/// <para>Mapping (W1): W/S climb, A/D turn, Q/E roll, PageUp/PageDown throttle, B afterburner
/// (held); G or Space gun (held — one command per tick the trigger is held, the M1 trigger
/// discipline); 1/2/3 Fox 1/2/3; C cycle target; X countermeasures.</para>
/// </summary>
internal sealed class CockpitInput
{
    // Full-deflection command values. The flight model eases the bank and limits the turn
    // itself (the same channels the AI's commands ride), so full stick is safe — the model's
    // limits, not these constants, are what the jet can actually fly. W2's shared mapper owns
    // the exact ranges once the gamepad lands.
    public const double MaxTurnRadPerSec = 0.5;
    public const double MaxClimbMs = 60.0;
    public const double MaxRollRadPerSec = 2.0;
    public const double ThrottleRatePerSec = 0.5;

    /// <summary>The jet's <see cref="ManualInput"/> — owned by the front-end, written every
    /// frame, read by the sim at the tick boundary (the M1 seam's contract).</summary>
    public ManualInput Manual { get; } = new() { Throttle = 1.0 };

    /// <summary>
    /// Writes this frame's flight commands into <see cref="Manual"/>: turn / climb / roll from
    /// the held keys, the throttle integrating while PageUp / PageDown is held, the afterburner
    /// from B. A key released centers its axis (the jet flies hands-off level, as the M1 tests pin).
    /// </summary>
    public void SampleFlight(KeyboardState keys, double dtSeconds)
    {
        var turn = 0.0;
        if (keys.IsKeyDown(Keys.A) || keys.IsKeyDown(Keys.Left))
        {
            turn -= MaxTurnRadPerSec;
        }

        if (keys.IsKeyDown(Keys.D) || keys.IsKeyDown(Keys.Right))
        {
            turn += MaxTurnRadPerSec;
        }

        var climb = 0.0;
        if (keys.IsKeyDown(Keys.W) || keys.IsKeyDown(Keys.Up))
        {
            climb += MaxClimbMs;
        }

        if (keys.IsKeyDown(Keys.S) || keys.IsKeyDown(Keys.Down))
        {
            climb -= MaxClimbMs;
        }

        var roll = 0.0;
        if (keys.IsKeyDown(Keys.Q))
        {
            roll -= MaxRollRadPerSec;
        }

        if (keys.IsKeyDown(Keys.E))
        {
            roll += MaxRollRadPerSec;
        }

        if (keys.IsKeyDown(Keys.PageUp))
        {
            Manual.Throttle = Math.Clamp(Manual.Throttle + ThrottleRatePerSec * dtSeconds, 0.0, 1.0);
        }

        if (keys.IsKeyDown(Keys.PageDown))
        {
            Manual.Throttle = Math.Clamp(Manual.Throttle - ThrottleRatePerSec * dtSeconds, 0.0, 1.0);
        }

        Manual.Turn = turn;
        Manual.Climb = climb;
        Manual.Roll = roll;
        Manual.Afterburner = keys.IsKeyDown(Keys.B);
    }

    /// <summary>
    /// Queues this frame's press-edge discrete intents: Fox 1/2/3 (keys 1/2/3), target cycle (C),
    /// countermeasures (X). A press queues exactly one command (the edge, not the hold); the
    /// gun is not here — it is a held trigger, metered one command per tick by the game loop
    /// (see <see cref="GunTriggerHeld"/>).
    /// </summary>
    public void QueueDiscretes(KeyboardState keys, KeyboardState previous, Pilot pilot)
    {
        if (keys.IsKeyDown(Keys.D1) && !previous.IsKeyDown(Keys.D1))
        {
            pilot.QueueCommand(ManualCommandKind.LaunchIr);
        }

        if (keys.IsKeyDown(Keys.D2) && !previous.IsKeyDown(Keys.D2))
        {
            pilot.QueueCommand(ManualCommandKind.LaunchSarh);
        }

        if (keys.IsKeyDown(Keys.D3) && !previous.IsKeyDown(Keys.D3))
        {
            pilot.QueueCommand(ManualCommandKind.LaunchArh);
        }

        if (keys.IsKeyDown(Keys.C) && !previous.IsKeyDown(Keys.C))
        {
            pilot.QueueCommand(ManualCommandKind.CycleTarget);
        }

        if (keys.IsKeyDown(Keys.X) && !previous.IsKeyDown(Keys.X))
        {
            pilot.QueueCommand(ManualCommandKind.DeployCountermeasures);
        }
    }

    /// <summary>
    /// Whether the gun trigger is held (G or Space): the game loop queues one
    /// <see cref="ManualCommandKind.FireGun"/> per tick the trigger stays held — the M1
    /// trigger discipline (a burst is a burst of ticks, metered by the gun's rate accumulator).
    /// </summary>
    public static bool GunTriggerHeld(KeyboardState keys) =>
        keys.IsKeyDown(Keys.G) || keys.IsKeyDown(Keys.Space);
}
