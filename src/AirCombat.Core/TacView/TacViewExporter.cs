using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AirCombat.Core.Air;
using AirCombat.Core.Entities;
using AirCombat.Core.Geo;
using AirCombat.Core.Ground;
using AirCombat.Core.Weapons;

namespace AirCombat.Core.TacView;

/// <summary>
/// Exports a battle to the TacView <b>ACMI</b> format (<c>text/acmi/tacview</c>, v2.2) so it
/// can be replayed in the free TacView 3D viewer.
///
/// <para><b>Observer, not participant.</b> The exporter only <i>reads</i>
/// <see cref="BattleSimulation"/> state and writes records to a <see cref="TextWriter"/>.
/// It never mutates the sim and never touches the sim's RNG, so it cannot affect
/// determinism. Call <see cref="Update"/> once per tick (after <c>BattleSimulation.Tick</c>)
/// and <see cref="Close"/> at the end.</para>
///
/// <para><b>Format mapping.</b> The TODO's conceptual records map onto ACMI constructs:
/// <c>frame</c> -> a <c>#time</c> marker; <c>aircraft</c>/<c>missile</c>/<c>ground</c>/
/// <c>ship</c> -> object records (hex id + <c>T</c> + <c>Type</c> + properties; aircraft
/// carry <c>Name</c> = airframe + <c>CallSign</c> = radio callsign, so both show in
/// TacView's object list);
/// <c>event</c> -> <c>0,Event=...</c>; a dead projectile -> a <c>-&lt;id&gt;</c> removal line;
/// <c>weather</c> -> a <c>Message</c> event; <c>map</c> -> <c>0,Theater=...</c>. ACMI is the
/// only format TacView reads for replay, so this is what actually opens in the viewer.</para>
///
/// <para><b>Conventions.</b> ACMI angles are in <b>degrees</b> (the sim uses radians) -
/// converted here. The sign conventions match the sim exactly (roll + = right wing down,
/// pitch + = nose up, yaw + = clockwise from true north), so only the unit changes.
/// Reported velocity is the sim's air-relative <c>IEntity.Velocity</c>; Tacview derives
/// ground-relative speed from the position samples, so we export attitude and let it
/// compute speed (see TODO L19).</para>
///
/// <para><b>Angle unwrapping.</b> The sim wraps all angles to (-180°, 180°], so a raw
/// export would jump 360° whenever an object crosses true north (yaw) or inverts (roll).
/// Tacview interpolates between samples, so it would animate each wrap as a full spin -
/// the source of the "wobble and sudden movement" in an un-unwrapped replay. The exporter
/// therefore keeps, per object, both the last <i>raw</i> and last <i>unwrapped</i> angle:
/// each new raw sample is compared to the last <i>raw</i> sample (both in (-180°, 180°]),
/// the step is folded into (-180°, 180°] (a real per-tick turn is far below 180°, so any
/// larger step is a wrap), and the folded step is added to the accumulated unwrapped value.
/// Comparing raw-to-raw (not raw-to-unwrapped) keeps the step on a single scale, so the
/// accumulation stays correct once it grows past 360°. This is observer-side state only;
/// it never touches the sim, so determinism is preserved.</para>
/// </summary>
public sealed class TacViewExporter : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly BattleSimulation _sim;
    private readonly TextWriter _writer;
    private readonly bool _ownsWriter;
    private readonly GeoTransform _geo;
    private readonly DateTime _referenceTime;

    // id -> kind of each object alive last frame. The kind is needed to pick the right
    // end-of-life handling (LeftArea + removal line for projectiles, Destroyed for
    // platforms - see Update).
    private Dictionary<int, EntityKind> _lastAlive = new();
    // id -> last exported attitude, for angle unwrapping (see WriteEntity). Holds both the
    // raw (wrapped to (-180°, 180°]) and the unwrapped (continuous) degrees for each axis.
    // The sim wraps angles, so an object crossing north (yaw) or inverting (roll) flips
    // sign by 360°; the unwrap keeps the exported series continuous so Tacview
    // interpolates smoothly instead of spinning a full turn.
    private Dictionary<int, (double UnwrappedRoll, double UnwrappedPitch, double UnwrappedYaw,
                              double RawRoll, double RawPitch, double RawYaw)> _lastAngles = new();
    private int _lastEventIndex;
    private bool _weatherWritten;
    private bool _closed;

    /// <summary>
    /// Creates an exporter and immediately writes the ACMI file header.
    /// </summary>
    /// <param name="sim">The battle to export (read-only).</param>
    /// <param name="writer">Where to write the ACMI text.</param>
    /// <param name="ownsWriter">If true, <see cref="Close"/> disposes the writer.</param>
    /// <param name="referenceTime">
    /// Base time for the recording. Fixed by default so the same seed yields a
    /// byte-identical file (determinism); pass a real time to anchor the replay.
    /// </param>
    public TacViewExporter(BattleSimulation sim, TextWriter writer, bool ownsWriter = false, DateTime? referenceTime = null)
    {
        _sim = sim ?? throw new ArgumentNullException(nameof(sim));
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _ownsWriter = ownsWriter;
        _geo = sim.Area.Geo;
        _referenceTime = (referenceTime ?? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).ToUniversalTime();
        WriteHeader();
    }

    private void WriteHeader()
    {
        var t = _referenceTime.ToString("yyyy-MM-ddTHH:mm:ss", Inv) + "Z";
        _writer.WriteLine("FileType=text/acmi/tacview");
        _writer.WriteLine("FileVersion=2.2");
        _writer.WriteLine($"0,ReferenceTime={t}");
        _writer.WriteLine($"0,RecordingTime={t}");
        _writer.WriteLine("0,Title=AirCombat battle");
        _writer.WriteLine("0,DataSource=AirCombat");
        _writer.WriteLine($"0,Theater={Escape(_sim.Area.Name)}");
    }

    /// <summary>
    /// Writes one frame: a <c>#time</c> marker, a position record for every live entity
    /// (plus the final position of anything that just died), an end-of-life event for each
    /// object that died this frame, and any new sim events as <c>Message</c> events.
    ///
    /// <para>The end-of-life handling is chosen by object kind. Projectiles (missiles, bullets)
    /// get a <c>LeftArea</c> event <i>plus</i> a <c>-&lt;id&gt;</c> removal line: the event
    /// shows in the event log, and the line is the ACMI construct that actually makes Tacview
    /// drop the object from the 3D view (the event alone leaves it frozen where it expired -
    /// a <c>Destroyed</c> missile would hang there as a "wreck", which Tacview has no model
    /// for). Platforms (aircraft, ground, ships) get <c>Destroyed</c>, which Tacview shows as
    /// a wreck - the right visual for a killed or crashed platform.</para>
    /// </summary>
    public void Update()
    {
        if (_closed) return;

        _writer.WriteLine($"#{_sim.Time.ToString("F3", Inv)}");

        // Materialize once: AllEntities is a lazy iterator over the sim's mutable lists.
        var entities = _sim.AllEntities.ToList();

        var aliveNow = new Dictionary<int, EntityKind>(entities.Count);
        foreach (var e in entities)
            if (e.Alive) aliveNow[e.Id] = e.Kind;

        // Position records: every live entity, plus the final position of anything that
        // was alive last frame but is now dead (so Tacview sees where it ended).
        foreach (var e in entities)
        {
            if (!e.Alive && !_lastAlive.ContainsKey(e.Id)) continue;
            WriteEntity(e);
        }

        // End-of-life handling for objects that died this frame (alive last frame, gone now).
        // Projectiles (missiles, bullets): a LeftArea event (shown in the event log) plus a
        // `-<id>` removal line - the line is the ACMI construct that actually makes Tacview
        // drop the object from the 3D view; the event alone leaves it frozen where it ended.
        // Platforms (aircraft, ground, ships): a Destroyed event, which Tacview renders as
        // a wreck - the right visual for a killed or crashed platform.
        foreach (var (id, kind) in _lastAlive)
            if (!aliveNow.ContainsKey(id))
            {
                var hex = ToHex(id);
                if (kind is EntityKind.Missile or EntityKind.Bullet)
                {
                    _writer.WriteLine($"0,Event=LeftArea|{hex}|");
                    _writer.WriteLine($"-{hex}");
                }
                else
                    _writer.WriteLine($"0,Event=Destroyed|{hex}|");
            }

        // New sim events as Message events.
        for (var i = _lastEventIndex; i < _sim.Events.Count; i++)
            _writer.WriteLine($"0,Event=Message|{Escape(_sim.Events[i].Message)}");
        _lastEventIndex = _sim.Events.Count;

        // Weather, once, in the first frame.
        if (!_weatherWritten)
        {
            _writer.WriteLine($"0,Event=Message|Weather: {Escape(_sim.Weather.Summary)}");
            _weatherWritten = true;
        }

        // Drop the angle-unwrap state for objects that died this frame (their final sample
        // is already written; ids are never reused, so the entries would just accumulate).
        foreach (var id in _lastAlive.Keys)
            if (!aliveNow.ContainsKey(id))
                _lastAngles.Remove(id);

        _lastAlive = aliveNow;
    }

    /// <summary>Writes a final frame, flushes, and (if owned) disposes the writer.</summary>
    public void Close()
    {
        if (_closed) return;
        Update();          // write the final frame while still open...
        _closed = true;    // ...then seal so any later Update() is a no-op.
        _writer.Flush();
        if (_ownsWriter) _writer.Dispose();
    }

    /// <summary>Close the export (writes the final frame, flushes, and disposes the writer if owned).</summary>
    public void Dispose() => Close();

    // --- record writers ---------------------------------------------------------

    private void WriteEntity(IEntity e)
    {
        var (lat, lon, alt) = e.ToGeo(_geo);

        // Unwrap the attitude so the exported series is continuous (see the _lastAngles
        // field). The sim wraps angles to (-180°, 180°], so a raw export would jump 360°
        // whenever an object crosses north or inverts, and Tacview would animate that as a
        // full spin. The unwrap compares the new raw angle to the last raw angle (both in
        // (-180°, 180°]) and folds any >180° step back, then adds it to the accumulated
        // unwrapped value - comparing raw-to-raw (not raw-to-unwrapped) keeps the step on
        // a single scale so the accumulation stays correct past 360°.
        double rawRoll = Deg(e.Roll), rawPitch = Deg(e.Pitch), rawYaw = Deg(e.Yaw);
        double roll, pitch, yaw;
        if (_lastAngles.TryGetValue(e.Id, out var last))
        {
            roll = Unwrap(last.RawRoll, last.UnwrappedRoll, rawRoll);
            pitch = Unwrap(last.RawPitch, last.UnwrappedPitch, rawPitch);
            yaw = Unwrap(last.RawYaw, last.UnwrappedYaw, rawYaw);
        }
        else
        {
            roll = rawRoll;
            pitch = rawPitch;
            yaw = rawYaw;
        }
        _lastAngles[e.Id] = (roll, pitch, yaw, rawRoll, rawPitch, rawYaw);

        var sb = new StringBuilder(160);
        sb.Append(ToHex(e.Id)).Append(',');
        AppendT(sb, lat, lon, alt, roll, pitch, yaw);

        var color = e.Faction == Faction.Blue ? "Blue" : "Red";
        var coalition = e.Faction == Faction.Blue ? "Allies" : "Enemies";

        switch (e.Kind)
        {
            case EntityKind.Aircraft:
            {
                var a = (Aircraft)e;
                sb.Append(",Type=Air+FixedWing");
                sb.Append(",Name=").Append(Escape(a.Name));
                sb.Append(",CallSign=").Append(Escape(a.Callsign));
                sb.Append(",Color=").Append(color);
                sb.Append(",Coalition=").Append(coalition);
                sb.Append(",Throttle=").Append(a.Throttle.ToString("F2", Inv));
                sb.Append(",Afterburner=").Append(a.Afterburner ? "1" : "0");
                sb.Append(",LandingGear=0");
                sb.Append(",AirBrakes=0");
                sb.Append(",Fuel=").Append(a.Fuel.ToString("F1", Inv));
                sb.Append(",AOA=").Append(Deg(a.AngleOfAttack).ToString("F1", Inv));
                sb.Append(",RadarMode=").Append((int)a.RadarState);
                sb.Append(",IAS=").Append(a.Airspeed.ToString("F1", Inv));
                break;
            }
            case EntityKind.Missile:
            {
                var m = (Missile)e;
                sb.Append(",Type=Medium+Weapon+Missile");
                sb.Append(",Name=").Append(Escape(m.Name));
                sb.Append(",Color=").Append(color);
                sb.Append(",Coalition=").Append(coalition);
                sb.Append(",Parent=").Append(ToHex(m.LauncherId));
                sb.Append(",Fuel=").Append(m.Fuel.ToString("F2", Inv));
                sb.Append(",RadarMode=").Append((int)m.RadarState);
                break;
            }
            case EntityKind.GroundStation:
            case EntityKind.GroundVehicle:
            {
                var g = (GroundUnit)e;
                sb.Append(",Type=").Append(GroundType(g));
                sb.Append(",Name=").Append(Escape(g.Name));
                sb.Append(",Color=").Append(color);
                sb.Append(",Coalition=").Append(coalition);
                sb.Append(",RadarMode=").Append((int)g.RadarState);
                if (g.MaxSpeed > 0)
                    sb.Append(",Fuel=").Append(g.Fuel.ToString("F1", Inv));
                break;
            }
            case EntityKind.Ship:
            {
                var s = (Ship)e;
                sb.Append(",Type=Heavy+Sea+Watercraft");
                sb.Append(",Name=").Append(Escape(s.Name));
                sb.Append(",Color=").Append(color);
                sb.Append(",Coalition=").Append(coalition);
                sb.Append(",Fuel=").Append(s.Fuel.ToString("F1", Inv));
                break;
            }
            case EntityKind.Bullet:
            {
                var b = (Bullet)e;
                sb.Append(",Type=Light+Weapon+Projectile");
                sb.Append(",Name=").Append(Escape(b.Name));
                sb.Append(",Color=").Append(color);
                sb.Append(",Coalition=").Append(coalition);
                break;
            }
        }

        _writer.WriteLine(sb.ToString());
    }

    /// <summary>
    /// Appends the <c>T</c> property: <c>Longitude|Latitude|Altitude|Roll|Pitch|Yaw</c>
    /// (degrees). Longitude comes first, per the ACMI spec. The angles are the (already
    /// unwrapped) values from <see cref="WriteEntity"/>, so the exported series is
    /// continuous across 360° wraps.
    /// </summary>
    private static void AppendT(StringBuilder sb, double lat, double lon, double alt, double roll, double pitch, double yaw)
    {
        sb.Append("T=")
          .Append(lon.ToString("F6", Inv)).Append('|')
          .Append(lat.ToString("F6", Inv)).Append('|')
          .Append(alt.ToString("F1", Inv)).Append('|')
          .Append(roll.ToString("F2", Inv)).Append('|')
          .Append(pitch.ToString("F2", Inv)).Append('|')
          .Append(yaw.ToString("F2", Inv));
    }

    private static string GroundType(GroundUnit g) => g switch
    {
        GroundRadar => "Ground+Sensor",
        SamSite => "Ground+AntiAircraft",
        _ => g.Kind == EntityKind.GroundVehicle ? "Ground+Vehicle" : "Ground+Static",
    };

    // --- helpers ----------------------------------------------------------------

    private static double Deg(double rad) => rad * 180.0 / Math.PI;

    /// <summary>
    /// Unwraps <paramref name="newRaw"/> (degrees, in (-180°, 180°]) against the last raw
    /// and unwrapped values so the exported series is continuous. The sim wraps angles to
    /// (-180°, 180°], so an object crossing north (yaw) or inverting (roll) flips sign by
    /// 360° between consecutive samples. Tacview interpolates between samples, so a wrapped
    /// angle would animate as a full spin. The step between consecutive raw angles is folded
    /// into (-180°, 180°] - every real per-tick turn in the sim is far below 180° (the
    /// fastest is ~126°), so any larger step is a wrap - then added to the accumulated
    /// unwrapped value.
    /// </summary>
    private static double Unwrap(double lastRaw, double lastUnwrapped, double newRaw)
    {
        var delta = newRaw - lastRaw;
        if (delta > 180.0) delta -= 360.0;
        else if (delta < -180.0) delta += 360.0;
        return lastUnwrapped + delta;
    }

    private static string ToHex(int id) => id.ToString("X", Inv);

    /// <summary>Escapes <c>,</c> and <c>|</c> (ACMI delimiters) in a text value.</summary>
    private static string Escape(string? s)
    {
        if (s is null) return "";
        if (s.Length == 0 || s.IndexOfAny(new[] { ',', '|' }) < 0) return s;
        var sb = new StringBuilder(s.Length + 4);
        foreach (var c in s)
        {
            if (c == ',' || c == '|') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }
}
