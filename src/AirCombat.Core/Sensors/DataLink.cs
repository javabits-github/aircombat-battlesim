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

    /// <summary>Rebuild every aircraft's full sensor picture (own contacts + faction-shared).</summary>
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

        foreach (var a in _sim.Aircraft)
        {
            if (!a.Alive)
            {
                a.Contacts.Clear();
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
