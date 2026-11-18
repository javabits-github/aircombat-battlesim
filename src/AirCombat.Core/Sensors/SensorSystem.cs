using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.EW;
using AirCombat.Core.Vectors;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.Sensors;

public enum SensorType { Radar, Visual, Infrared }

/// <summary>
/// A detected enemy as seen through one sensor. The position is an *estimate* (with
/// sensor error), not the true position — this is what makes the simulation honest:
/// a pilot can only act on what its sensors report.
/// </summary>
public sealed class Contact
{
    public required int TargetId { get; init; }
    public required Vec3 EstimatedPosition { get; set; }
    public required double Range { get; init; }
    public required double Quality { get; init; }   // 0..1, confidence in the track
    public required SensorType Source { get; init; }

    /// <summary>
    /// Estimated target velocity (m/s) derived from the track — the honest stand-in for
    /// a radar's Doppler / track-velocity. Zero until the track has a second fix.
    /// </summary>
    public Vec3 EstimatedVelocity { get; set; }
}

/// <summary>
/// A per-observer, per-target track: the smoothed position and velocity estimate a
/// sensor reports. A real radar tracks a target over time rather than re-noising it
/// independently every tick; this lightweight constant-velocity tracker (a first-order
/// approximation of a Kalman filter) yields a stable position and a usable velocity
/// estimate.
/// </summary>
public sealed class Track
{
    /// <summary>
    /// How aggressively the track updates its velocity from position innovations (0..1).
    /// Lower = steadier but slower to converge; higher = faster but noisier. Sensors use
    /// the default 0.2; a missile seeker uses a lower value for a steadier lead point.
    /// </summary>
    private readonly double _velocityGain;

    public Vec3 Position;
    public Vec3 Velocity;
    public bool HasFix;
    public double LastTime;

    public Track(double velocityGain = 0.2) => _velocityGain = velocityGain;

    /// <summary>Fold a new raw measurement into the track (predict, then smooth).</summary>
    public void Update(Vec3 measurement, double time)
    {
        if (!HasFix)
        {
            Position = measurement;
            Velocity = Vec3.Zero;
            HasFix = true;
            LastTime = time;
            return;
        }

        var gap = Math.Max(1e-6, time - LastTime);
        LastTime = time;

        var predicted = Position + Velocity * gap;
        var innovation = measurement - predicted;
        Position = predicted + innovation * 0.5;
        Velocity = Velocity + (innovation / gap) * _velocityGain;
    }
}

/// <summary>
/// Models each aircraft's radar, visual and IR sensors. Every tick it rebuilds each
/// aircraft's <see cref="Aircraft.OwnContacts"/>, applying:
///  - range limits (radar / visual / IR lock),
///  - stealth (target RCS shrinks radar range by the ¼ power),
///  - jamming (a jamming target degrades our radar),
///  - weather degradation (clouds, rain, low visibility),
///  - terrain masking (line-of-sight ray-march over the map),
///  - sensor position error (scaled by range).
/// </summary>
public sealed class SensorSystem
{
    /// <summary>
    /// Upper bound on the terrain ray-march samples for a single line-of-sight test (D2).
    /// At the base 500 m step this caps the march at ~64 km of range; beyond that the
    /// step grows with distance so a far pair never forces an unbounded number of samples.
    /// (A no-op on the 40 km modern map, where in-range pairs stay well under the cap.)
    /// </summary>
    private const int MaxLosSteps = 128;

    private readonly BattleSimulation _sim;

    public SensorSystem(BattleSimulation sim) => _sim = sim;

    /// <summary>Rebuild the own-sensor contact picture for every surviving aircraft.</summary>
    public void UpdateContacts()
    {
        var time = _sim.Time;
        foreach (var a in _sim.Aircraft)
        {
            if (!a.Alive)
            {
                a.OwnContacts.Clear();
                a.RadarState = RadarState.Off;
                continue;
            }

            var contacts = new List<Contact>(8);
            var w = _sim.Weather;

            var radarRange = a.Model.RadarRange * w.SensorFactor;
            var visualRange = a.Model.VisualRange * w.Visibility * (1.0 - 0.5 * w.Precipitation);
            var irLockRange = MissileTypes.Ir.LockRange * w.MissileFactor;

            foreach (var e in _sim.Aircraft)
            {
                if (!e.Alive || e.Faction == a.Faction) continue;

                var dist = a.DistanceTo(e);
                if (dist > radarRange && dist > visualRange && dist > irLockRange) continue;
                if (!HasLineOfSight(a, e)) continue;

                // Stealth shrinks the range at which radar sees the target. X7: clamp Rcs
                // to ≥ 0 so a negative (invalid) value can't make Math.Pow return NaN.
                var stealthFactor = Math.Pow(Math.Max(0, e.Model.Rcs), 0.25);
                var effectiveRadarRange = radarRange * stealthFactor;

                // A jamming target degrades our radar.
                var ew = _sim.GetEwSuite(e.Id);
                var jammed = ew != null && ew.Jamming && dist < e.Model.JammerRange;
                if (jammed) effectiveRadarRange *= 0.5;

                // Keep the best (highest quality) sensor contact for this target.
                Contact? best = null;

                // Radar contact (long range, coarser).
                if (dist < effectiveRadarRange)
                    best = Better(best, MakeContact(a, e, dist, effectiveRadarRange, SensorType.Radar,
                        quality: (0.6 + 0.4 * (1 - dist / effectiveRadarRange)) * (jammed ? 0.5 : 1.0),
                        error: 120 + dist * 0.012));

                // Visual contact (short range, sharp; stealth coatings barely matter).
                if (dist < visualRange)
                    best = Better(best, MakeContact(a, e, dist, visualRange, SensorType.Visual,
                        quality: 0.85 + 0.15 * (1 - dist / visualRange),
                        error: 40 + dist * 0.004));

                // IR lock (aspect-limited, for the IR missile).
                if (dist < irLockRange && Math.Abs(a.AspectTo(e)) < MissileTypes.Ir.MaxAspect)
                    best = Better(best, MakeContact(a, e, dist, irLockRange, SensorType.Infrared,
                        quality: 0.7 + 0.3 * (1 - dist / irLockRange),
                        error: 60 + dist * 0.006));

                if (best == null) continue;

                // Smooth the track so the reported position and the derived velocity are
                // stable (a radar tracks; it does not re-noise the same target every tick).
                var track = GetTrack(a.Id, e.Id);
                track.Update(best.EstimatedPosition, time);
                best.EstimatedPosition = track.Position;
                best.EstimatedVelocity = track.Velocity;
                contacts.Add(best);
            }

            a.OwnContacts = contacts;

            // The aircraft's own radar is searching, or tracking if it holds a radar track.
            a.RadarState = a.OwnContacts.Any(c => c.Source == SensorType.Radar)
                ? RadarState.Track
                : RadarState.Search;
        }

        // A new sensor picture is available; invalidate any cached RWR tracking maps.
        _sim.BumpSensorGeneration();
    }

    /// <summary>The higher-quality contact (the existing one wins ties).</summary>
    private static Contact? Better(Contact? existing, Contact candidate) =>
        existing == null || candidate.Quality > existing.Quality ? candidate : existing;

    /// <summary>Per-observer, per-target tracks (observer id → target id → track).</summary>
    private readonly Dictionary<int, Dictionary<int, Track>> _tracks = new();

    private Track GetTrack(int observerId, int targetId)
    {
        if (!_tracks.TryGetValue(observerId, out var byTarget))
        {
            byTarget = new Dictionary<int, Track>();
            _tracks[observerId] = byTarget;
        }
        if (!byTarget.TryGetValue(targetId, out var track))
        {
            track = new Track();
            byTarget[targetId] = track;
        }
        return track;
    }

    private Contact MakeContact(Aircraft a, Aircraft e, double dist, double maxRange, SensorType source, double quality, double error)
    {
        // Add sensor position error (random offset, scaled by range). The Z error is
        // symmetric (not clamped to ≥ 0) so the altitude estimate has no one-sided bias:
        // a clamped error would always over-estimate altitude, and the pilot intercepts
        // toward the estimate.
        var errX = (_sim.Rng.NextDouble() * 2 - 1) * error;
        var errY = (_sim.Rng.NextDouble() * 2 - 1) * error;
        var errZ = (_sim.Rng.NextDouble() * 2 - 1) * error * 0.5;
        var est = e.Pos + new Vec3(errX, errY, errZ);
        return new Contact
        {
            TargetId = e.Id,
            EstimatedPosition = est,
            Range = dist,
            Quality = MathUtil.Clamp(quality, 0, 1),
            Source = source,
        };
    }

    /// <summary>
    /// Line-of-sight test between two points, ray-marched over the terrain. Radar and
    /// visual sensors are blocked by ground in the way.
    ///
    /// Two performance guards (D2) keep this O(1) in the common case instead of
    /// O(range/500m) per pair, which is what made the per-tick O(N²) sensor pass the
    /// dominant cost at 100+ aircraft:
    ///  - A <see cref="FlatTerrain"/> map has no ground to block anything, and both
    ///    endpoints are airborne (a live aircraft is above the ground), so the line is
    ///    never occluded — return true without marching. This is exact, not an
    ///    approximation: on flat ground every interpolated point is above the terrain.
    ///  - On real (heightmap) terrain the march step is capped so a very distant pair
    ///    can't force hundreds of samples; the step grows with range to bound the work.
    /// </summary>
    private bool HasLineOfSight(Aircraft a, Aircraft e)
    {
        var from = a.Pos;
        var to = e.Pos;
        var dist = (to - from).Length;
        if (dist < 1) return true;

        var terrain = _sim.Area.Terrain;
        if (terrain is FlatTerrain) return true; // flat ground: unobstructed (see above)

        var steps = (int)(dist / 500.0) + 1;
        steps = Math.Min(steps, MaxLosSteps); // bound the sample count for distant pairs
        for (var i = 1; i < steps; i++)
        {
            var t = i / (double)steps;
            var p = from + (to - from) * t;
            if (p.Z < terrain.HeightAt(p.X, p.Y)) return false;
        }
        return true;
    }
}
