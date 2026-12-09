namespace AirCombat.Core.Validation;

/// <summary>
/// One external anchor (T4.1e): a published/historical reference range for one aggregate
/// quantity, with the short source label that renders in the <c>--validate</c> report.
/// The full citations are in <c>docs/validation.md</c> (the "External anchors" section).
/// </summary>
public sealed record Anchor(Band Range, string Source)
{
    /// <summary>Whether <paramref name="v"/> is inside the reference range.</summary>
    public bool Contains(double v) => Range.Contains(v);
}

/// <summary>
/// The external anchors of one canonical engagement (T4.1e): the published/historical
/// references the measured aggregate is compared against — per-weapon Pk ranges (the
/// published single-shot kill probabilities), the historical exchange ratio, and the
/// expected time-to-first-kill. These are the *primary* reference of the validation
/// harness: they define where realism says the numbers should be. The measured-baseline
/// bands (<see cref="ValidationBands"/>) are the secondary regression guard — they pin
/// the current model against drift, not reality. An anchor's range is a published range,
/// not a statistical tolerance: a measured value outside it is a model gap to close
/// (the Tier 4 exit criterion), not a new baseline to bless.
/// </summary>
public sealed record ExternalAnchors
{
    /// <summary>The engagement name (matches <see cref="CanonicalEngagement.Name"/>).</summary>
    public required string Engagement { get; init; }

    /// <summary>Per-weapon Pk anchors (by weapon name), or empty if none are anchored.</summary>
    public IReadOnlyDictionary<string, Anchor> WeaponPk { get; init; } = new Dictionary<string, Anchor>();

    /// <summary>The historical exchange-ratio anchor (Blue kills / Red kills), or null.</summary>
    public Anchor? KillRatio { get; init; }

    /// <summary>The expected median time-to-first-kill anchor (seconds), or null.</summary>
    public Anchor? TimeToFirstKill { get; init; }
}

/// <summary>
/// The external anchors of the three canonical engagements (T4.1e). Every range is a
/// published/historical reference, cited in <c>docs/validation.md</c>:
///
/// <para><b>Modern air-to-air missiles (all four): [0.1, 0.8].</b> Published single-shot
/// kill probabilities: the AMRAAM combat record runs ~0.6 (10 BVR kills from 17 shots;
/// later production lots are estimated above 0.7), the modern IR is modelled at ~0.5 in
/// the ETH <i>Trends in Air-to-Air Combat</i> report (the AIM-9L), and the Russian missiles
/// are estimated at 30–48% against an unengaged fighter (FAS Military Analysis Network).
/// The floor is 0.1 — a contested-engagement discount of the published figures (jamming,
/// evasion, unfavorable aspect mix), and the T4.1 acceptance target for the AIM-120D
/// ("Pk ≥ 0.1 in F16vMig29 without editing any <c>pk</c>"). A modern missile that kills
/// fewer than 1 in 10 of its shots in the canonical engagement is below every published
/// reference; one that kills more than 4 in 5 is above them.</para>
///
/// <para><b>Guns.</b> The WWII per-round references: ~608 rounds per kill (the Japanese
/// 7.7mm, Japanese Army data — the best case; the US survey of the same gun gives 800)
/// to ~4,500 (30-caliber combat reports). The modern gun is anchored at [0, 1/200] —
/// at most as lethal per round as the published Vietnam-era 20 mm references (202 rounds
/// for Priester/Pankhurst 1967, 300 rounds for Handley 2 Jun 1972 — the more generous
/// bound), no floor (it is a fallback weapon in a BVR engagement; the dead-weapon guard
/// covers the zero-damage side). The WWII dogfight's gun is anchored at the full published
/// spread, [1/4500, 1/600].</para>
///
/// <para><b>Exchange ratios.</b> F-16 vs MiG-29: the documented records are lopsided
/// (F-16: 73–81 confirmed kills for 1–2 losses; MiG-29: 0 kills for 15 losses — migflug;
/// in Kosovo 1999 F-16/F-15 pilots killed nine MiG-29s, mostly with the AIM-120, and the
/// MiG-29s returned no air-to-air kills — AF Historical Studies), so the anchor is
/// ≥ 2.0 (no upper bound: a more lopsided win is not a regression). F-22 vs Su-35S has no
/// published combat data (the F-22 has no air-to-air combat history); the anchor derives
/// from the documented signature physics — the F-22's ~0.01 m² RCS vs the Su-35's ~0.9 m²
/// widens its detection range by (0.9/0.01)^¼ ≈ 3.1×, so it sees and shoots first with a
/// fire-and-forget active — and the design intent (4th-generation air superiority):
/// ≥ 1.5. Spitfire vs Bf 109: the Battle of Britain's claimed ratio was ~1.8:1, postwar
/// analysis puts the actual near-parity (~1:1–1.2:1), so the anchor is the near-parity
/// band [0.8, 2.0].</para>
///
/// <para><b>Time-to-first-kill.</b> The BVR engagements are convergence-bound (the sides
/// start ~280 km apart and close at ~600 m/s combined): the first kill cannot happen
/// before ~7 minutes, and a BVR engagement resolves within ~20 minutes (fuel/weapon
/// constraints) — [400, 1200] s. The WWII dogfight kills within 1–5 minutes — [60, 300] s.</para>
/// </summary>
public static class ExternalAnchorCatalog
{
    /// <summary>The published single-shot Pk range of a modern air-to-air missile.</summary>
    private static readonly Band ModernMissilePk = new() { Min = 0.1, Max = 0.8 };

    private static readonly Anchor Aim120d = new(ModernMissilePk,
        "AMRAAM combat record ~0.6 (10 BVR kills / 17 shots); later lots > 0.7; floor 0.1 = the T4.1 acceptance target");

    private static readonly Anchor Aim9x = new(ModernMissilePk,
        "published WVR Pk ~0.5 (the ETH air-combat report models the AIM-9L at 0.5); floor 0.1 = the T4.1 acceptance target");

    private static readonly Anchor R27 = new(ModernMissilePk,
        "FAS: 30–48% vs an unengaged fighter; floor 0.1 = contested discount");

    private static readonly Anchor R73 = new(ModernMissilePk,
        "FAS: 30–48% vs an unengaged fighter; floor 0.1 = contested discount");

    private static readonly Anchor R77 = new(ModernMissilePk,
        "FAS: 30–48% vs an unengaged fighter; floor 0.1 = contested discount");

    /// <summary>
    /// The modern gun: at most as lethal per round as the published Vietnam-era 20 mm
    /// references (202–300 rounds/kill); no floor — a fallback weapon, the dead-weapon
    /// guard covers the zero-damage side.
    /// </summary>
    private static readonly Anchor ModernGun = new(new Band { Min = 0, Max = 1.0 / 200 },
        "Vietnam 20 mm gun kills: 202 rounds (Priester/Pankhurst 1967), 300 rounds (Handley 2 Jun 1972) — the more generous bound");

    /// <summary>The WWII gun: the documented rounds-per-kill spread.</summary>
    private static readonly Anchor WwiiGun = new(new Band { Min = 1.0 / 4500, Max = 1.0 / 600 },
        "WWII rounds-per-kill: 7.7mm ~608 (best case) to 30 cal ~4500");

    /// <summary>The BVR convergence bound (see the class summary).</summary>
    private static readonly Anchor BvrTtfk = new(new Band { Min = 400, Max = 1200 },
        "convergence-bound: ~280 km at ~600 m/s closing ⇒ a first kill not before ~7 min; resolves within ~20 min");

    /// <summary>The dogfight expectation (see the class summary).</summary>
    private static readonly Anchor DogfightTtfk = new(new Band { Min = 60, Max = 300 },
        "a dogfight's first kill typically comes within 1–5 minutes");

    /// <summary>F-16 vs MiG-29 (BVR) — the documented records are lopsided in the F-16's favor.</summary>
    public static readonly ExternalAnchors F16vMig29 = new()
    {
        Engagement = "F16vMig29",
        WeaponPk = new Dictionary<string, Anchor>
        {
            ["AIM-120D"] = Aim120d,
            ["AIM-9X"] = Aim9x,
            ["R-27"] = R27,
            ["R-73"] = R73,
            ["gun"] = ModernGun,
        },
        KillRatio = new(new Band { Min = 2.0, Max = double.PositiveInfinity },
            "F-16: 73–81 kills / 1–2 losses; MiG-29: 0 kills / 15 losses (migflug); Kosovo 1999: nine MiG-29s killed, none returned (AFHSO)"),
        TimeToFirstKill = BvrTtfk,
    };

    /// <summary>
    /// Spitfire vs Bf 109 (WWII dogfight) — the classic near-parity matchup. The measured
    /// numbers sit inside the exchange-ratio anchor (1.34, a slight Spitfire edge within
    /// the near-parity band); the gun Pk anchor fails (0.00214 is above the 1/600 ceiling
    /// — the rate-weighted representative round is ~1.3× more lethal per round than the
    /// best published WWII figure) and the time-to-first-kill anchor fails (56.2 s, below
    /// the 1-minute floor — the gun-lethal opening exchanges): the two known gaps of this
    /// engagement, the T4.3 work.
    /// </summary>
    public static readonly ExternalAnchors SpitfirevBf109 = new()
    {
        Engagement = "SpitfirevBf109",
        WeaponPk = new Dictionary<string, Anchor>
        {
            ["gun"] = WwiiGun,
        },
        KillRatio = new(new Band { Min = 0.8, Max = 2.0 },
            "Battle of Britain: RAF claimed ~1.8:1; postwar analysis near-parity (~1:1–1.2:1)"),
        TimeToFirstKill = DogfightTtfk,
    };

    /// <summary>
    /// F-22 vs Su-35S (stealth BVR) — a hypothetical matchup with no published combat
    /// data; the ratio anchor derives from the documented RCS physics and design intent.
    /// </summary>
    public static readonly ExternalAnchors F22vSu35 = new()
    {
        Engagement = "F22vSu35",
        WeaponPk = new Dictionary<string, Anchor>
        {
            ["AIM-120D"] = Aim120d,
            ["AIM-9X"] = Aim9x,
            ["R-77"] = R77,
            ["R-73"] = R73,
            ["gun"] = ModernGun,
        },
        KillRatio = new(new Band { Min = 1.5, Max = double.PositiveInfinity },
            "no published combat data: RCS 0.01 vs 0.9 m² ⇒ ~3.1× detection range, sees and shoots first; design intent: 4th-gen air superiority"),
        TimeToFirstKill = BvrTtfk,
    };

    /// <summary>All anchors, in the order of <see cref="CanonicalEngagements.All"/>.</summary>
    public static IReadOnlyList<ExternalAnchors> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
    };

    /// <summary>The anchors for the named engagement (throws if unknown).</summary>
    public static ExternalAnchors For(string engagement) =>
        All.Single(a => a.Engagement == engagement);
}
