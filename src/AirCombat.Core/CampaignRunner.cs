using AirCombat.Core.Air;

namespace AirCombat.Core;

/// <summary>One mission's outcome as recorded by <see cref="CampaignRunner"/> (K3).</summary>
public sealed class CampaignMissionResult
{
    /// <summary>The mission's index in the campaign (0-based, in order).</summary>
    public required int Index { get; init; }

    /// <summary>The scenario factory the mission flew.</summary>
    public required string Scenario { get; init; }

    /// <summary>The mission's seed.</summary>
    public required int Seed { get; init; }

    /// <summary>Ticks the battle ran (0.1 s each).</summary>
    public required int TicksRun { get; init; }

    /// <summary>Whether the battle ended by <c>BattleOver</c> (true) or the tick cap (false).</summary>
    public required bool BattleEnded { get; init; }

    /// <summary>Surviving aircraft per squadron after capture (faction, squadron, count).</summary>
    public required IReadOnlyList<(Faction Faction, string Squadron, int Survivors)> Survivors { get; init; }
}

/// <summary>A campaign run's full record (K3): the advanced campaign plus one result per mission.</summary>
public sealed class CampaignRunResult
{
    /// <summary>The campaign as it stands after the run (state captured mission by mission).</summary>
    public required Campaign Campaign { get; init; }

    /// <summary>One result per mission, in order.</summary>
    public required IReadOnlyList<CampaignMissionResult> Missions { get; init; }
}

/// <summary>
/// Runs a campaign headlessly, mission after mission (K3). Each mission is built with the
/// campaign's <b>current</b> squadron state (the overlay in <see cref="Scenario.Build"/>),
/// flown to <c>BattleOver</c> or a tick cap, and its outcome is captured back into the
/// campaign state (hard attrition: survivors carry fuel, stores, wounds, and skill into
/// the next mission; destroyed airframes are lost for good). The run is deterministic:
/// the same campaign file + rosters + catalog + maps rebuild the same trajectory, mission
/// for mission - the campaign's replay record. The runner mutates the campaign in place
/// (the campaign IS the carried state); replay re-resolves the file fresh.
/// </summary>
public static class CampaignRunner
{
    /// <summary>Tick length (s) - the sim's fixed timestep, as everywhere else.</summary>
    public const double Tick = 0.1;

    /// <summary>
    /// Default per-mission tick cap. 45 000 ticks = 75 simulated minutes - the longest
    /// canonical engagement's cap (<c>CanonicalEngagement.MaxTicks</c> at 45 000), so a
    /// campaign mission never runs longer than the validation harness's longest battle.
    /// </summary>
    public const int DefaultMaxTicksPerMission = 45_000;

    /// <summary>
    /// Run every mission of the campaign in order, capturing each battle's outcome into
    /// the campaign state as it goes. Deterministic: same inputs -> same per-mission
    /// results. A mission that hits the tick cap ends there (not a failure - the campaign
    /// continues; the cap is a runaway-battle guard, not a semantic).
    /// </summary>
    public static CampaignRunResult Run(Campaign campaign, int maxTicksPerMission = DefaultMaxTicksPerMission)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (maxTicksPerMission <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxTicksPerMission), "Tick cap must be positive.");

        var results = new List<CampaignMissionResult>(campaign.Missions.Count);
        foreach (var (m, i) in campaign.Missions.Select((m, i) => (m, i)))
        {
            var sim = m.Resolved.Build(campaign);
            var ticks = 0;
            while (ticks < maxTicksPerMission && !sim.BattleOver)
            {
                sim.Tick(Tick);
                ticks++;
            }

            campaign.Capture(sim);
            results.Add(new CampaignMissionResult
            {
                Index = i,
                Scenario = m.Scenario,
                Seed = m.Seed,
                TicksRun = ticks,
                BattleEnded = sim.BattleOver,
                Survivors = campaign.Squadrons
                    .Select(s => (s.Faction, s.Name, s.Aircraft.Count))
                    .ToArray(),
            });
        }

        return new CampaignRunResult { Campaign = campaign, Missions = results };
    }
}