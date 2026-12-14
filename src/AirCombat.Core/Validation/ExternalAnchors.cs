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
/// references the measured aggregate is compared against - per-weapon Pk ranges (the
/// published single-shot kill probabilities), the historical exchange ratio, and the
/// expected time-to-first-kill. These are the *primary* reference of the validation
/// harness: they define where realism says the numbers should be. The measured-baseline
/// bands (<see cref="ValidationBands"/>) are the secondary regression guard - they pin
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

    /// <summary>
    /// The combined-arms loss-exchange anchor (C4): attacker aircraft lost per defender
    /// ground unit destroyed - the published SEAD reference - or null for the pure-air
    /// matchups.
    /// </summary>
    public Anchor? LossPerGroundKill { get; init; }

    /// <summary>The expected median time-to-first-kill anchor (seconds), or null.</summary>
    public Anchor? TimeToFirstKill { get; init; }
}

/// <summary>
/// The external anchors of the canonical engagements (T4.1e; the three pure-air
/// matchups, plus the C4 combined-arms SEAD leg). Every range is a published/historical
/// reference, cited in <c>docs/validation.md</c>:
///
/// <para><b>Modern air-to-air missiles (all four): [0.1, 0.8].</b> Published single-shot
/// kill probabilities: the AMRAAM combat record runs ~0.6 (10 BVR kills from 17 shots;
/// later production lots are estimated above 0.7), the modern IR is modelled at ~0.5 in
/// the ETH <i>Trends in Air-to-Air Combat</i> report (the AIM-9L), and the Russian missiles
/// are estimated at 30-48% against an unengaged fighter (FAS Military Analysis Network).
/// The floor is 0.1 - a contested-engagement discount of the published figures (jamming,
/// evasion, unfavorable aspect mix), and the T4.1 acceptance target for the AIM-120D
/// ("Pk >= 0.1 in F16vMig29 without editing any <c>pk</c>"). A modern missile that kills
/// fewer than 1 in 10 of its shots in the canonical engagement is below every published
/// reference; one that kills more than 4 in 5 is above them.</para>
///
/// <para><b>Guns.</b> The WWII per-round references: ~608 rounds per kill (the Japanese
/// 7.7mm, Japanese Army data - the best case; the US survey of the same gun gives 800)
/// to ~4,500 (30-caliber combat reports). The modern gun is anchored at [0, 1/200] -
/// at most as lethal per round as the published Vietnam-era 20 mm references (202 rounds
/// for Priester/Pankhurst 1967, 300 rounds for Handley 2 Jun 1972 - the more generous
/// bound), no floor (it is a fallback weapon in a BVR engagement; the dead-weapon guard
/// covers the zero-damage side). The WWII dogfight's gun is anchored at the full published
/// spread, [1/4500, 1/600].</para>
///
/// <para><b>Exchange ratios.</b> F-16 vs MiG-29: the documented records are lopsided
/// (F-16: 73-81 confirmed kills for 1-2 losses; MiG-29: 0 kills for 15 losses - migflug;
/// in Kosovo 1999 F-16/F-15 pilots killed nine MiG-29s, mostly with the AIM-120, and the
/// MiG-29s returned no air-to-air kills - AF Historical Studies), so the anchor is
/// >= 2.0 (no upper bound: a more lopsided win is not a regression). F-22 vs Su-35S has no
/// published combat data (the F-22 has no air-to-air combat history); the anchor derives
/// from the documented signature physics - the F-22's ~0.01 m^2 RCS vs the Su-35's ~0.9 m^2
/// widens its detection range by (0.9/0.01)^1/4 ~ 3.1x, so it sees and shoots first with a
/// fire-and-forget active - and the design intent (4th-generation air superiority):
/// >= 1.5. Spitfire vs Bf 109: the Battle of Britain's claimed ratio was ~1.8:1, postwar
/// analysis puts the actual near-parity (~1:1-1.2:1), so the anchor is the near-parity
/// band [0.8, 2.0].</para>
///
/// <para><b>Time-to-first-kill.</b> The BVR engagements are convergence-bound (the sides
/// start ~280 km apart and close at ~600 m/s combined): the first kill cannot happen
/// before ~7 minutes, and a BVR engagement resolves within ~20 minutes (fuel/weapon
/// constraints) - [400, 1200] s. The WWII dogfight kills within 1-5 minutes - [60, 300] s.</para>
///
/// <para><b>Combined-arms (C4, F-15EX vs SAM network).</b> Three published SEAD
/// references anchor the one-sided leg. <b>SAM Pk [0.009, 0.057]:</b> the only published
/// per-missile SAM kill-probability series is Vietnam-era - Momyer's
/// <i>Air Power in Three Wars</i> table (via the Air Force Magazine Vietnam almanac):
/// SA-2/SA-3 effectiveness 5.7% (1965, 194 launches / 11 losses), 2.8% (1966), 1.75%
/// (1967), 0.9% (1968), 1.15% (Linebacker II 1972) - the band is the published spread's
/// two ends. The era caveat is documented: the model's SAM is a modern battery against a
/// fast-transiting package (short exposure), not a 1965 SA-2 against slower aircraft -
/// but the published band is the best available reference, and the model's SAM (0.0127)
/// sits inside it. <b>ARM Pk [0.2, 0.4]:</b> the Desert Storm HARM record - the F-4Gs
/// (35th + 52nd TFW) fired 1,000 air-to-ground missiles and destroyed 200 Iraqi missile
/// sites (0.20; official history via Defense Media Network); the 35th TFW alone fired
/// 905 and recorded 254 radars destroyed, a 28% success rate (CSIS/GWAPS); the ceiling
/// 0.4 discounts the F/A-18's ~50%-of-75 hit rate. The model's ARM (0.0625) is below
/// the floor - the reachability gap (the 150 km launch envelope vs the 40 km seeker
/// acquisition, no midcourse for ground emitters), the C5 work. <b>Loss exchange
/// [0, 0.1] aircraft lost per site destroyed:</b> the published SEAD exchanges are an
/// at-most bound - Desert Storm lost only ~10 coalition aircraft to SAMs for the whole
/// war against ~200+ sites destroyed (~0.05); Bekaa Valley 1982 destroyed 19 batteries
/// loss-free on the strike day and 29-30 over the campaign with 2 aircraft lost (both to
/// ground fire, none to SAMs - ~0.07). The model's 0.14 exceeds the ceiling - the IADS
/// stays lethal for the whole engagement (no suppression / radar-shutdown dynamics) and
/// the thin SEAD kill count (1 site/battle) makes each loss buy less. The kill-ratio
/// anchor is retired here (a one-sided battle has no air-side exchange ratio to anchor);
/// the loss-exchange anchor replaces it.</para>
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
    /// references (202-300 rounds/kill); no floor - a fallback weapon, the dead-weapon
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

    /// <summary>F-16 vs MiG-29 (BVR) - the documented records are lopsided in the F-16's favor.</summary>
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
    /// Spitfire vs Bf 109 (WWII dogfight) - the classic near-parity matchup. The measured
    /// numbers sit inside the exchange-ratio anchor (1.75, a slight Spitfire edge within
    /// the near-parity band); the gun Pk anchor is <b>closed</b> (C2's marginal-hit gun
    /// damage: 0.00117 - ~857 rounds/kill, inside the published WWII spread), and the
    /// time-to-first-kill anchor is the engagement's one remaining known gap (58.5 s, below
    /// the 1-minute floor - the gun-lethal opening exchanges are pass-geometry limited, the
    /// C2 design-space sweep measured it; decision point 2 keeps it a known-gap canary).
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
    /// F-22 vs Su-35S (stealth BVR) - a hypothetical matchup with no published combat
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

    /// <summary>
    /// F-15EX strike package vs SAM network (SEAD, C5) - the combined-arms leg's published
    /// references under stand-off suppression: the HARM Pk below the Desert Storm record
    /// (the per-shot dilution gap - the historical figures count per-mission/per-site
    /// successes, while the salvo fields 4 ARMs per jet at one battery and every
    /// follow-on attrites on a re-targeted emitter), and the SAM anchor now unmeasurable
    /// (the SAM never fires - the battery dies to the first AGM-88C before the package
    /// enters its launch envelope; kept as a documented gap, not edited away). The loss-
    /// exchange anchor closed under C5: the stand-off strike is loss-free (0.0 per site
    /// destroyed, inside the published at-most bounds - the Bekaa 1982 loss-free strike
    /// day). The kill-ratio anchor is retired (a one-sided battle has no air-side exchange
    /// ratio). See the class summary for the full citations.
    /// </summary>
    public static readonly ExternalAnchors F15ExvSamNetwork = new()
    {
        Engagement = "F15ExvSamNetwork",
        WeaponPk = new Dictionary<string, Anchor>
        {
            ["AGM-88C"] = new(new Band { Min = 0.2, Max = 0.4 },
                "Desert Storm HARM: F-4G 200 sites / 1,000 missiles = 0.20; 35th TFW 254 radars / 905 = 28% success (CSIS/GWAPS); ceiling 0.4 discounts the F/A-18 ~50%-of-75"),
            ["SAM"] = new(new Band { Min = 0.009, Max = 0.057 },
                "Vietnam SAM effectiveness (Momyer, Air Power in Three Wars): SA-2/SA-3 5.7% (1965) to 0.9% (1968), 1.15% (Linebacker II) — the published spread's ends"),
        },
        KillRatio = null, // retired: a one-sided battle has no air-side exchange ratio - the loss-exchange anchor replaces it
        LossPerGroundKill = new(new Band { Min = 0, Max = 0.1 },
            "published SEAD exchanges are at-most bounds: Desert Storm ~10 coalition aircraft lost to SAMs / ~200+ sites ≈ 0.05; Bekaa 1982 19 batteries loss-free (strike day), 29–30 with 2 lost to ground fire ≈ 0.07"),
        TimeToFirstKill = null, // no published SEAD time-to-first-kill reference - banded only (the regression guard)
    };

    /// <summary>
    /// F/A-18F strike package vs surface group (naval strike, I2) - the naval-strike half
    /// of C4. One published reference anchors the leg: the <b>ship SAM</b> reuses the
    /// Vietnam SA-2/SA-3 series (the same generic "SAM" catalog type the ground sites
    /// carry, engaging the same target class - aircraft; the era caveat the SEAD leg
    /// documents applies verbatim: the model's SAM is a modern battery against a
    /// fast-transiting package, not a 1965 SA-2 against slower aircraft). The <b>AGM-84D
    /// is banded, not anchored</b>: the closest published record - the Falklands 1982
    /// air-launched Exocet record (five fired, three hits, two ships sunk: the hit rate
    /// 0.6, the sink rate 0.4, ~1.8 hits per sink - USNI/migflug) - is a hit record
    /// against defended ships at n=5, and its quantity mapping (hits vs sinks vs the
    /// model's per-shot kill) is ambiguous; the dropped-SAM-band precedent (C5: a
    /// published quantity that does not map cleanly is documented, not bent into a range)
    /// governs - the Falklands record is cited qualitatively in docs/validation.md, and
    /// the measured Pk carries a +/-20% regression band instead of a fabricated anchor. The
    /// kill-ratio anchor is retired (a one-sided battle has no air-side exchange ratio);
    /// no loss-exchange anchor (the C4 loss-exchange field is ground-specific, and no
    /// published aircraft-lost-per-ship-sunk reference exists).
    /// </summary>
    public static readonly ExternalAnchors Fa18FvSurfaceGroup = new()
    {
        Engagement = "Fa18FvSurfaceGroup",
        WeaponPk = new Dictionary<string, Anchor>
        {
            ["SAM"] = new(new Band { Min = 0.009, Max = 0.057 },
                "Vietnam SAM effectiveness (Momyer, Air Power in Three Wars): SA-2/SA-3 5.7% (1965) to 0.9% (1968), 1.15% (Linebacker II) — the published spread's ends; the ship SAM is the same generic type"),
            // AGM-84D: banded, not anchored - the Falklands Exocet record (5 fired / 3 hit /
            // 2 sunk) is a hit record at n=5 whose quantity mapping is ambiguous; documented
            // qualitatively (see the entry summary + docs/validation.md), not bent into a range.
        },
        KillRatio = null, // retired: a one-sided battle has no air-side exchange ratio
        TimeToFirstKill = null, // no published naval-strike time-to-first-kill reference - banded only
    };

    /// <summary>All anchors, in the order of <see cref="CanonicalEngagements.All"/>.</summary>
    public static IReadOnlyList<ExternalAnchors> All { get; } = new[]
    {
        F16vMig29,
        SpitfirevBf109,
        F22vSu35,
        F15ExvSamNetwork,
        Fa18FvSurfaceGroup,
    };

    /// <summary>The anchors for the named engagement (throws if unknown).</summary>
    public static ExternalAnchors For(string engagement) =>
        All.Single(a => a.Engagement == engagement);
}
