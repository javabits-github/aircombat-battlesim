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

    public DataLink(BattleSimulation sim) => _sim = sim;

    public void Update()
    {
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
                // Allied air sensors.
                foreach (var ally in _sim.Aircraft)
                {
                    if (!ally.Alive || ally.Faction != a.Faction) continue;
                    foreach (var c in ally.OwnContacts)
                        merged[c.TargetId] = Better(merged.GetValueOrDefault(c.TargetId), c);
                }

                // Allied ground radars (the faction's long-range eye).
                foreach (var c in _sim.GroundPicture(a.Faction))
                    merged[c.TargetId] = Better(merged.GetValueOrDefault(c.TargetId), c);
            }

            a.Contacts = merged.Values.ToList();
        }
    }

    private static Contact Better(Contact? existing, Contact candidate) =>
        existing == null || candidate.Quality > existing.Quality ? candidate : existing;
}
