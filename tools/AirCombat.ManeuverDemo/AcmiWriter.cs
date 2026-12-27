using System.Globalization;
using System.Text;
using AirCombat.Core.AI;
using AirCombat.Core.Geo;
using AirCombat.Core.Vectors;

namespace AirCombat.ManeuverDemo;

/// <summary>
/// The TacView ACMI export of the gallery: a self-contained writer mirroring
/// <c>TacViewExporter</c>'s conventions (the v2.2 header, the <c>#time</c> frames, the
/// <c>T=</c> field order lon|lat|alt|roll|pitch|yaw in degrees, the angle unwrapping that
/// keeps a barrel-roll tumble continuous instead of animating a 360° spin, the hex ids,
/// the ACMI delimiter escaping). The demo tool owns its own writer because the sim's
/// exporter is bound to a <c>BattleSimulation</c> (it reads <c>AllEntities</c>/<c>Time</c>/
/// <c>Area</c>) - the pure harness has no sim to export from.
///
/// <para>The export is one continuous jet track (id 1: position and heading carry across
/// the whole gallery; only the entry speed/attitude reset at each segment boundary - the
/// ground track has no teleports). Each segment's reference bandit is its own object
/// (placed at the segment's designed geometry, removed when the segment ends), so Tacview
/// shows the geometry every law flew against. Segment boundaries are <c>Message</c> events
/// (the kind, the entry, the exit reason), so the event log narrates the gallery.</para>
/// </summary>
internal sealed class AcmiWriter : IDisposable
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly StreamWriter _writer;
    private readonly GeoTransform _geo;
    private readonly Dictionary<int, (double UnwrappedRoll, double UnwrappedPitch, double UnwrappedYaw,
                                     double RawRoll, double RawPitch, double RawYaw)> _lastAngles = new();
    private int _nextBanditId = 100;
    private bool _closed;
    private bool _preamblePending = true;

    /// <summary>The gallery's opening narration - written inside the first frame (Tacview
    /// refuses an event line before the first time frame: "Cannot inject event before the
    /// first time frame"), so the constructor must not emit it.</summary>
    private const string Preamble =
        "Pure BFM harness: BfmController.Commands -> FlightModel.Step, no AI/sensors/weapons. " +
        "One continuous jet track; each segment resets entry speed/attitude and places its own reference bandit.";

    /// <summary>
    /// Open <paramref name="path"/> and write the header. <paramref name="originLat"/> /
    /// <paramref name="originLon"/> anchor the equirectangular projection (the demo flies
    /// over open water - any origin works; the Aegean's the default's).
    /// </summary>
    public AcmiWriter(string path, double originLat, double originLon, string title)
    {
        _geo = new GeoTransform(originLat, originLon);
        _writer = new StreamWriter(path) { NewLine = "\n" };

        var t = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss", Inv) + "Z";
        _writer.WriteLine("FileType=text/acmi/tacview");
        _writer.WriteLine("FileVersion=2.2");
        _writer.WriteLine($"0,ReferenceTime={t}");
        _writer.WriteLine($"0,RecordingTime={t}");
        _writer.WriteLine($"0,Title={Escape(title)}");
        _writer.WriteLine("0,DataSource=AirCombat");
        _writer.WriteLine("0,Theater=Maneuver Demo");
        // No events here: they must ride inside a frame (see Preamble).
    }

    /// <summary>
    /// Write one maneuver's segment: the opening event, the per-tick frames (the jet plus
    /// the segment's reference bandit), the closing event, and the bandit's removal line.
    /// <paramref name="timeOffset"/> is the gallery-continuous time the segment starts at;
    /// <paramref name="refEntryPos"/> / <paramref name="refVel"/> place the bandit (a
    /// fixed-velocity proxy: it translates at its entry velocity for the whole segment).
    ///
    /// <para>Every event and the removal line ride <i>inside</i> frames - the opening
    /// (and the gallery preamble, once) right after the first frame's marker, the closing
    /// one and the removal after the last frame's records - because Tacview refuses an
    /// event line that precedes the first time frame and this mirrors how the sim's
    /// exporter (and DCS) keep every line in a frame.</para>
    /// </summary>
    public void WriteSegment(
        ManeuverResult r, double timeOffset, Vec3 refEntryPos, Vec3 refVel,
        int index, int total, string airframeName)
    {
        if (_closed) return;

        var kindName = ManeuverCatalog.Name(r.Kind);
        var side = r.Entry.Side != 0 ? $", side {r.Entry.Side:+0;-0;0}" : "";
        var entryMsg = $"{index}/{total} {kindName} ({PurposeLabel(r.Kind)}): entry {r.EntrySpeed.ToString("F0", Inv)} m/s, ref {ManeuverCatalog.DescribeReference(r.Entry)}{side}";
        var entryEvent = $"0,Event=Message|{Escape(entryMsg)}";
        var exitMsg = $"{kindName} exit: {r.ExitReason} at t={(timeOffset + r.Duration).ToString("F1", Inv)} s, duration {r.Duration.ToString("F1", Inv)} s";
        var exitEvent = $"0,Event=Message|{Escape(exitMsg)}";

        var banditId = _nextBanditId++;
        var banditHex = ToHex(banditId);
        var banditYaw = refVel.Length > 1e-6 ? Vec3.HeadingOf(refVel) : 0.0;

        for (var i = 0; i < r.Samples.Count; i++)
        {
            var smp = r.Samples[i];
            var t = timeOffset + smp.Time;
            _writer.WriteLine($"#{t.ToString("F3", Inv)}");

            // The narration flushes inside the segment's first frame - the preamble once
            // (gallery-open), then this segment's opening - never before the file's first
            // time frame, and never per tick.
            if (i == 0)
            {
                if (_preamblePending)
                {
                    _writer.WriteLine($"0,Event=Message|{Escape(Preamble)}");
                    _preamblePending = false;
                }
                _writer.WriteLine(entryEvent);
            }

            // The jet (id 1): the sample carries the post-step readings; the commands
            // carry the throttle/afterburner the law committed for the tick.
            var roll = Deg(MathUtil.WrapAngle(smp.Bank + smp.RollAttitude));
            var pitch = Deg(Math.Atan2(smp.ClimbRate, Math.Max(1.0, smp.Speed)));
            WriteJet(1, t, smp, roll, pitch, Deg(smp.Heading), airframeName);

            // The segment's reference bandit: a fixed-velocity proxy at its entry pose.
            var refPos = refEntryPos + refVel * smp.Time;
            WriteBandit(banditId, refPos, banditYaw);

            // The closing event and the removal ride the segment's last frame (the
            // exporter's pattern: an object's final record, its end event, its `-id`).
            if (i == r.Samples.Count - 1)
            {
                _writer.WriteLine(exitEvent);
                _writer.WriteLine($"-{banditHex}");
            }
        }
    }

    /// <summary>
    /// Write the gallery's inter-maneuver gap: the straight-and-level frames between two
    /// segments. The jet alone rides them (no reference bandit - the gap flies no law against
    /// no reference, and the segment's bandit was already removed at its last frame), so the
    /// ground track shows a clean separation between maneuvers. <paramref name="timeOffset"/>
    /// is the gallery-continuous time the gap starts at; each sample's own <c>Time</c> is
    /// gap-relative. The frames continue the jet's track (id 1) and its unwrapped attitude
    /// series, so the roll/pitch stay continuous across the boundary.
    /// </summary>
    public void WriteCruise(
        IReadOnlyList<FlightSample> samples, double timeOffset, string airframeName)
    {
        if (_closed) return;

        foreach (var smp in samples)
        {
            var t = timeOffset + smp.Time;
            _writer.WriteLine($"#{t.ToString("F3", Inv)}");

            var roll = Deg(MathUtil.WrapAngle(smp.Bank + smp.RollAttitude));
            var pitch = Deg(Math.Atan2(smp.ClimbRate, Math.Max(1.0, smp.Speed)));
            WriteJet(1, t, smp, roll, pitch, Deg(smp.Heading), airframeName);
        }
    }

    /// <summary>Close the export (flush and dispose the writer).</summary>
    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _writer.Flush();
        _writer.Dispose();
    }

    // --- record writers ----------------------------------------------------------------

    private void WriteJet(int id, double t, FlightSample smp, double roll, double pitch, double yaw, string airframeName)
    {
        var (lat, lon, alt) = _geo.ToGeo(smp.Pos);
        (roll, pitch, yaw) = UnwrapAngles(id, roll, pitch, yaw);

        var sb = new StringBuilder(200);
        sb.Append(ToHex(id)).Append(',');
        AppendT(sb, lat, lon, alt, roll, pitch, yaw);
        sb.Append(",Type=Air+FixedWing");
        sb.Append(",Name=").Append(Escape(airframeName));
        sb.Append(",CallSign=Demo");
        sb.Append(",Color=Blue");
        sb.Append(",Coalition=Allies");
        sb.Append(",Throttle=").Append(smp.Commands.Throttle.ToString("F2", Inv));
        sb.Append(",Afterburner=").Append(smp.Commands.Afterburner ? "1" : "0");
        sb.Append(",LandingGear=0");
        sb.Append(",AirBrakes=0");
        sb.Append(",Fuel=").Append(smp.Fuel.ToString("F1", Inv));
        sb.Append(",AOA=").Append(Deg(smp.AngleOfAttack).ToString("F1", Inv));
        sb.Append(",RadarMode=0");
        sb.Append(",IAS=").Append(smp.Speed.ToString("F1", Inv));
        _writer.WriteLine(sb.ToString());
    }

    private void WriteBandit(int id, Vec3 pos, double yaw)
    {
        var (lat, lon, alt) = _geo.ToGeo(pos);
        (double roll, double pitch, double yawU) = UnwrapAngles(id, 0, 0, Deg(yaw));

        var sb = new StringBuilder(160);
        sb.Append(ToHex(id)).Append(',');
        AppendT(sb, lat, lon, alt, roll, pitch, yawU);
        sb.Append(",Type=Air+FixedWing");
        sb.Append(",Name=Reference");
        sb.Append(",Color=Red");
        sb.Append(",Coalition=Enemies");
        _writer.WriteLine(sb.ToString());
    }

    /// <summary>
    /// Appends the <c>T</c> property: <c>Longitude|Latitude|Altitude|Roll|Pitch|Yaw</c>
    /// (degrees). Longitude comes first, per the ACMI spec - the exporter's field order.
    /// </summary>
    private static void AppendT(StringBuilder sb, double lat, double lon, double alt,
        double roll, double pitch, double yaw)
    {
        sb.Append("T=")
          .Append(lon.ToString("F6", Inv)).Append('|')
          .Append(lat.ToString("F6", Inv)).Append('|')
          .Append(alt.ToString("F1", Inv)).Append('|')
          .Append(roll.ToString("F2", Inv)).Append('|')
          .Append(pitch.ToString("F2", Inv)).Append('|')
          .Append(yaw.ToString("F2", Inv));
    }

    // --- helpers -----------------------------------------------------------------------

    private static double Deg(double rad) => rad * 180.0 / Math.PI;

    /// <summary>
    /// Unwrap one object's attitude series (the exporter's rule): compare the new raw
    /// angle to the last raw angle (both in (-180°, 180°]), fold any &gt;180° step back,
    /// and accumulate - so a barrel-roll tumble past 360° exports as a continuous roll
    /// instead of a wrapped jump Tacview would animate as a full spin.
    /// </summary>
    private (double, double, double) UnwrapAngles(int id, double rawRoll, double rawPitch, double rawYaw)
    {
        double roll, pitch, yaw;
        if (_lastAngles.TryGetValue(id, out var last))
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
        _lastAngles[id] = (roll, pitch, yaw, rawRoll, rawPitch, rawYaw);
        return (roll, pitch, yaw);
    }

    private static double Unwrap(double lastRaw, double lastUnwrapped, double newRaw)
    {
        var delta = newRaw - lastRaw;
        if (delta > 180.0) delta -= 360.0;
        else if (delta < -180.0) delta += 360.0;
        return lastUnwrapped + delta;
    }

    private static string ToHex(int id) => id.ToString("X", Inv);

    /// <summary>Escape <c>,</c> and <c>|</c> (the ACMI delimiters) in a text value -
    /// the exporter's rule: a backslash before each delimiter. Applied to the whole
    /// composed value, never per fragment: an unescaped comma splits the line into
    /// property fragments without <c>=</c>, which the spec forbids (and Tacview's
    /// parser does not accept).</summary>
    private static string Escape(string? s)
    {
        if (s is null) return "";
        if (s.Length == 0 || s.IndexOfAny([',', '|']) < 0) return s;
        var sb = new StringBuilder(s.Length + 4);
        foreach (var c in s)
        {
            if (c == ',' || c == '|') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string PurposeLabel(ManeuverKind kind) => Maneuvers.Purpose(kind) switch
    {
        ManeuverPurpose.Offensive => "offensive",
        ManeuverPurpose.Defensive => "defensive",
        ManeuverPurpose.Energy => "energy",
        ManeuverPurpose.Repositioning => "repositioning",
        ManeuverPurpose.Formation => "formation",
        _ => "maneuver",
    };
}