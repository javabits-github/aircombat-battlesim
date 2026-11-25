using AirCombat.Core.Air;

namespace AirCombat.Core.Sensors;

/// <summary>
/// Tactical data link. Each tick it builds every aircraft's full sensor picture
/// (<see cref="Aircraft.Contacts"/>): its own sensor contacts plus, for data-link
/// airframes, the shared picture of the whole faction (allied air sensors + allied
/// ground radars). This is the "networked warfare" effect: one plane's radar detection
/// becomes everyone's.
/// </summary>
public sealed class DataLink
{
    private readonly BattleSimulation _sim;

    /// <summary>Create the data link for a battle.</summary>
    public DataLink(BattleSimulation sim) => _sim = sim;

    /// <summary>
    /// Rebuild every aircraft's full sensor picture (own contacts + faction-shared) and its
    /// engagement picture (own + faction-shared engaged targets, for fire-control
    /// coordination).
    /// </summary>
    public void Update()
    {
        // Precompute each faction's shared picture once per tick instead of re-merging it
        // for every data-linked airframe: that turns the O(N²·C) per-airframe ally scan
        // into O(N·C) (D3/D4 scale pass). The merge is an associative "best quality, first
        // wins ties" reduction, and the contact key order (own, then allied, then ground)
        // is preserved, so each airframe's resulting Contacts list is identical to the
        // old inline merge — same contacts, same order, same determinism.
        var blueShared = BuildFactionPicture(Faction.Blue);
        var redShared = BuildFactionPicture(Faction.Red);

        // Rebuild the engagement picture from the live missile list (robust against
        // launch/resolve drift): a target is "engaged" by an airframe while that airframe
        // has a live long-range (radar-guided, air-launched) missile on it. Ground-launched
        // SAMs and short-range IR shots don't count — the coordination is between airframes.
        // Keyed on OriginalTargetId (fixed at launch; a missile never retargets a different
        // airframe), so the picture is stable for the missile's whole flight.
        var engagedByLauncher = new Dictionary<int, HashSet<int>>();
        foreach (var m in _sim.Missiles)
        {
            if (!m.Alive || !m.Type.IsRadarGuided || m.LauncherIsGround || !m.OriginalTargetId.HasValue)
                continue;
            if (!engagedByLauncher.TryGetValue(m.LauncherId, out var set))
                engagedByLauncher[m.LauncherId] = set = new HashSet<int>();
            set.Add(m.OriginalTargetId.Value);
        }

        // Each airframe's own engaged set (a fresh set, so nothing aliases a shared one)
        // plus the per-faction union the data link shares with its data-linked airframes.
        var blueEngaged = new HashSet<int>();
        var redEngaged = new HashSet<int>();
        foreach (var a in _sim.Aircraft)
        {
            var own = new HashSet<int>();
            if (a.Alive && engagedByLauncher.TryGetValue(a.Id, out var launched))
                own.UnionWith(launched);
            a.EngagedTargets = own;
            if (a.Alive)
            {
                var union = a.Faction == Faction.Blue ? blueEngaged : redEngaged;
                union.UnionWith(own);
            }
        }

        foreach (var a in _sim.Aircraft)
        {
            if (!a.Alive)
            {
                a.Contacts.Clear();
                a.AlliedEngagedTargets = a.EngagedTargets; // empty; a dead airframe engages nothing
                continue;
            }

            var merged = new Dictionary<int, Contact>();
            foreach (var c in a.OwnContacts)
                merged[c.TargetId] = Better(merged.GetValueOrDefault(c.TargetId), c);

            if (a.Model.HasDataLink)
            {
                var shared = a.Faction == Faction.Blue ? blueShared : redShared;
                foreach (var c in shared)
                    merged[c.TargetId] = Better(merged.GetValueOrDefault(c.TargetId), c);
            }

            a.Contacts = merged.Values.ToList();

            // The faction-wide engagement picture (or just our own shots if we have no
            // data link): this is what the pilot's fire-control gate reads to avoid piling
            // redundant long-range missiles onto a target that is already engaged.
            a.AlliedEngagedTargets = a.Model.HasDataLink
                ? (a.Faction == Faction.Blue ? blueEngaged : redEngaged)
                : a.EngagedTargets;
        }
    }

    /// <summary>
    /// A faction's combined shared picture: every allied airframe's own sensor contacts
    /// plus the faction's ground-radar picture, best contact per target. Built once per
    /// tick and reused by all of the faction's data-linked airframes.
    /// </summary>
    private List<Contact> BuildFactionPicture(Faction faction)
    {
        var dict = new Dictionary<int, Contact>();
        foreach (var ally in _sim.Aircraft)
        {
            if (!ally.Alive || ally.Faction != faction) continue;
            foreach (var c in ally.OwnContacts)
                dict[c.TargetId] = Better(dict.GetValueOrDefault(c.TargetId), c);
        }

        // Allied ground radars (the faction's long-range eye).
        foreach (var c in _sim.GroundPicture(faction))
            dict[c.TargetId] = Better(dict.GetValueOrDefault(c.TargetId), c);

        return dict.Values.ToList();
    }

    private static Contact Better(Contact? existing, Contact candidate) =>
        existing == null || candidate.Quality > existing.Quality ? candidate : existing;
}
