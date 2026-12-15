using AirCombat.Core;
using AirCombat.Core.Air;
using AirCombat.Core.Vectors;

namespace AirCombat.Frontend.Shared;

/// <summary>
/// Builds the HUD v1 frame from the battle - a pure observer in the TacView-exporter
/// pattern (<c>frontend-shared-core.md</c> section Shared conventions): it reads sim state and
/// events, never mutates, never touches the sim RNG, so determinism is intact. Both cockpit
/// frontends build their frame the same way, and both draw the same canonical list.
///
/// <para><b>Honest sensing holds:</b> contacts come from the player's own picture (own
/// sensors + data-link shares - <see cref="Aircraft.Contacts"/>), warnings from the player's
/// own EW suite, the ticker from the battle's event feed. The frame leaks nothing the
/// cockpit does not already show - no god-view tracks, no off-board truth.</para>
/// </summary>
public static class HudModel
{
    /// <summary>How many of the battle's most recent events the ticker carries (the
    /// renderer shows as many as fit its space).</summary>
    public const int TickerEvents = 12;

    /// <summary>
    /// Builds the HUD frame for <paramref name="player"/> in <paramref name="sim"/>. The
    /// frame is a snapshot: call it once per render frame, after the tick steps.
    /// </summary>
    public static HudFrame Build(Aircraft player, BattleSimulation sim)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(sim);

        // --- Flight state (display units) -------------------------------------------------
        var headingDeg = HudMath.HeadingDeg(player.Heading);
        var pitchDeg = HudMath.PitchDeg(player.ClimbRate, player.Speed);
        var rollDeg = MathUtil.WrapAngle(player.Bank + player.RollAttitude) * HudMath.DegPerRad;
        var fuelFraction = player.Model.FuelCapacity > 0.0
            ? MathUtil.Clamp(player.Fuel / player.Model.FuelCapacity, 0.0, 1.0)
            : 0.0;

        var pilot = sim.GetPilot(player.Id);
        var isManual = pilot?.Manual is not null;
        var selectedTargetId = pilot?.SelectedTargetId;

        // --- The honest contact picture ----------------------------------------------------
        // Scope geometry uses the distance to each contact's *estimated* position (what the
        // sensor says is there), not the sensor's separate range field - the picture stays
        // geometrically consistent with where the tracks are drawn.
        var furthestM = 0.0;
        foreach (var c in player.Contacts)
        {
            furthestM = Math.Max(furthestM, Distance(player.Pos, c.EstimatedPosition));
        }

        var scopeRangeM = HudMath.PickScopeRangeM(furthestM);
        var contacts = new List<HudContactFrame>(player.Contacts.Count);
        foreach (var c in player.Contacts)
        {
            var rangeM = Distance(player.Pos, c.EstimatedPosition);
            var bearingDeg = HudMath.BearingDeg(player.Pos, c.EstimatedPosition);
            var relBearingDeg = HudMath.RelativeBearingDeg(player.Heading, bearingDeg);
            contacts.Add(new HudContactFrame(
                c.TargetId,
                LabelFor(sim, c.TargetId),
                c.Identification,
                c.IsCoasted,
                rangeM,
                relBearingDeg,
                HudMath.ElevationDeg(player.Pos, c.EstimatedPosition),
                HudMath.ProjectToScope(rangeM, relBearingDeg, scopeRangeM),
                selectedTargetId == c.TargetId));
        }

        contacts.Sort((a, b) => a.TargetId.CompareTo(b.TargetId)); // the deterministic order the log replays

        // --- Weapon / fuel state -----------------------------------------------------------
        var stores = new List<HudStoreFrame>(player.Loadout.Missiles.Count);
        foreach (var ml in player.Loadout.Missiles)
        {
            if (ml.Count > 0)
            {
                stores.Add(new HudStoreFrame(ml.Type.Name, ml.Count, ml.Type.FoxNumber));
            }
        }

        // --- Warnings (the player's own EW suite) ------------------------------------------
        var ew = sim.GetEwSuite(player.Id);
        double? inboundBearingDeg = ew?.InboundMissileEstimate is { } estimate
            ? HudMath.BearingDeg(player.Pos, estimate)
            : null;
        var warnings = new HudWarnings(
            ew?.RwrAlert ?? false,
            ew?.GroundRwrAlert ?? false,
            ew?.InboundMissile is not null,
            inboundBearingDeg);

        // --- Event ticker -------------------------------------------------------------------
        var from = Math.Max(0, sim.Events.Count - TickerEvents);
        var ticker = new List<HudEventLine>(sim.Events.Count - from);
        for (var i = from; i < sim.Events.Count; i++)
        {
            var e = sim.Events[i];
            ticker.Add(new HudEventLine(e.Time, e.Type, e.Message));
        }

        return new HudFrame(
            headingDeg,
            pitchDeg,
            rollDeg,
            player.Airspeed,
            player.Altitude,
            player.ClimbRate,
            player.Throttle,
            player.Afterburner,
            fuelFraction,
            player.Integrity,
            player.Callsign,
            player.Model.Name,
            isManual,
            selectedTargetId,
            scopeRangeM,
            contacts,
            player.Loadout.GunAmmo,
            player.Loadout.Flares,
            player.Loadout.Chaff,
            stores,
            warnings,
            ticker,
            sim.Time,
            sim.Result,
            sim.Seed);
    }

    /// <summary>
    /// What the HUD calls a track: the target's callsign when the jet's picture carries a
    /// known entity, else <c>TRACK n</c> - the honest stand-in for a contact the jet has no
    /// name for (the picture, not the battle's full registry, is what the pilot knows).
    /// Internal so the 3D view's frame builder (W4) labels tracks the same way - the player
    /// reads one name per track, HUD and 3D view alike.
    /// </summary>
    internal static string LabelFor(BattleSimulation sim, int targetId)
    {
        foreach (var a in sim.Aircraft)
        {
            if (a.Id == targetId)
            {
                return a.Callsign;
            }
        }

        return $"TRACK {targetId}";
    }

    private static double Distance(Vec3 a, Vec3 b)
    {
        var d = b - a;
        return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
    }
}
