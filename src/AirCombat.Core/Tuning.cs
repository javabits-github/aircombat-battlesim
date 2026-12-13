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
}
