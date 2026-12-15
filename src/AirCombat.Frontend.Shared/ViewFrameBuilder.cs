using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Sensors;
using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// Assembles the 3D view's frame from the battle - a pure observer in the
/// <see cref="HudModel"/> / TacView-exporter pattern (<c>frontend-shared-core.md</c> section
/// Shared conventions): it reads sim state, never mutates, never touches the sim RNG, so
/// determinism is intact. Honest sensing holds: contacts come from the player's own picture
/// (<see cref="Aircraft.Contacts"/>), the camera's jet is the player's own jet.
///
/// <para><b>Sub-tick interpolation</b> (the tick-loop contract's payoff - <c>Alpha</c> is
/// "carried for W4's 3D position interpolation"): the sim runs at 10 Hz while the view renders
/// at the display rate, so the frame blends the last two ticks by <c>Alpha</c>. The player
/// jet rides the sim's own previous/current positions (<see cref="Aircraft.PrevPos"/> - exact
/// through catch-up frames); contact tracks keep two generations of sensor estimates, stamped
/// with the sim time each was observed.</para>
///
/// <para><b>The freshness rule:</b> a generation rolls over into the "previous" leg only while
/// it is fresh - observed within <see cref="FreshWindow"/> (one and a half tick intervals) of
/// the current sim time. A continuously-tracked track's generation is always exactly one tick
/// old when the recycle lands (recycles happen when the battle clock advances), so normal
/// rendering blends smoothly; every longer gap snaps to the fresh fix instead of stretching a
/// stale estimate across space - a track that dropped out of the picture and was reacquired
/// (the sensor let go seconds ago; where it was then is worthless), a renderer stall past the
/// window, or a catch-up of several ticks at once (the death-spiral guard caps the gap at
/// <see cref="TickLoop.MaxStepsPerFrame"/> ticks; the display loses a beat of smoothness, the
/// sim never does).</para>
/// </summary>
public sealed class ViewFrameBuilder
{
    /// <summary>
    /// A generation is fresh enough to blend from while it is at most this old: the canonical
    /// tick interval times one and a half. Normal operation recycles exactly one tick after the
    /// generation was observed; anything older (a dropout, a stall, a multi-tick catch-up)
    /// renders at the fresh fix.
    /// </summary>
    public const double FreshWindow = TickLoop.StepSeconds * 1.5;

    private readonly Dictionary<int, ContactSample> _prev = new();
    private readonly Dictionary<int, ContactSample> _cur = new();
    private double _lastTime = double.NaN;

    /// <summary>
    /// Builds the frame for <paramref name="player"/> in <paramref name="sim"/> at
    /// <paramref name="alpha"/> (the tick loop's sub-tick remainder, [0, 1); NaN / negative
    /// reads as 0, above 1 as 1). Call once per render frame, after the tick steps - the
    /// same cadence as <see cref="HudModel.Build"/>.
    /// </summary>
    public ViewFrame Update(Aircraft player, BattleSimulation sim, double alpha)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(sim);

        if (double.IsNaN(alpha) || alpha < 0.0)
        {
            alpha = 0.0;
        }
        else if (alpha > 1.0)
        {
            alpha = 1.0;
        }

        var time = sim.Time;
        var contacts = player.Contacts;
        if (double.IsNaN(_lastTime) || time < _lastTime)
        {
            Restart(contacts, time); // the first frame, or a new battle without an explicit Reset
        }
        else if (time > _lastTime)
        {
            Recycle(contacts, time); // the battle clock advanced: the generations roll over
        }

        _lastTime = time;

        // --- The player's jet: the sim's own previous/current positions, blended by alpha ----
        var playerPos = Lerp(player.PrevPos, player.Pos, alpha);

        // --- The honest contact picture: two generations of estimates, blended ---------------
        var selectedTargetId = sim.GetPilot(player.Id)?.SelectedTargetId;
        var frames = new List<ViewContactFrame>(contacts.Count);
        foreach (var c in contacts)
        {
            var cur = _cur.TryGetValue(c.TargetId, out var sampled)
                ? sampled
                : new ContactSample(c.EstimatedPosition, c.EstimatedVelocity, time); // unobserved yet: the current fix
            var pos = _prev.TryGetValue(c.TargetId, out var previous)
                ? Lerp(previous.Pos, cur.Pos, alpha)
                : cur.Pos; // no previous generation (a fresh fix, or a stale one): render the estimate, not a lerp

            frames.Add(new ViewContactFrame(
                c.TargetId,
                HudModel.LabelFor(sim, c.TargetId), // one name per track, HUD and 3D view alike
                c.Identification,
                c.IsCoasted,
                pos,
                cur.Vel,
                selectedTargetId == c.TargetId));
        }

        frames.Sort((a, b) => a.TargetId.CompareTo(b.TargetId)); // the deterministic order the log replays

        return new ViewFrame(
            playerPos,
            ChaseCamera.ForwardFrom(player.Heading, player.Pitch),
            player.Heading,
            player.Pitch,
            MathUtil.WrapAngle(player.Bank + player.RollAttitude),
            player.Airspeed,
            frames);
    }

    /// <summary>Resets the generations (a new battle starts clean - the platform calls this
    /// on launch, mirroring the tick loop's and the cue mapper's resets).</summary>
    public void Reset()
    {
        _prev.Clear();
        _cur.Clear();
        _lastTime = double.NaN;
    }

    private void Restart(IReadOnlyList<Contact> contacts, double time)
    {
        _prev.Clear();
        _cur.Clear();
        Observe(contacts, time);
    }

    private void Recycle(IReadOnlyList<Contact> contacts, double time)
    {
        // The previous leg is rebuilt from the current one, fresh generations only: a track
        // whose generation is past the freshness window (it left the picture, or the renderer
        // stalled past it) gets no previous leg at all - it snaps to its fresh fix rather than
        // sliding from an estimate the sensor let go of seconds ago.
        _prev.Clear();
        foreach (var (id, sample) in _cur)
        {
            if (time - sample.Time <= FreshWindow)
            {
                _prev[id] = sample;
            }
        }

        _cur.Clear();
        Observe(contacts, time);
    }

    private void Observe(IReadOnlyList<Contact> contacts, double time)
    {
        foreach (var c in contacts)
        {
            _cur[c.TargetId] = new ContactSample(c.EstimatedPosition, c.EstimatedVelocity, time);
        }
    }

    private static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

    private readonly record struct ContactSample(Vec3 Pos, Vec3 Vel, double Time);
}