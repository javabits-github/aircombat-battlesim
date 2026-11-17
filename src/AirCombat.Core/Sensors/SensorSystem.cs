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
    public required Vec3 EstimatedPosition { get; init; }
    public required double Range { get; init; }
    public required double Quality { get; init; }   // 0..1, confidence in the track
    public required SensorType Source { get; init; }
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
    private readonly BattleSimulation _sim;

    public SensorSystem(BattleSimulation sim) => _sim = sim;

    /// <summary>Rebuild the own-sensor contact picture for every surviving aircraft.</summary>
    public void UpdateContacts()
    {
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

                // Stealth shrinks the range at which radar sees the target.
                var stealthFactor = Math.Pow(e.Model.Rcs, 0.25);
                var effectiveRadarRange = radarRange * stealthFactor;

                // A jamming target degrades our radar.
                var ew = _sim.GetEwSuite(e.Id);
                var jammed = ew != null && ew.Jamming && dist < e.Model.JammerRange;
                if (jammed) effectiveRadarRange *= 0.5;

                // Radar contact (long range, coarser).
                if (dist < effectiveRadarRange)
                {
                    contacts.Add(MakeContact(a, e, dist, effectiveRadarRange, SensorType.Radar,
                        quality: (0.6 + 0.4 * (1 - dist / effectiveRadarRange)) * (jammed ? 0.5 : 1.0),
                        error: 120 + dist * 0.012));
                }

                // Visual contact (short range, sharp; stealth coatings barely matter).
                if (dist < visualRange)
                {
                    contacts.Add(MakeContact(a, e, dist, visualRange, SensorType.Visual,
                        quality: 0.85 + 0.15 * (1 - dist / visualRange),
                        error: 40 + dist * 0.004));
                }

                // IR lock (aspect-limited, for the IR missile).
                if (dist < irLockRange && Math.Abs(a.AspectTo(e)) < MissileTypes.Ir.MaxAspect)
                {
                    contacts.Add(MakeContact(a, e, dist, irLockRange, SensorType.Infrared,
                        quality: 0.7 + 0.3 * (1 - dist / irLockRange),
                        error: 60 + dist * 0.006));
                }
            }

            // Keep the best (highest quality) contact per target.
            a.OwnContacts = contacts
                .GroupBy(c => c.TargetId)
                .Select(g => g.OrderByDescending(c => c.Quality).First())
                .ToList();

            // The aircraft's own radar is searching, or tracking if it holds a radar track.
            a.RadarState = a.OwnContacts.Any(c => c.Source == SensorType.Radar)
                ? RadarState.Track
                : RadarState.Search;
        }
    }

    private Contact MakeContact(Aircraft a, Aircraft e, double dist, double maxRange, SensorType source, double quality, double error)
    {
        // Add sensor position error (random offset, scaled by range).
        var errX = (_sim.Rng.NextDouble() * 2 - 1) * error;
        var errY = (_sim.Rng.NextDouble() * 2 - 1) * error;
        var errZ = (_sim.Rng.NextDouble() * 2 - 1) * error * 0.5;
        var est = e.Pos + new Vec3(errX, errY, Math.Max(0, errZ));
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
    /// </summary>
    private bool HasLineOfSight(Aircraft a, Aircraft e)
    {
        var from = a.Pos;
        var to = e.Pos;
        var dist = (to - from).Length;
        if (dist < 1) return true;

        var steps = (int)(dist / 500.0) + 1;
        var terrain = _sim.Area.Terrain;
        for (var i = 1; i < steps; i++)
        {
            var t = i / (double)steps;
            var p = from + (to - from) * t;
            if (p.Z < terrain.HeightAt(p.X, p.Y)) return false;
        }
        return true;
    }
}
