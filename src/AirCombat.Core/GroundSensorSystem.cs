using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Ground;
using AirCombat.Core.Vectors;
using AirCombat.Core.Sensors;

namespace AirCombat.Core;

/// <summary>
/// Models ground-based radar sensors (early-warning radars and SAM fire-control
/// radars). Detection applies the same honest-sensing rules as air sensors, plus the
/// ground-specific <b>radar horizon</b>: because of Earth curvature a ground radar
/// cannot see low-flying targets beyond ~4.124·(√h₁+√h₂) km — the key constraint that
/// makes low-altitude penetration a real tactic.
/// </summary>
public sealed class GroundSensorSystem
{
    private readonly BattleSimulation _sim;

    /// <summary>Per-radar, per-target tracks (radar id → target id → track).</summary>
    private readonly Dictionary<int, Dictionary<int, Sensors.Track>> _tracks = new();

    /// <summary>Create the ground sensor system for a battle.</summary>
    public GroundSensorSystem(BattleSimulation sim) => _sim = sim;

    private Sensors.Track GetTrack(int radarId, int targetId)
    {
        if (!_tracks.TryGetValue(radarId, out var byTarget))
        {
            byTarget = new Dictionary<int, Sensors.Track>();
            _tracks[radarId] = byTarget;
        }
        if (!byTarget.TryGetValue(targetId, out var track))
        {
            track = new Sensors.Track();
            byTarget[targetId] = track;
        }
        return track;
    }

    /// <summary>
    /// The existing track for a target, or null if none — without creating one (mirrors the
    /// air sensor's PeekTrack: reading a track's state — the C7 confirmation — must not
    /// leave a ghost track for a target this radar does not actually track).
    /// </summary>
    private Sensors.Track? PeekTrack(int radarId, int targetId)
    {
        if (!_tracks.TryGetValue(radarId, out var byTarget)) return null;
        return byTarget.TryGetValue(targetId, out var track) ? track : null;
    }

    /// <summary>
    /// How long (s) a track coasts after its last fix before it is dropped (X11). A
    /// temporarily-masked target stays in the radar's picture for this window, predicted
    /// forward on its last velocity, so the shared (data-link) picture does not flicker.
    /// </summary>
    private const double CoastWindow = 3.0;

    /// <summary>
    /// X11: emit coasted contacts for this radar's tracks that were *not* updated this
    /// tick (the target is temporarily masked), and drop tracks that have coasted past the
    /// window or whose target is gone. Detected targets are already in <paramref name="contacts"/>
    /// (their track was updated this tick, so <c>LastTime == time</c>) and are skipped.
    /// Coasting is pure prediction (no RNG), so it keeps the sim deterministic.
    /// </summary>
    private void CoastTracks(GroundUnit g, List<Contact> contacts, double time)
    {
        if (!_tracks.TryGetValue(g.Id, out var byTarget) || byTarget.Count == 0) return;

        var toRemove = new List<int>();
        var coasting = new List<(int TargetId, Sensors.Track Track)>();
        foreach (var (targetId, track) in byTarget)
        {
            // Updated this tick → already in the contact list; do not duplicate it.
            if (track.LastTime >= time) continue;

            // A destroyed (or vanished) target's track is dropped immediately: coasting it
            // would leave a ghost contact in the shared picture.
            var target = _sim.GetAircraft(targetId);
            if (target == null || !target.Alive)
            {
                toRemove.Add(targetId);
                continue;
            }

            var gap = time - track.LastTime;
            if (gap > CoastWindow)
            {
                toRemove.Add(targetId); // coasted too long; the track is stale
                continue;
            }

            coasting.Add((targetId, track));
        }

        // Emit the coasted contacts in a stable, spec-defined order (by target id) rather
        // than the dictionary's enumeration order: after a remove + re-add, slot reuse can
        // reorder a Dictionary's enumeration, and that order feeds order-dependent
        // data-link merges and pilot decisions. The target id is unique per track, so the
        // sort is a total order — the picture becomes a pure function of the set of
        // coasting targets, independent of slot history or runtime.
        coasting.Sort((x, y) => x.TargetId.CompareTo(y.TargetId));
        foreach (var (targetId, track) in coasting)
        {
            var gap = time - track.LastTime;
            // Coast: predict the position forward on the last velocity. While masked the
            // radar's Doppler is lost too, so the (noisier) track velocity is the best
            // honest estimate. The quality decays with the coast's age so a stale track
            // loses any data-link tie to a fresher allied contact.
            var coasted = track.Position + track.Velocity * gap;
            contacts.Add(new Contact
            {
                TargetId = targetId,
                EstimatedPosition = coasted,
                EstimatedVelocity = track.Velocity,
                Range = (coasted - g.Position).Length,
                Quality = 0.3 * (1.0 - gap / CoastWindow),
                Source = SensorType.Radar,
                IsCoasted = true, // a pure prediction, not a fresh fix — the launch gate refuses it
            });
        }

        foreach (var id in toRemove) byTarget.Remove(id);
    }

    /// <summary>Rebuild the contact picture for every operational ground radar.</summary>
    public void Update()
    {
        foreach (var g in _sim.GroundUnits)
        {
            if (!g.Alive)
            {
                g.RadarState = RadarState.Off;
                continue;
            }

            var (range, height) = g switch
            {
                GroundRadar gr => (gr.Range, gr.Height),
                SamSite s => (s.RadarRange, s.Height),
                _ => (0.0, 0.0),
            };
            if (range <= 0) continue;

            // T3.3: the radar feels the weather at its own location (the front's band here;
            // a ground antenna sits at the surface, so the wind shear adds nothing). With no
            // spatial variation this is the global weather itself.
            var w = _sim.WeatherAt(g.Position);

            var contacts = new List<Contact>(8);
            var baseRange = range * w.SensorFactor;

            foreach (var a in _sim.Aircraft)
            {
                if (!a.Alive || a.Faction == g.Faction) continue;

                var dist = (a.Pos - g.Position).Length;
                if (dist > baseRange) continue;

                // Stealth shrinks radar range (¼ power law). The RCS is aspect-dependent
                // (T2.3): the angle between the target's nose and the line from the
                // target to the radar selects the front/side/rear lobe. RcsAt clamps to
                // ≥ 0, so invalid data cannot make the ¼-power scale NaN (X7).
                var aspect = MathUtil.WrapAngle(Vec3.HeadingOf(g.Position - a.Pos) - a.Heading);
                var stealthFactor = Math.Pow(a.Model.RcsAt(aspect), 0.25);

                // Jamming (T3.2(a)): a jamming target loads a ground radar twice as
                // hard as an air radar (a large ground dish gathers more of the noise)
                // and shortens its detection range to the burn-through radius. (X12:
                // this reads the *previous* tick's jammer state — the EW suites that
                // set it run later in the tick, and the suites themselves read the
                // pilot's previous-tick scheduling decision — so this is two ticks
                // behind the pilot. A deliberate lag, not a bug to "fix" by reordering.)
                var ew = _sim.GetEwSuite(a.Id);
                var jammed = ew != null && ew.Jamming && dist < a.Model.JammerRange;
                var jamPower = jammed ? a.Model.JammerPower : 0.0;
                var effectiveRange = baseRange * stealthFactor;
                if (jamPower > 0)
                    effectiveRange = JammingPhysics.BurnThroughRange(effectiveRange, jamPower, JammingPhysics.GroundSensitivity);
                if (dist > effectiveRange) continue;

                // Radar horizon (Earth curvature). The horizon is a *horizontal* distance,
                // so compare it against the horizontal (X-Y) range, not the 3-D slant (X4):
                // a high target's slant range is longer than its horizontal range, so the
                // slant comparison was slightly conservative.
                var dx = a.Pos.X - g.Position.X;
                var dy = a.Pos.Y - g.Position.Y;
                var horiz = Math.Sqrt(dx * dx + dy * dy);
                if (horiz > RadarHorizon(height, a.Altitude)) continue;

                // Low-altitude clutter (X3): a target close to the *ground* (low AGL) is
                // masked by ground clutter, regardless of its MSL altitude. Compare against
                // the terrain height at the target, not sea level.
                var agl = a.Altitude - _sim.Area.Terrain.HeightAt(a.Pos.X, a.Pos.Y);
                if (agl < 30) continue;

                // Terrain line-of-sight.
                if (!HasLineOfSight(g.Position, a.Pos)) continue;

                // T2.3(b): Doppler notch, AGL-scaled — a target crossing the beam
                // (|radial| ≤ 30 m/s) is rejected by the clutter/MTI processing in
                // proportion to the ground clutter in the beam, which scales with the
                // target's AGL: a low target sits in the clutter (× 0.4 at 30 m AGL), a
                // high target has none to justify a cut (≈ 1 above ~1 km AGL). The ground
                // radar's notch is therefore the clutter factor itself, not the flat
                // air-radar cut — a high crossing target is still seen. (The horizon and
                // the hard < 30 m AGL clutter gate above are unchanged.)
                var notchRadial = Vec3.Dot(a.Velocity, (a.Pos - g.Position).Normalized);
                if (RadarPhysics.InNotch(notchRadial)
                    && dist > effectiveRange * RadarPhysics.ClutterFactor(agl))
                    continue;

                // T3.2(a): the jamming degrades the track quality with the load (the
                // ground sensitivity is applied in the factor; see JammingPhysics).
                // C7 adds the same two radar-quality terms as the air path — the scan
                // ripple (the beam's azimuth relative to the target) and the track
                // confirmation (the held time; PeekTrack, no ghost side effect, one tick
                // of lag — the track is folded below). Quality only: the detection
                // membership (range / horizon / clutter / notch / LOS above) is unchanged.
                var quality = (0.7 + 0.3 * (1 - dist / baseRange))
                    * JammingPhysics.QualityFactor(dist, jamPower, JammingPhysics.GroundSensitivity)
                    * RadarPhysics.ScanFactor(_sim.Time, g.Id, Vec3.HeadingOf(a.Pos - g.Position))
                    * RadarPhysics.ConfirmationFactor(PeekTrack(g.Id, a.Id)?.HeldSeconds ?? 0.0);

                // Ground radars report a *coarse* position (range + bearing error scaled by
                // range), not the true position. This picture flows into the data link, so a
                // data-linked fighter must not receive the exact position of anything a ground
                // radar sees. Smooth the noisy fix into a track so the shared picture carries
                // a stable position.
                var err = 120 + dist * 0.012;
                var measurement = a.Pos + new Vec3(
                    (_sim.Rng.NextDouble() * 2 - 1) * err,
                    (_sim.Rng.NextDouble() * 2 - 1) * err,
                    (_sim.Rng.NextDouble() * 2 - 1) * err * 0.5);
                var track = GetTrack(g.Id, a.Id);
                track.Update(measurement, _sim.Time);
                track.Source = SensorType.Radar; // X11: ground radars only produce radar fixes
                // Velocity comes from radar Doppler, which is accurate (a few m/s of
                // measurement error) — not from the noisy position track (differentiating
                // a coarse position fix amplifies its error into a wildly wrong velocity).
                // The position stays the smoothed track; the velocity is the honest Doppler
                // measurement.
                //
                // A Doppler measures only the *radial* (line-of-sight) component of the
                // target's velocity — the rate at which the range is closing/opening — not
                // the full vector. The tangential (cross-track) component is invisible to a
                // single stationary radar. Project the true velocity onto the line of sight
                // and add the Doppler's small measurement noise (Q3) so the shared picture
                // carries what a real ground radar can actually see — accurate but not
                // exact, matching the air path, which derives velocity from its (noisy)
                // track.
                var losDir = (a.Pos - g.Position).Normalized;
                var radial = Vec3.Dot(a.Velocity, losDir)
                    + (_sim.Rng.NextDouble() * 2 - 1) * 3.0; // ±3 m/s Doppler error
                var radialVelocity = losDir * radial;
                contacts.Add(new Contact
                {
                    TargetId = a.Id,
                    EstimatedPosition = track.Position,
                    EstimatedVelocity = radialVelocity,
                    Range = dist,
                    Quality = MathUtil.Clamp(quality, 0, 1),
                    Source = SensorType.Radar,
                });
            }

            // X11: coast tracks that were not updated this tick, so a temporarily-masked
            // target stays in the shared picture for a short window instead of flickering.
            CoastTracks(g, contacts, _sim.Time);

            switch (g)
            {
                case GroundRadar gr:
                    gr.Contacts.Clear();
                    gr.Contacts.AddRange(contacts);
                    break;
                case SamSite s:
                    s.Contacts.Clear();
                    s.Contacts.AddRange(contacts);
                    break;
            }

            // The unit's radar is tracking if it holds any contact, else searching.
            g.RadarState = contacts.Count > 0 ? RadarState.Track : RadarState.Search;
        }

        // A new sensor picture is available; invalidate any cached RWR tracking maps.
        _sim.BumpSensorGeneration();
    }

    /// <summary>
    /// Radar horizon distance (meters) between a sensor at <paramref name="radarHeight"/>
    /// and a target at <paramref name="targetAltitude"/>, from Earth curvature. This is a
    /// <b>horizontal</b> distance (X4): compare it against the X-Y range, not the 3-D slant.
    /// </summary>
    public static double RadarHorizon(double radarHeight, double targetAltitude) =>
        4124.0 * (Math.Sqrt(Math.Max(0, radarHeight)) + Math.Sqrt(Math.Max(0, targetAltitude)));

    /// <summary>
    /// Line-of-sight test, ray-marched over the terrain. Same performance guards as the
    /// air sensor (D2): a flat map is unobstructed (both endpoints above ground), and the
    /// march step is capped so a distant pair can't force an unbounded number of samples.
    /// </summary>
    private bool HasLineOfSight(Vec3 from, Vec3 to)
    {
        var dist = (to - from).Length;
        if (dist < 1) return true;

        var terrain = _sim.Area.Terrain;
        if (terrain is FlatTerrain) return true; // flat ground: unobstructed

        var steps = (int)(dist / 500.0) + 1;
        steps = Math.Min(steps, 128); // bound the sample count for distant pairs
        for (var i = 1; i < steps; i++)
        {
            var t = i / (double)steps;
            var p = from + (to - from) * t;
            if (p.Z < terrain.HeightAt(p.X, p.Y)) return false;
        }
        return true;
    }
}
