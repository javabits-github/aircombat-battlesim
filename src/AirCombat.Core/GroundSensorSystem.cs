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

    /// <summary>Rebuild the contact picture for every operational ground radar.</summary>
    public void Update()
    {
        var w = _sim.Weather;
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

            var contacts = new List<Contact>(8);
            var baseRange = range * w.SensorFactor;

            foreach (var a in _sim.Aircraft)
            {
                if (!a.Alive || a.Faction == g.Faction) continue;

                var dist = (a.Pos - g.Position).Length;
                if (dist > baseRange) continue;

                // Stealth shrinks radar range (¼ power law). X7: clamp Rcs to ≥ 0 so a
                // negative (invalid) value can't make Math.Pow return NaN.
                var stealthFactor = Math.Pow(Math.Max(0, a.Model.Rcs), 0.25);
                if (dist > baseRange * stealthFactor) continue;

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

                // Jamming degrades ground radars strongly.
                var ew = _sim.GetEwSuite(a.Id);
                var jammed = ew != null && ew.Jamming && dist < a.Model.JammerRange;
                var quality = (0.7 + 0.3 * (1 - dist / baseRange)) * (jammed ? 0.35 : 1.0);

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
                contacts.Add(new Contact
                {
                    TargetId = a.Id,
                    EstimatedPosition = track.Position,
                    // Velocity comes from radar Doppler, which is accurate — not from the
                    // noisy position track (differentiating a coarse position fix amplifies
                    // its error into a wildly wrong velocity). The position stays the
                    // smoothed track; the velocity is the honest Doppler measurement.
                    EstimatedVelocity = a.Velocity,
                    Range = dist,
                    Quality = MathUtil.Clamp(quality, 0, 1),
                    Source = SensorType.Radar,
                });
            }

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
