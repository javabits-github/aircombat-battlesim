using AirCombat.Core.Air;
using AirCombat.Core.EW;

namespace AirCombat.Core.Sensors;

/// <summary>
/// Tactical data link. Each tick it builds every aircraft's full sensor picture
/// (<see cref="Aircraft.Contacts"/>): its own sensor contacts plus, for data-link
/// airframes, the shared picture of the whole faction (allied air sensors + allied
/// ground radars). This is the "networked warfare" effect: one plane's radar detection
/// becomes everyone's.
///
/// The link is not ideal (T3.2(e)): the faction picture a receiver merges is the one
/// from <see cref="DatalinkPhysics.Latency"/> seconds ago (the link's one-way latency -
/// a shared track's position is stale by that much), each shared contact's quality is
/// degraded by the range from the receiver to the target (the link's quality falloff -
/// a far track is a faint one), and enemy jamming near the receiver loads the link so
/// the whole shared picture arrives fainter (the degraded picture under jamming). The
/// engagement picture (who has a live long-range missile on whom) is shared without
/// delay: it is a coarse coordination signal, and a missile's flight time dwarfs the
/// link latency.
///
/// <para><b>Ordering is explicit (T3.4).</b> Every contact list this link produces - the
/// per-aircraft picture and the faction-shared picture - is sorted by <see cref="Contact.TargetId"/>
/// before it is handed to a consumer. The merge itself is an order-independent "best
/// quality" reduction (so the *contact per target* is the same regardless of merge order),
/// but the *order of the list* used to be whatever the backing <c>Dictionary</c> happened
/// to enumerate, which is an implementation detail, not a contract: consumers break ties
/// by list position (a pilot's "first head-on threat", a SAM's nearest-target tie), so
/// determinism must not rest on the dictionary's internal ordering. Sorting by target id
/// gives a total, stable, platform-independent order.</para>
/// </summary>
public sealed class DataLink
{
    private readonly BattleSimulation _sim;

    /// <summary>
    /// Per-faction ring buffer of the shared picture: one (time, picture) snapshot per
    /// tick. A receiver merges the oldest snapshot still buffered - the faction's picture
    /// as it was <see cref="DatalinkPhysics.Latency"/> seconds ago. Contacts are fresh
    /// objects every tick (the sensor systems rebuild them and never mutate an old
    /// one), so holding references to a past picture is safe: a buffered snapshot is
    /// frozen history.
    /// </summary>
    private readonly Queue<(double Time, List<Contact> Picture)> _blue = new();
    private readonly Queue<(double Time, List<Contact> Picture)> _red = new();

    /// <summary>The sim time of the previous update (to derive this tick's dt).</summary>
    private double _lastTime;

    /// <summary>
    /// Safety valve on the buffer length: the elapsed-time trim keeps only ~latency/dt
    /// entries in a real battle, but a caller that updates the link without advancing
    /// the sim clock would otherwise grow the buffer without bound.
    /// </summary>
    private const int MaxBuffered = 10_000;

    /// <summary>Create the data link for a battle.</summary>
    public DataLink(BattleSimulation sim) => _sim = sim;

    /// <summary>
    /// Rebuild every aircraft's full sensor picture (own contacts + faction-shared, the
    /// shared part delayed and degraded by the link) and its engagement picture (own +
    /// faction-shared engaged targets, for fire-control coordination).
    /// </summary>
    public void Update()
    {
        var time = _sim.Time;
        var dt = Math.Max(0.0, time - _lastTime);
        _lastTime = time;

        // Precompute each faction's shared picture once per tick instead of re-merging it
        // for every data-linked airframe: that turns the O(N^2*C) per-airframe ally scan
        // into O(N*C) (D3/D4 scale pass). The merge is an associative "best quality, first
        // wins ties" reduction, and the contact key order (own, then allied, then ground)
        // is preserved, so each airframe's resulting Contacts list is identical to the
        // old inline merge - same contacts, same order, same determinism.
        var blueShared = BuildFactionPicture(Faction.Blue);
        var redShared = BuildFactionPicture(Faction.Red);

        // Push this tick's picture into the link and trim what has aged past the latency:
        // what remains is the transmitted history, oldest first.
        Enqueue(_blue, time, dt, blueShared);
        Enqueue(_red, time, dt, redShared);

        // Rebuild the engagement picture from the live missile list (robust against
        // launch/resolve drift): a target is "engaged" by an airframe while that airframe
        // has a live long-range (radar-guided, air-launched) missile on it. Ground-launched
        // SAMs and short-range IR shots don't count - the coordination is between airframes.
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
                // The picture as it was when the link's oldest buffered snapshot was
                // taken - Latency seconds ago (the one-way latency). Cold start: while
                // the battle is younger than the latency, the oldest snapshot is the
                // freshest available, so the delay ramps up over the first second.
                var shared = (a.Faction == Faction.Blue ? _blue : _red).Peek().Picture;
                // Enemy jamming near the receiver loads the link (T3.2(e)): every shared
                // contact it delivers arrives fainter by the same factor (the jamming is
                // local to the receiver - two receivers at different positions get
                // different factors).
                var jamFactor = JammingFactor(a);
                foreach (var c in shared)
                {
                    var own = merged.GetValueOrDefault(c.TargetId);
                    // A live own fix always beats a relayed one for the same target: the
                    // link only adds staleness and degradation, so a relay of a track the
                    // receiver already holds live is strictly worse than the live fix
                    // (in particular, the faction picture contains the receiver's own
                    // contacts - relayed to themselves, delayed and degraded - and a
                    // momentary quality dip must not let the stale self-copy win the
                    // merge). A *coasted* own track (the receiver has lost sight of the
                    // target) is different: it is a pure prediction, and a fresher shared
                    // fix on the same target (a wingman that still sees it) still wins
                    // the quality comparison, as before.
                    if (own != null && !own.IsCoasted) continue;
                    merged[c.TargetId] = Better(own, Degrade(a, c, jamFactor));
                }
            }

            // Sort by target id: an explicit, total order (T3.4). The merge above is
            // order-independent (best quality per target), so this does not change *which*
            // contact each target has - only the list order consumers see, which used to
            // rest on Dictionary enumeration.
            a.Contacts = merged.Values.OrderBy(c => c.TargetId).ToList();

            // The faction-wide engagement picture (or just our own shots if we have no
            // data link): this is what the pilot's fire-control gate reads to avoid piling
            // redundant long-range missiles onto a target that is already engaged.
            a.AlliedEngagedTargets = a.Model.HasDataLink
                ? (a.Faction == Faction.Blue ? blueEngaged : redEngaged)
                : a.EngagedTargets;
        }
    }

    /// <summary>
    /// Push a picture snapshot and trim the buffer to what the link still transmits:
    /// entries no older than <see cref="DatalinkPhysics.Latency"/> (the oldest kept
    /// entry is the one the latency points at), capped at <see cref="MaxBuffered"/>.
    /// </summary>
    private static void Enqueue(Queue<(double Time, List<Contact> Picture)> q, double time, double dt, List<Contact> picture)
    {
        q.Enqueue((time, picture));
        while (q.Count > 1 && (time - q.Peek().Time > DatalinkPhysics.Latency || q.Count > MaxBuffered))
            q.Dequeue();
    }

    /// <summary>
    /// A shared contact as the receiver's link delivers it (T3.2(e)): the sharer's track
    /// from the delayed snapshot, with its quality degraded by the range from the
    /// receiver to the target (the further the target, the fainter the shared track) and
    /// by <paramref name="jamFactor"/> (the enemy jamming loading the receiver's link).
    /// A new object: the buffered snapshot is shared read-only by every receiver of the
    /// faction, so the degradation must not mutate it.
    /// </summary>
    private static Contact Degrade(Aircraft a, Contact c, double jamFactor)
    {
        var range = (a.Pos - c.EstimatedPosition).Length;
        return new Contact
        {
            TargetId = c.TargetId,
            EstimatedPosition = c.EstimatedPosition,
            Range = c.Range,
            Quality = c.Quality * DatalinkPhysics.QualityFactor(range) * jamFactor,
            Source = c.Source,
            IsCoasted = c.IsCoasted,
            EstimatedVelocity = c.EstimatedVelocity,
            Identification = c.Identification, // I3: the identification rides the link too
        };
    }

    /// <summary>
    /// How hard enemy jamming loads this receiver's data link (T3.2(e)): the sum of the
    /// loads of every enemy jammer transmitting inside its own envelope, mapped to a
    /// quality factor. The read mirrors the sensor model exactly (X12: the previous
    /// tick's <c>ew.Jamming</c> - two ticks behind the pilot's scheduling decision, the
    /// same lag the radar uses), so the link and the radar degrade in lockstep. The
    /// loads are power ratios, so the jammers' contributions add incoherently (power
    /// adds; the factor falls with the square root of the total). No jammer in the
    /// picture => factor 1.0 (no degradation).
    /// </summary>
    private double JammingFactor(Aircraft a)
    {
        var load = 0.0;
        foreach (var e in _sim.Aircraft)
        {
            if (!e.Alive || e.Faction == a.Faction) continue;
            var dist = a.DistanceTo(e);
            if (dist >= e.Model.JammerRange) continue;
            var ew = _sim.GetEwSuite(e.Id);
            if (ew == null || !ew.Jamming) continue;
            load += JammingPhysics.Load(dist, e.Model.JammerPower, JammingPhysics.AirSensitivity);
        }
        return JammingPhysics.QualityFactor(load);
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

        // Sorted by target id: the shared picture is consumed in list order (the merge
        // into a receiver's picture, and the receiver's own tie-breaks), so its order is
        // part of the determinism contract, not a Dictionary implementation detail (T3.4).
        return dict.Values.OrderBy(c => c.TargetId).ToList();
    }

    private static Contact Better(Contact? existing, Contact candidate) =>
        existing == null || candidate.Quality > existing.Quality ? candidate : existing;
}
