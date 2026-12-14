using System.Text.Json;

namespace AirCombat.Core.Tests;

/// <summary>
/// G5 - data-completeness tests: the review's "lock the gaps before filling them"
/// (<c>docs/review-2026-12-10-plan.md</c>, unit G5). The G1-G3 calibration units fill known
/// data gaps; this pins the invariants they will establish, so each unit lands against a
/// pre-written contract instead of redefining "complete" as it goes. A test whose invariant
/// the current data does not yet satisfy is <c>Skip</c>-ped with a dated reason naming the
/// unit that fills the gap - un-skip it in the commit that fills it, and it goes green.
///
/// <para>The invariants read the raw <c>data/aircraft/*.json</c> (not the loaded
/// <see cref="Air.AircraftModel"/>), so they also see fields the loader does not parse yet -
/// e.g. G1's <c>generic</c> and G3's <c>tsfc</c> before those units add them to
/// <c>AircraftModelFile</c>. That is deliberate: the contract is written before the schema
/// grows the field, which is the whole point of pinning first.</para>
///
/// <para>Snapshot at landing (2026-12-12): G1 red (27/34 airframes lack aspect anchors and
/// none declares <c>generic</c>), G2 green (the IRST data is already historically correct),
/// G3 red (no <c>tsfc</c> anywhere). The reds were the "current gaps" the plan's G5
/// acceptance requires; <c>Skip</c>-ped so the suite stayed green until the units landed.
/// G1 has since landed (the 18 conventional jets carry the 0.5/1.5/0.8 aspect model; the
/// 8 props + the fictional Fencer are <c>generic: true</c>), and G3 has landed (every
/// airframe carries a <c>tsfc</c> derived from the established fuelBurn calibration), so
/// both are un-skipped and green.</para>
/// </summary>
public class DataCompletenessTests
{
    // --- G1: aspect RCS -------------------------------------------------------------

    /// <summary>
    /// G1's invariant: every airframe declares a complete front/side/rear RCS anchor set, or
    /// an explicit <c>generic: true</c> rationale for its single-scalar RCS (the documented
    /// outcome when a sourced aspect number is not honestly available - plan G1, risk note).
    /// Green since G1 landed: the 7 stealth/semi-stealth types keep their sourced anchors, the
    /// 18 conventional jets carry the 0.5/1.5/0.8 aspect model, and the 8 WWII props + the
    /// fictional Fencer are <c>generic: true</c>.
    /// </summary>
    [Fact]
    public void Every_Airframe_Declares_Aspect_Rcs_Or_An_Explicit_Generic_Rationale()
    {
        var missing = LoadAirframes()
            .Where(a => !(a.RcsFront > 0 && a.RcsSide > 0 && a.RcsRear > 0) && !a.Generic)
            .Select(a => a.File)
            .ToList();
        Assert.True(missing.Count == 0,
            $"{missing.Count} airframe(s) declare neither a complete aspect-RCS anchor set " +
            $"(rcsFront/rcsSide/rcsRear all > 0) nor a generic:true rationale: " +
            $"{string.Join(", ", missing)}. G1 gives each an anchor set or an explicit rationale.");
    }

    // --- G2: IRST -------------------------------------------------------------------

    /// <summary>
    /// The airframes the sim documents as pre-IRST era - the WWII props and the early
    /// cold-war jets, none of which carried an infrared search set (see the
    /// <see cref="Air.AircraftModel.IrstRange"/> doc: "0 = no IRST fitted (the pre-IRST eras:
    /// WWII props and early cold-war jets)"). These are the only airframes allowed to lack
    /// <c>irstRange</c>; every other airframe must carry one. The roster is the G2 contract:
    /// adding an airframe means deciding its IRST status explicitly - fit one, or add it here
    /// with a rationale. Keyed by file stem (the stable identity of a model file).
    /// </summary>
    private static readonly string[] PreIrstEra =
    [
        // WWII props (no IRST existed).
        "a6m5", "bf109", "bf110", "f4u4", "fw190", "p51d", "spitfire", "yak9",
        // Early cold-war jets (none fitted an IRST).
        "f104s", "f4c", "f5e", "f86f", "fencer", "mig15", "mig21", "mig23", "su15",
        // K1 support airframes (a class exemption, not an era one: the E-3 and the KC-135R
        // fitted no IRST - and take no targets at all, the role model - so the missing
        // field is the correct data, made explicit here per the contract).
        "e3", "kc135",
    ];

    /// <summary>
    /// G2's invariant: the IRST-fitted set is exactly the complement of the pre-IRST-era
    /// roster. This is what turns "no IRST" from a forgotten field into an explicit decision -
    /// an airframe outside the roster that omits <c>irstRange</c> fails here instead of
    /// silently defaulting to 0. Green today (the IRST data is already historically correct);
    /// it pins that state so a future airframe cannot drift.
    /// </summary>
    [Fact]
    public void Irst_Status_Matches_The_Documented_Pre_IRST_Eras()
    {
        var airframes = LoadAirframes();
        var preIrst = new HashSet<string>(PreIrstEra, StringComparer.Ordinal);

        // A pre-IRST-era airframe must not carry IRST...
        var wronglyFitted = airframes
            .Where(a => preIrst.Contains(a.File) && a.IrstRange > 0)
            .Select(a => $"{a.File} (irstRange={a.IrstRange:0})")
            .ToList();
        Assert.True(wronglyFitted.Count == 0,
            $"Pre-IRST-era airframe(s) carry an irstRange, contradicting the roster: " +
            $"{string.Join(", ", wronglyFitted)}.");

        // ...and every airframe outside the roster must (this is the "distinguish" half: a
        // modern jet that forgot the field lands here, not in a silent 0).
        var missingIrst = airframes
            .Where(a => !preIrst.Contains(a.File) && a.IrstRange <= 0)
            .Select(a => $"{a.File} ({a.Name})")
            .ToList();
        Assert.True(missingIrst.Count == 0,
            $"{missingIrst.Count} airframe(s) outside the pre-IRST-era roster carry no " +
            $"irstRange: {string.Join(", ", missingIrst)}. Fit one, or add the airframe to " +
            "PreIrstEra with a rationale.");
    }

    // --- G3: mass as state ----------------------------------------------------------

    /// <summary>
    /// G3's invariant: every airframe declares the thrust-specific fuel consumption that
    /// replaced the flat <c>fuelBurn</c> rate, so fuel burn follows the thrust the engine
    /// actually produces and mass falls with the burn (plan G3: "TSFC in place of a flat
    /// fuelBurn"). Green since G3 landed: every airframe carries a <c>tsfc</c> derived from
    /// the established fuelBurn calibration (the reference condition - full throttle at
    /// military power, sea level; props: full shaft power - burns exactly the old rate).
    /// </summary>
    [Fact]
    public void Every_Airframe_Declares_The_Tsfc_That_Mass_As_State_Needs()
    {
        var missing = LoadAirframes()
            .Where(a => a.Tsfc <= 0)
            .Select(a => a.File)
            .ToList();
        Assert.True(missing.Count == 0,
            $"{missing.Count}/34 airframes declare no tsfc (> 0) for the mass-as-state fuel " +
            $"model: {string.Join(", ", missing)}.");
    }

    // --- helpers --------------------------------------------------------------------

    /// <summary>The airframe fields the invariants read, straight from the raw JSON.</summary>
    private sealed record AirframeData(
        string File, string Name,
        double RcsFront, double RcsSide, double RcsRear, bool Generic,
        double IrstRange, double Tsfc);

    private static IReadOnlyList<AirframeData> LoadAirframes()
    {
        var dir = Path.Combine(FindRepoRoot().FullName, "data", "aircraft");
        var options = new JsonDocumentOptions
        {
            // Match the loader's leniency so the test never trips on a comment or a trailing
            // comma the data may carry (AircraftModelLoader.Options uses the same settings).
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        var list = new List<AirframeData>();
        foreach (var path in Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path), options);
            var root = doc.RootElement;
            list.Add(new AirframeData(
                Path.GetFileNameWithoutExtension(path),
                GetString(root, "name"),
                GetDouble(root, "rcsFront"), GetDouble(root, "rcsSide"), GetDouble(root, "rcsRear"),
                GetBool(root, "generic"),
                GetDouble(root, "irstRange"),
                GetDouble(root, "tsfc")));
        }

        return list;
    }

    private static double GetDouble(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : 0;

    private static bool GetBool(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    private static string GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>Locates the repo root by walking up from the test bin (the TestData convention).</summary>
    private static DirectoryInfo FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "data", "aircraft"))
                && File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            {
                return dir;
            }
        }

        throw new DirectoryNotFoundException($"Could not locate the repo root from {AppContext.BaseDirectory}");
    }
}