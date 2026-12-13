namespace AirCombat.Core;

/// <summary>
/// The central tuning registry (B3): the simulation's scattered magic constants, moved
/// here <i>same-valued</i> — every value is byte-identical to its pre-B3 home, the golden
/// is untouched — and documented in one place instead of prose scattered across the code
/// (the 2026-12-09 review's finding: "magic constants … documented in prose but
/// scattered"). The rule for this registry: a <i>move</i>, never a <i>change</i> — editing
/// a value here is a deliberate model change (re-run the validation matrix, re-pin the
/// golden if the behavior moves), which is exactly what <c>TuningRegistryTests</c> pins.
///
/// <para><b>What is not here.</b> The defender-evasion <i>policy</i> constants are not
/// scattered tuning knobs but a shared card consumed by both the live BFM and the gate's
/// two-body defender model — they live in <see cref="AI.DefenderProfile"/> (B1), and the
/// gate's notch/break phase caps (<c>reactionTime + NotchDuration/BreakDuration</c>) are
/// the card's, not duplicated here. Constants that live with one mechanism and are
/// documented in place (the flight model's, the B2-era pilot collaborators') stay there;
/// this registry holds the review-named set the prose pointed at but no single file owned:
/// the MAW detection band (TODO N4), the no-escape gate's approximation constants, and
/// the post-launch crank window.</para>
/// </summary>
public static class Tuning
{
    /// <summary>The EW / sensor-model constants.</summary>
    public static class Ew
    {
        /// <summary>
        /// The missile-approach-warning (MAW) detection band (m): the true-range gate
        /// <see cref="BattleSimulation.IncomingMissileOn"/> uses to decide whether an
        /// inbound missile is "on" an aircraft. A deliberate sensor model (a real MAW has
        /// a detection range) and not a god-view leak — X10 made the missile's <i>position</i>
        /// honest; this band is only the detection threshold. TODO N4: it does not vary by
        /// missile type, weather, or the airframe's own sensors — that realism upgrade is a
        /// model change (Track-C territory), explicitly deferred; this registry resolves
        /// N4's "magic constant" half (documented, central, tunable), not its realism half.
        /// </summary>
        public const double MawDetectionRange = 7_000.0;
    }

    /// <summary>
    /// The no-escape gate's approximation constants (<see cref="Weapons.MissileKinematics"/>):
    /// the geometry-class quantization bands (the memo key and the canonical inputs share
    /// them — the single source of truth for both), the two-body integration steps, and the
    /// boundary search's resolution. They shape the launch filter's <i>fidelity</i> (how
    /// coarsely it approximates the live two-body problem), not its policy — the defender's
    /// evasion policy is <see cref="AI.DefenderProfile"/>'s.
    /// </summary>
    public static class Gate
    {
        // --- Geometry-class quantization bands --------------------------------------------
        // The memo's key quantizes the gate's inputs into geometry classes, and the
        // integration runs on the canonical representative of each class, so the cached
        // value is a pure function of the key. The bands below are the single source of
        // truth for both the key and the canonical inputs.

        /// <summary>The launch-altitude band (m): 1 km.</summary>
        public const double AltBand = 1_000.0;

        /// <summary>The target-aspect band (rad): ~11°.</summary>
        public const double AspectBand = 0.2;

        /// <summary>The launch-aspect band (rad): ~17°.</summary>
        public const double LaunchAspectBand = 0.3;

        /// <summary>The speed band (m/s): 100 m/s.</summary>
        public const double SpeedBand = 100.0;

        /// <summary>The air-density band (kg/m³): 1 g/m³.</summary>
        public const double DensityBand = 0.001;

        /// <summary>The reflex-length band (s): 0.25 s.</summary>
        public const double ReactionBand = 0.25;

        /// <summary>
        /// The reference range (m) of the canonical target: the search re-places the target
        /// along the line of sight, so any value works — it only fixes the class's frame.
        /// </summary>
        public const double CanonicalRange = 1_000.0;

        // --- Integration steps + search resolution ------------------------------------------

        /// <summary>
        /// The integration step (s) for the two-body intercept check: finer than the
        /// straight-line range estimate's step (the turn dynamics need it) but still coarser
        /// than the sim's 0.1 s tick — the estimate is a coarse launch gate, and the result
        /// is memoized per geometry class, so the cost is bounded.
        /// </summary>
        public const double InterceptDt = 0.25;

        /// <summary>
        /// The coarser step (s) the intercept check uses in the coast phase (after burnout)
        /// once the missile is far from the target. The swept proximity fuze needs the live
        /// step while the missile is fast or close (a coarse step could tunnel past the fuse
        /// boundary), but a coasting missile more than the gate's coast-accuracy range away
        /// cannot reach the fuse in one step (at most <c>v·dt</c> + the target's own motion,
        /// well under the range), so the wider step only coarsens a phase where the fuze
        /// cannot fire. The 4-point fuze test is conservative (it can miss a kill, never
        /// claim one), so the coarser step keeps the gate sound: it can only shrink the
        /// no-escape range, never grow it.
        /// </summary>
        public const double CoastDt = 0.5;

        /// <summary>
        /// The number of scan intervals (n) the no-escape boundary search divides the
        /// (capped) max range into — 8 intervals, 9 sample points. The scan includes
        /// r = 0 (a degenerate intercept: the target is on our head) so the search always
        /// has a lower bound; that matters for a target that can out-turn the missile (the
        /// F-pole "break is effective" case): the intercept only succeeds at close range,
        /// and the no-escape range is that close-range boundary. A few bisection steps
        /// between the last hit and the first miss refine the found boundary.
        /// </summary>
        public const int ScanPoints = 8;
    }

    /// <summary>The pilot weapon-employment constants.</summary>
    public static class Pilot
    {
        /// <summary>
        /// How long (s) the post-launch afterburner runs (T2.1c). A fighter cranks for a
        /// few seconds after a launch to build the energy to escape a counter-attack; 15 s
        /// is a generous window that covers the post-launch spread + the first
        /// counter-attack. Held by <c>PilotWeaponEmployment</c> (set on a successful
        /// launch, decremented each tick so it expires regardless of state); the pilot's
        /// DoAttack reads it (with its own fuel-reserve gate) to keep the afterburner on.
        /// </summary>
        public const double PostLaunchCrankDuration = 15.0;
    }

    /// <summary>
    /// The missile guidance law's lead-bias constants (F2): the augmented-proportional-
    /// navigation completion that lets a <i>non-closing</i> aspect convert. Pure PN
    /// (<see cref="Weapons.GuidanceLaw"/>) commands <c>N·V_c·λ̇</c> — its gain scales with
    /// the closing speed, so on a beam aspect (the target crossing perpendicular, the range
    /// not shrinking) the command is starved to the <c>BeamAuthorityFloor</c> residual and,
    /// on a parallel beam, points anti-parallel to the velocity: the missile flies straight
    /// past and expires. Real seekers complete PN with <b>lead computation</b> — they fly to
    /// the predicted intercept point when the aspect stops closing. These constants shape
    /// that completion (<see cref="Weapons.GuidanceLaw.PnAcceleration"/>): when the bias
    /// activates, how far ahead the lead point is projected, and how hard the missile turns
    /// onto it. They are <i>new</i> model values (a deliberate F2 model change, not a B3
    /// same-valued move) — editing one re-runs the validation matrix and re-pins the golden.
    /// </summary>
    public static class Guidance
    {
        /// <summary>
        /// The closing fraction (relative to the missile's own speed) below which an aspect
        /// counts as <b>starved</b> and the lead bias activates: the bias weight ramps linearly
        /// from 0 at <c>closing = LeadBlendClosing·v</c> to 1 at <c>closing = 0</c>. 0.5 mirrors
        /// the launch gate's own boundary (<see cref="Weapons.MissileIntercept"/> treats
        /// <c>closing &lt; v·0.5</c> as "not usefully closing" for its time-to-go) — an aspect
        /// closing slower than half the missile speed is not closing in any useful sense, so the
        /// lead computation takes over there and pure PN keeps every genuinely closing geometry
        /// (head-on, tail chase) bit-identical.
        /// </summary>
        public const double LeadBlendClosing = 0.5;

        /// <summary>
        /// The time-to-go floor (fraction of the missile's speed) for the lead-point
        /// extrapolation: on a starved aspect the law assumes the missile can close at its own
        /// speed (it is faster than the target), giving <c>tGo = dist / (LeadClosingFloor·v)</c>
        /// — a finite, reachable lead point instead of the infinite one a zero closing would
        /// produce. 1.0 mirrors the gate's effective beam time-to-go (<c>dist/v</c>), so the
        /// live lead point lands where the gate's does and the two agree on the conversion.
        /// </summary>
        public const double LeadClosingFloor = 1.0;

        /// <summary>
        /// The lead-bias gain (1/s): the acceleration commanded toward the lead point per unit
        /// of direction error, scaled by the missile's speed — so the commanded turn <i>rate</i>
        /// (<c>LeadGain·|leadDir − curDir|</c>) is speed-independent. 0.25 is the *uncapped*
        /// commitment rate — enough to bend onto the intercept within a few seconds when the
        /// energy state can pay for it (at 90° off the lead direction: ~20°/s at full bias).
        /// In practice the energy-aware turn budget
        /// (<see cref="Weapons.MissileKinematics.SustainedLoadFactor"/>) usually binds first —
        /// a thrust-balanced ~26 g at cruise turns the same 90° at ~11°/s <i>while holding
        /// speed</i> — so the gain sets the bias's shape while unbound (the gentle end of the
        /// ramp) and the budget sets its affordability (the hard end). A deliberate F2 model
        /// value: editing it re-runs the validation matrix and re-pins the golden.
        /// </summary>
        public const double LeadGain = 0.25;
    }

    /// <summary>
    /// The warhead-class lethality falloff exponents (F3): the miss-distance geometry
    /// term <c>L^n/(L^n + d^n)</c> — which preserves the lethal radius <c>L</c> as the
    /// half-Pk distance for every class — with the exponent <c>n</c> set by the warhead
    /// class (<see cref="Weapons.WarheadClass"/>). A steeper exponent collapses the Pk
    /// faster beyond <c>L</c>; a shallower one carries it further. They are <i>new</i> model
    /// values (a deliberate F3 model change, not a B3 same-valued move): editing one re-runs
    /// the validation matrix and re-pins the golden.
    /// </summary>
    public static class Warhead
    {
        /// <summary>
        /// The fragmentation exponent: <b>3</b> (cubic). A fragmentation warhead's killing
        /// mechanism is the casing-fragment cloud — a <i>finite</i> cloud that disperses, so
        /// the effective fragment density (and the Pk) collapses beyond the nominal lethal
        /// radius faster than inverse-square: fragments decelerate, spread, and lose lethality
        /// with distance. The cubic tail approximates that finite reach while keeping <c>L</c>
        /// the half-Pk distance. Near the burst (d &lt; L) the cubic term is marginally higher
        /// than inverse-square (a dense cloud) — a small, documented near-field effect swamped
        /// by the lethal-radius ordering at any realistic miss distance.
        /// </summary>
        public const double FragmentationExponent = 3.0;

        /// <summary>
        /// The continuous-rod exponent: <b>2</b> (the historical inverse-square geometry,
        /// <c>L²/(L²+d²)</c>). A continuous-rod warhead (the AIM-120D's WDU-41/B) jets into an
        /// expanding ring whose lethality within the ring is carried by the lethal radius; the
        /// ring's far-field falloff matches the inverse-square term the model has always used.
        /// Keeping it at 2 leaves the rod-class Pk — and the closed AIM-120D anchor — bit-identical.
        /// </summary>
        public const double ContinuousRodExponent = 2.0;

        /// <summary>
        /// The blast exponent: <b>2</b> (the historical inverse-square geometry). A large
        /// blast/impulse warhead (the SAM / ARM / bomb class) carries its shot with a wide
        /// lethal radius <c>L</c>; its far-field impulse falloff matches the inverse-square
        /// term, and the fuze-class geometry that reaches it is near-field (d ≤ L), where the
        /// exponent is second-order. Keeping it at 2 leaves the blast-class Pk — and the SEAD
        /// leg — bit-identical.
        /// </summary>
        public const double BlastExponent = 2.0;
    }

    /// <summary>
    /// The countermeasure-discrimination constants (F4): the per-seeker-type model that
    /// replaces the single flat burst-probability with physics — flare seduction as a
    /// function of the burst's aspect/altitude/thrust/count, and chaff as a centroid-vs-
    /// range-gate competition whose brightness share is read against the target's own
    /// (aspect-aware) RCS, with an active-seeker ECCM discrimination. They are <i>new</i>
    /// model values (a deliberate F4 model change, not a B3 same-valued move): editing one
    /// re-runs the validation matrix and re-pins the golden.
    /// </summary>
    public static class Countermeasures
    {
        /// <summary>
        /// The flare-altitude gain: <b>0.25</b>. Flare seduction of an IR seeker improves
        /// with altitude — a cold, clean sky background and thin, dry air (less IR
        /// attenuation over the terminal path, less ground-clutter masking) let the flare
        /// stand out as a clean, hot point source the seeker's amplitude tracker locks onto.
        /// The factor ramps from 1.0 at sea level to <c>1 + gain</c> at
        /// <see cref="FlareAltRefAlt"/>, then saturates. An engineering estimate (the
        /// background-contrast mechanism), not a sourced per-type number.
        /// </summary>
        public const double FlareAltitudeGain = 0.25;

        /// <summary>
        /// The flare-altitude reference altitude (m): <b>10 000</b>. The altitude at which
        /// the <see cref="FlareAltitudeGain"/> saturates (above it, no further gain).
        /// </summary>
        public const double FlareAltRefAlt = 10_000.0;

        /// <summary>
        /// The afterburner mask: <b>0.65</b>. An afterburning target's plume is a far brighter
        /// IR source than a flare, so the flare must outshine it to win the seeker's
        /// amplitude discrimination — seduction of an afterburning jet is harder. The factor
        /// multiplies the flare burst's success by this when the defender has the afterburner
        /// lit (dry thrust: 1.0). An engineering estimate (the plume-masking mechanism).
        /// </summary>
        public const double FlareAfterburnerMask = 0.65;

        /// <summary>
        /// The flare-burst floor: <b>0.70</b>. The seduction multiplier of the smallest burst
        /// (one flare). A burst presents several competing IR sources to the seeker — the more
        /// flares, the harder the discrimination — so the factor ramps linearly from this floor
        /// at one flare to 1.0 at a full burst (the EW suite's burst size). It is also how
        /// depletion bites: an aircraft down to its last flares presents a weaker burst, so its
        /// IR Pk rises late in a battle.
        /// </summary>
        public const double FlareBurstFloor = 0.70;

        /// <summary>
        /// The chaff-cloud RCS per dispensed countermeasure: <b>8 m²</b>. A chaff burst forms a
        /// dipole cloud whose resonance-scattering cross-section outshines the airframe it
        /// protects — the seeker's centroid tracker is pulled toward the brighter cloud. Each
        /// countermeasure in the burst contributes this much effective RCS (an engineering
        /// abstraction of a resonance-sized dipole sub-cloud; a full burst's cloud dominates a
        /// conventional airframe's ~1–10 m² return). The cloud's share of the total return,
        /// <c>σ_cloud / (σ_cloud + σ_target)</c>, is the centroid competition; the target's own
        /// aspect-aware RCS (G1) is the denominator, so a brighter target resists the pull.
        /// </summary>
        public const double ChaffCloudRcsPerStrip = 8.0;

        /// <summary>
        /// The active-seeker chaff discrimination: <b>0.25</b>. An active-radar seeker (Fox 3,
        /// fire-and-forget) carries ECCM — Doppler processing separates the chaff cloud, which
        /// decelerates rapidly under drag and drifts with the wind, from the target, which keeps
        /// flying at speed; the cloud is discriminated and the missile stays on the target. A
        /// semi-active seeker (Fox 2 — riding the launcher's illumination with a simpler tracker)
        /// and a command-guided SAM (Fox 0 — its fire-control track) lack that discrimination and
        /// are fully pulled by a bright cloud (factor 1.0). This is the per-seeker-type
        /// discrimination the F0 baseline already hinted at (the ARH R-77 decoyed ~0.8% vs the
        /// SARH R-27 ~30%); F4 makes it an explicit model term rather than pure geometry.
        /// </summary>
        public const double ArhChaffDiscrimination = 0.25;
    }

    /// <summary>
    /// The subsystem-damage constants (I1): the <b>location model</b> — the weights with
    /// which a damaging hit picks the subsystem it strikes — and the engine-loss
    /// <b>glide reach</b> that decides glide-home vs eject. They are <i>new</i> model
    /// values (a deliberate I1 model change, not a B3 same-valued move): editing one
    /// re-runs the validation matrix and re-pins the golden. The weights are one shared
    /// table (the review's "a location model", singular) — representative doctrine
    /// coefficients, no published anchor, in the same convention as the other damage
    /// ramps (<see cref="Air.Aircraft.EffectiveSensorFactor"/>); a per-airframe
    /// vulnerability table is a data unit, not this one.
    /// </summary>
    public static class Subsystems
    {
        /// <summary>
        /// The engine's share of the location roll: <b>0.30</b>. The engine is a large,
        /// consequential target (the intake path, the engine face behind it) — the most
        /// frequently struck subsystem on a forward-hemisphere hit, but still protected
        /// by the airframe around it.
        /// </summary>
        public const double EngineLocationWeight = 0.30;

        /// <summary>
        /// The radar's share: <b>0.20</b>. The radome is a small, expendable nose section
        /// — less often struck than the engine or the cockpit, but a hit there routinely
        /// destroys the radar (the antenna behind a composite radome does not survive).
        /// </summary>
        public const double RadarLocationWeight = 0.20;

        /// <summary>
        /// The flight controls' share: <b>0.25</b>. Control runs and hydraulics thread
        /// the whole airframe (wing roots, fuselage spine), so a hit anywhere can sever
        /// them — the second-most-struck subsystem, and the one whose loss is
        /// unrecoverable (the jet crashes).
        /// </summary>
        public const double FlightControlsLocationWeight = 0.25;

        /// <summary>
        /// The pilot's share: <b>0.25</b>. The cockpit is a known hit zone — protected
        /// (the cockpit box, the canopy frame) but not immune; a hit here wounds the
        /// pilot (G/SA penalties) or, on the worst rolls, kills him (the jet crashes).
        /// </summary>
        public const double PilotLocationWeight = 0.25;

        /// <summary>
        /// The glide ratio (distance per altitude) the engine-loss decision assumes:
        /// <b>10</b>. A clean fighter glides on the order of 10–20:1 at best glide; the
        /// decision heuristic ("is base inside <c>glideRatio × AGL</c>?") takes the
        /// conservative end. It is the pilot's <i>decision</i> criterion, not a promise:
        /// the flight model's dead-engine descent (the stall floor's ~20 m/s sink) is
        /// worse than the clean-glide figure, so a jet that takes the glide home may
        /// still crash short — the honest outcome of a bad decision made on good
        /// information.
        /// </summary>
        public const double GlideRatio = 10.0;
    }

    /// <summary>
    /// The naval constants (I2 — armed, damageable ships): the <b>surface-return</b>
    /// scaling that gives a ship's radar cross-section its detection-range weight, the
    /// <b>sea-skimmer geometry</b> (the launch floor an anti-ship missile must fly
    /// above to reach a ship — a sea-skimming target is hard to hit from above), and
    /// the <b>strike-discipline ranges</b> the pilot's anti-ship side action gates on.
    /// They are <i>new</i> model values (a deliberate I2 model change, not a B3
    /// same-valued move): editing one re-runs the validation matrix and re-pins the
    /// golden. The convention matches the other damage/envelope ramps
    /// (<see cref="Subsystems"/>): representative doctrine coefficients, no published
    /// anchor — the per-ship class data (RCS, SAM magazine) lives on the ship itself.
    /// </summary>
    public static class Naval
    {
        /// <summary>
        /// The surface-return RCS scaling: <b>0.02</b>. A ship's radar cross-section is
        /// enormous (a frigate is ~5 000 m² — orders of magnitude above a fighter), but
        /// the sea-surface return is violently cluttered: the detection range scales
        /// with RCS to the ¼ power, so the raw figure would hand a surface searcher an
        /// unphysically long reach. The 0.02 factor folds the clutter-limited surface
        /// search into the effective return a surface-search radar actually resolves —
        /// the same "the physics says, the sensor says less" convention as the jamming
        /// and clutter factors.
        /// </summary>
        public const double SurfaceRcsFactor = 0.02;

        /// <summary>
        /// The sea-skimmer launch floor: <b>300 m</b>. A ship presents a low, small
        /// target near the sea surface; an anti-ship missile launched from a high
        /// altitude must dive through the sea-skimming layer to reach it, and the
        /// strike gate refuses a shot from below this altitude-over-target (the
        /// engagement geometry the seeker's dive profile demands). It is the strike
        /// discipline's floor, not the missile's own minimum launch range.
        /// </summary>
        public const double SeaSkimLaunchFloor = 300.0;

        /// <summary>
        /// The strike engagement's preferred altitude band, upper bound: <b>9 000 m</b>.
        /// A strike package loiters above the SAM envelopes but low enough that the
        /// anti-ship missile's dive to a sea-skimmer stays within its energy budget —
        /// the side action prefers a contact this high or lower (the release geometry
        /// the ballistic/dive solution is comfortable with).
        /// </summary>
        public const double StrikeCeiling = 9_000.0;
    }
}
