# Changelog

A running log of completed work, newest first. Moved out of `TODO.md` (2026-11-27)
so `TODO.md` stays a lean working file (open work + recent review findings).

- [x] **iOS cockpit M3 — CoreMotion tilt steering + the weapon touch row** (2026-12-31;
       `src/AirCombat.iOS` — code `ec2329b`). The phone becomes the stick and the combat
       buttons land, all through the M1 seam the gamepad rides. The plan's
       `CMDeviceMotion.Attitude` roll/pitch mapping did not survive landscape: the attitude
       is fixed to the device's portrait axes, so held landscape the bank gesture reads as
       CoreMotion yaw and the pitch gesture as roll — the controls come out scrambled.
       `MotionInput` decomposes the gravity vector instead (`CMDeviceMotion.Gravity` —
       always provided, no reference frame): the screen-up axis derives from the calibrated
       neutral (s = round(−g) to the nearest lateral axis; r = s × z), and
       bank = asin(Δg·r), pitch = asin(−Δg.z) hold for any grip orientation; the first
       snapshot takes an implicit neutral (the launch pose), the CAL tap re-captures and
       re-derives the axis. Poll model (the motion queue swaps an immutable snapshot, the
       pump reads per frame) — the sim's determinism is untouched. `IosBindings` (iOS-local,
       the two-consumer rule: nothing added to `Frontend.Shared`): the Turn/Climb axes ride
       the shared `AxisFilter`'s shaping (0.05 dead zone + 0.10 s low-pass — first guesses,
       device tuning pending; the plan's "±120 m/s" became the mapper's
       `BfmController.MaxClimb`, one source of truth), plus the AB/gun holds; the Fox /
       cycle / CM presses queue straight onto `Pilot.QueueCommand` at touch time (the
       keyboard path's parity). The touch layer: the on-screen stick (the simulator's
       source — CoreMotion has no simulator support; it overrides the tilt's slots while
       claimed), the weapon row above the ticker, CAL in the corner, a STEER status line;
       the pump rides `CockpitGame.UpdateFlying` line for line (one `FireGun` per tick the
       trigger stays held; every command lands in the input log — the session replays).
       Probe-pinned: `TouchesCancelled` is double-L, and every UIKit orientation API is
       `ObsoletedOSPlatform` in SDK 27.3 — the gravity approach sidesteps the family (no
       new pragma). Compile-verified on the Linux probe (0 warnings / 0 errors); front-end
       only, golden safe by construction. Remaining: the simulator run + the physical
       device's tilt tuning.

- [x] **iOS cockpit M2 — the app skeleton + playable HUD** (2026-12-30; `src/AirCombat.iOS`
       + the shared `TiltSource`). The phone becomes a cockpit: a landscape UIKit app
       (`net10.0-ios`) running the same deterministic sim through the same shared contracts
       as the Windows cockpit — menu (seed + full-roster airframe picker), the Modern roster
       battle over venice-lagoon, the canonical `TickLoop` + HUD v1 (the Windows renderer's
       1600×900 layout mirrored in CoreGraphics — same palette, same constants, same
       `GlyphFont`/`HudFrame`; the letterbox scales the design space into the device's
       landscape rectangle), take/release controls over the M1 seam, pause, battle-over
       overlay. Touch-only per the plan's M2 scope (menu ops + seam + pause are direct
       actions; flight input — tilt steering, on-screen stick, weapon buttons — lands in
       M3); the taken jet flies neutral full-throttle until then. The two-consumer rule
       places the pieces: `TiltSource` (aircraft-frame attitude → raw stick slots —
       `Calibrate` neutral pose, settable clamped full-scale angle, wrapped/clamped deltas,
       non-finite reads neutral) lands in the Linux-tested `Frontend.Shared` first (12
       tests); the iOS assembly stays thin (UIKit/CoreGraphics/CoreAnimation bridges only —
       no CoreMotion yet). Data ships as BundleResources (37 airframes + 30 missiles + 9
       maps) discovered via `NSBundle`. The project stays out of `AirCombat.slnx` (Linux CI
       can't build `net10.0-ios`): its own `src/AirCombat.iOS/AirCombat.iOS.slnx`, built on
       a Mac. The app adopts the UIKit scene life cycle up front (TN3187 — required
       when building against the iOS 27 SDK: the workload's MT7199 build check rejects
       a manifest-less Info.plist, and iOS 27 traps scene-less apps at launch):
       `SceneManifest.plist` (a `PartialAppManifest` merged into the generated
       Info.plist) + `SceneDelegate` owns the window; the `AppDelegate` is the process
       bootstrap only. Compile-verified on Linux against the iOS reference pack under
       the repo's warnings-as-errors discipline, then Mac-verified (2026-12-31): the
       SDK 27.3 pack's build surfaced the nullable `NSBundle.ResourcePath`, the
       obsoleted `UIScreen.MainScreen` (the root view's initial frame is now
       `CGRect.Empty` — UIKit sizes it on attach), and the ILLink incompatibility
       with Core's reflection-based `System.Text.Json` (no `JsonSerializerContext`
       — `MtouchLink=None`, trimming off; the 15 IL2026s were real); the first
       simulator launch caught the scene delegate's `WillConnect` base call (the
       generated binding's base is a `You_Should_Not_Call_base` stub — optional
       protocol methods have nothing to inherit). The app builds and runs in the
       simulator (iPhone 18 Pro, iOS 27.3 runtime, unsigned); device verification
       (CodesignKey + provisioning) folds into M3, whose CoreMotion tilt needs
       real hardware anyway. Front-end only — no Core code touched, golden safe
       by construction; the fast suite's baseline holds
       (Core 1282/1284 — the same 2 protected reds; Frontend.Shared 262/262 incl. the 12
       new TiltSource tests).

- [x] **Maneuver safety caps — keep caps as a backstop, make the exits achievable**
       (2026-12-28; Core BFM + maneuver gallery). Removing `maxDuration` outright was
       measured and rejected: in the live sim (ModernBattle, 6000 ticks) commits ran up to
       137.8 s (Split S), CombatSpread/Break/OffensiveSplit ran away, and
       `LagDisplacementRoll` had no `ShouldExit` disjunct at all; in the gallery 6 of the
       12 cap-hit kinds never satisfied their exit and hit the 120 s runaway guard (Thach
       Weave climbed +11,953 m). The cause is not the cap but unreachable exit geometry
       against a live 10°/s turn rate and a reference crossing the nose mid-maneuver.
       **Fix:** `BfmController.CommitBackstop(kind)` gives the live pilot and the gallery
       measured upper bounds just above each exit's natural completion time (e.g. Split S
       24 s, Break 9 s, Defensive Split 12 s, roll kinds 4 s), while
       `Maneuvers.Duration` / `BfmController.Durations` stay on the historical profile
       times so `DefenderProfile.BreakDuration` / `NotchDuration` — the launch-filter
       gate's phase timings — and every no-escape-range pin are untouched. Direction-from-
       aspect laws (`BreakAway`, `Notch`, `ScissorsTurn`, `Roll`, `BarrelRollAttack`,
       `Reposition`) now take the committed entry `BfmState` (passed by `Pilot.StepManeuver`
       and `ManeuverFlight`), holding their entry side across a nose crossing; omitted, the
       direct-call/live-aspect contract is unchanged. `ShouldExit` gains committed
       heading-turn disjuncts (defensive family, 75°/90° thresholds sized to the cap) and
       roll-completion exits (`LagDisplacementRoll`, `HighGBarrelRoll`), fed by a new
       unwrapped `Aircraft.RollAccum` / `BfmState.RollAccum` integrated by
       `FlightModel.Step` (self-righting does not unwind it). **Measured:** all 25 gallery
       leaders now exit by condition (baseline 12/25 cap-hits; 2 wingmen on non-converging
       element geometry still hit their backstop), live Split S commitments go from 4.6 s
       mean / 5 s cap to 18.9 s mean / 23.9 s max with no runaway, the fast suite reads
       1282/1284 Core (the same 2 protected reds, +5 new exit-contract tests), two ACMI
       runs are byte-identical and the validator reports 0 violations. Behavior-changing —
       the golden/matrix/twitch/defender re-derivations stay blocked on Windows
       `golden-windows`, pins untouched.

- [x] **Maneuver gallery — the element tactics fly as two ships: a wingman joins**
       (2026-12-27, code `a56b7d1`; the demo tool's element segments). The six
       element-scoped tactics (combat spread, sandwich, offensive split, pincer,
       defensive split, Thach weave) were flown by the lone jet in the leader role —
       the mate's half of the tactic was not simulated. The gallery now flies them as
       the two-ship formations they are: `ManeuverCatalog.Wingman(kind)` gives each
       the wingman's formation placement + role (the break pair/weave/sandwich join
       in trail — the ships fan out, break opposite ways, or split high/low from a
       common line; the split/pincer pair join in echelon — their laws are
       side-independent, so the offset carries the tactic), and
       `ManeuverFlight.RunElement` flies both jets in lockstep against the same
       reference bandit, each on its own element side (the leader's designed side,
       the wing the complement — the element's `RoleSide` pairing), each with its
       own exit check; the segment ends when both have exited, and a jet that exits
       early flies a neutral tail (`ControlCommands.None`) until it does, so its
       track stays continuous. The leader's trajectory is what a solo flight would
       have flown (the wingman changes no law's inputs — no inter-object physics),
       so the leader's numbers are the solo numbers plus the element's two-ship
       picture. In the ACMI the wingman is its own object (id 2, "Wing"): it joins
       at each element segment's entry (the entry event narrates the placement +
       role), rides every frame, gets its own exit event, and is removed (`-2`) at
       the segment's end like the reference bandit; the leader (id 1) stays the
       gallery's continuous track. **Measured:** combat spread mirrors (Δhdg
       +87°/−87°, equal Δalt/ΔV); the defensive split mirrors with the dive
       (−343 m both); the Thach weave splits into the breaker (420→316 m/s, +543 m
       climb, −97°) and the straighter (407 m/s, altitude held, +37°); the sandwich
       separates high (+204 m, envelope exit at 2.6 s) from low (−543 m, the 6 s
       cap); pincer flies both jets through the envelope (2.1 s / 3.3 s). The
       cap-hits are unchanged by the wingman (the exits are the laws' against the
       fixed-velocity reference, as before). Deterministic: the ACMI regenerates
       byte-identical (two runs diffed), the validator reports 0 violations; the
       full solution builds warning-free.

- [x] **Maneuver gallery — a 10 s straight-and-level gap between maneuvers**
       (2026-12-27, code `fede452`; the demo tool's inter-segment flight). The gallery flew
       the 25 maneuvers back-to-back — `ResetForEntry` snapped speed/attitude at each
       boundary, so the Tacview ground track showed no separation. Each segment now ends with
       its exit event (the completion marker, unchanged — the user's Tacview review confirmed
       it reads as such), then the jet flies 10 s of straight-and-level before the next
       segment's entry event. **The gap is the pilot's neutral resolved physically, not a
       snapshot:** wings level (no turn/roll, the bank eases to zero), climb zeroed (level
       off), and the throttle that balances thrust = drag at the live speed — so the speed is
       *held* rather than bleeding toward the setting's glide equilibrium (a fixed part-throttle
       would let a 540 m/s exit coast down for the whole gap). `ClimbAuthority` is linear in
       throttle, so the level-flight setting solves exactly from two evaluations
       (`ca0 / (ca0 − ca1)` = drag / `FullPowerThrust`) — no search; re-solved every tick so
       drift self-corrects. The gap frames ride the jet's track alone (no reference bandit —
       the gap flies no law); position/heading carry into the next segment's reset, so the
       track stays continuous and deterministic (the ACMI regenerates byte-identical). No gap
       after the last maneuver. **Measured:** the gap holds speed to ~1 m/s over 10 s and
       levels off to a flat track; the maneuvers' deltas and durations are unchanged (the first
       8 maneuvers' Δalt identical, maneuvering time 101.3 → 101.5 s); the validator reports
       0 violations; events (51) and bandit removals (25) unchanged.

- [x] **Zoom-climb funding — the wingover climbs by trading speed for altitude**
       (2026-12-27, code `26467bd`; the flight model's climb channel + the Arc reposition
       law — the user's Tacview wingover diagram showed the flown "arc" was a flat banked
       turn). **The finding:** the sustained-only climb model capped every climb at the
       excess-power surplus `(T−D)·v/(m·g)` — which a G-limited turn has already spent (the
       saturated turn's induced drag eats the whole surplus) — so the energy-climb family
       collapsed: the gallery's wingover, a saturated 126°/s turn, climbed just +13 m and
       turned +63° in its 8 s — a flat arc, not the climb-over-the-top hairpin the user's
       diagram showed. **The fix:** the climb command now resolves against two bounds — the
       sustained surplus *and* a zoom-climb bound, kinetic energy converted to altitude,
       `C ≤ v·[(T−D)/m + (v−stall)/dt]/g`, the per-tick energy the velocity update can pay
       without dropping below the stall floor. The integration already charges the climb its
       gravity cost (`dvDt −= g·sin γ`), so the funding is exact, not a gift; as the reserve
       runs out (v → stall) the bound collapses to the sustained term and the stall guard
       ends the zoom. `RepositionVertical.Arc` (the wingover) pulls the **full** climb while
       the energy margin holds — the intensity scaling was a sustained-surplus-era compromise;
       the arc's climb is KE-funded, so the full backstick is the honest command.
       **Measured (the gallery, before → after):** the wingover Δalt **+13 → +284 m**, Δhdg
       +63 → **+124°** (the cap exit), a true climb→apex→descend arc (γ +3.7° → **+25.1°**
       climb → apex t+4.0 s → **−8.4°** descent; bank 81°, peak 85°, peak G 12.1, v 350 → 246
       m/s); the immelmann **+15 → +204 m**, the high yo-yo defense **+1,064 m**, the
       pitchback **+366 m**. The funding is physical, not a gift: at 550 m/s (drag > thrust,
       no surplus) a commanded climb is realized as a zoom (~198 m/s) while the speed bleeds
       (550 → 474 m/s) and the total specific energy never rises. **Behavior-changing — the
       pins are untouched; every re-derivation pending the user's Windows `golden-windows`
       confirmation:** the golden moves `b6824b9b…` → `2c210f35…`; the 20-seed matrix's
       F22vSu35 / Fa18FvSurfaceGroup / F16vMig29 legs shift out of band (the zooming defender
       escapes the missile — F22vSu35 Red kill 2.55 [band max 1.752], Fa18FvSurfaceGroup SAM
       Pk 0.0148 [band 0.038–0.057] + Red kill 0.95 [band 2.448–3.672] + median TTFK 785 s
       [band 321–482], F16vMig29 AIM-120D Pk 0.151 [band max 0.128] + Red kill 0.85 [band max
       0.84]), the SpitfirevBf109 leg holds in band; the twitch meter's saturation ceiling
       6.07% → 7.54% (G-LOC holds at 0.0 — the protected blackout pin); the gate-vs-live
       defender agreement 8/12 → 7/12. Two behavior tests re-derived/rewritten to the new
       contract (not validation pins): `BfmRegressionTests`' energy-advantage re-engage (the
       dive/speed thresholds re-derived to measurement — Blue bottoms 5,011 m / peaks 335 m/s
       — the re-engage signal untouched) and `FlightModelTests` (`Cannot_Sustain_A_Climb_
       Without_Excess_Power` → the zoom contract; `Climb_Is_Limited_By_Excess_Power` → the
       sustained-climb contract).

- [x] **Maneuver gallery ACMI — every event rides inside a frame**
       (2026-12-27, code `57b8e5b`; the second of two fixes to the gallery export, after
       `caec9f2`). The user's Tacview 1.9.6 log named the killer: *Cannot inject event
       before the first time frame* — the gallery's preamble (written in the constructor)
       and the first segment's opening event both preceded the file's first `#<t>` marker,
       and Tacview aborts the load on the first one (*Failed to load…*). The sim's
       `TacViewExporter` never has this shape (`Update()` writes the frame marker first;
       every event/removal rides inside) — and DCS files follow the same pattern — so the
       gallery writer now does too: the preamble + each segment's opening flush right after
       the segment's first frame marker; the closing event + the bandit's `-id` ride the
       segment's last frame (the exporter's object-lifecycle pattern: final record, end
       event, `-id`). Verified: the spec-grammar validator — extended with the
       event-before-first-frame check — reports 0; 51 events / 1033 jet frames / 25
       removals / 3182 lines; byte-stable across runs; the battle exporter checked
       against the same rule and already clean.

- [x] **Maneuver gallery ACMI — escape the whole event text, not per fragment**
       (2026-12-27, code `caec9f2`; a follow-up fix to the gallery tool `e911f23`).
       The export's `Event=Message` lines escaped only the interpolated fragments of
       each value (the kind name, the reference description), leaving the templates'
       own commas raw (`entry 420 m/s, ref …`): per the ACMI spec a comma in a text
       value must be escaped with `\` so it is not read as the value's end — an
       unescaped comma split every event line into property fragments without `=`
       (57 malformed fragments per export; the reported symptom was Tacview's
       "file format is not supported" on open). Fix: compose the event text, then
       escape the whole value — the `TacViewExporter` convention all along — and the
       two event numerics now ride `InvariantCulture` explicitly (`{r.Duration:F1}`
       would write `3,0` on a comma-decimal locale). Verified: a spec-grammar
       validator reports 57 violations before, 0 after; the non-event lines are
       byte-identical to the pre-fix export; the export stays byte-stable across
       runs; structure unchanged (51 events, 1033 jet frames, 25 bandit removals).

- [x] **Maneuver gallery — a pure BFM harness flying all 25 cataloged maneuvers
       end-to-end** (2026-12-27, code `e911f23`; a new tool, `tools/AirCombat.ManeuverDemo`,
       wired under `/tools/` in the solution). One roster airframe (default F-16,
       `--airframe` picks any) flown through every `ManeuverKind` in enum order — the
       catalog enumerates the enum, so an uncataloged kind fails the run loudly. Each law's
       `BfmController.Commands` drives `FlightModel.Step` directly at 0.1 s ticks with the
       real `Durations` min/cap and `ShouldExit` on the pre-step state (the `Pilot.
       StepManeuver` ordering mirrored exactly): no AI state machine, no sensors, no
       weapons, no RNG — and the pilot's G-cap shaper is deliberately bypassed (the laws
       command raw, the flight model resolves them against the airframe's limits; the
       report header says so). Output: a console gallery (entry state, the law's first
       commands, flown duration + classified exit — which `ShouldExit` disjunct fired —
       the deltas, and a profile whose climb reads *commanded vs flown*, the energy
       family's lesson) + a TacView `.acmi` export (a self-contained writer mirroring
       `TacViewExporter`'s conventions: v2.2 header, one `#<t>` frame per tick, degrees
       `T=`, unwrapped roll, hex ids, the 37.5/26.7 Aegean anchor; one continuous jet
       track, per-segment reference-proxy bandits — constant-velocity frozen snapshots,
       no law flies them — added/removed with `Event=Message` narration; byte-identical
       across runs). The entry design *was* the work: two measured model-geometry
       findings, both harness-side (no Core change — the catalog documents each).
       (1) **The aspect sign-branch chatter** — the laws pick their turn direction from
       `sign(Aspect)`, so a reference exactly dead ahead/astern sits on the sign branch
       (0) or the wrap cut (±180°): the direction chatters every tick and the bank
       oscillates instead of turning (measured: net Δhdg ≈ 0, ±28.6°/tick bank wag).
       Every entry keeps the reference off its axis, placed per the cut geometry: the
       away-turning laws fly the quarter whose cut sits beyond the cap's turn reach
       (Break/Guns Defense 130° off the nose; the scissors family 105° — which also
       keeps `AngleOff` above the `DefenseTrigger`'s 99° line), and the reposition pairs
       toward↔astern (the aspect sweeps toward 0, 177° of margin) / away↔ahead (toward
       180). (2) **The part-power scissors needs an energy-rich entry** (560 m/s) — the
       saturated turn bleeds ~9–17 m/s per second and the flight model's instantaneous-
       turn unlock (`v > 0.6·MaxSpeed` = 408) is what holds the 85.6° bank limit against
       the ~8° sustained limit: from 420 m/s the bleed crosses that line in ~1.4 s and the
       turn collapses to a glide (probe-traced); from 560 the trade stays alive for the
       whole cap and the pair-separating exit (the range opening past 3 km — the
       resolution `ShouldExit`'s own doc names) ends it with the turn still flying. Also:
       the notch flies against an *inbound* reference (an astern one is already past the
       beam — the law holds wings straight from tick one and the gallery shows nothing),
       and the supersonic energy entries (high yo-yo, pitchback) surface the
       commanded-vs-flown climb lesson in the profile line (at M1.7+ part power the climb
       resolves to ~0 — no excess power to spend). Purely additive: Core's public API
       only, every tool type internal; golden + validation matrix untouched by
       construction. Verified: 0-warning build, fast suite green, all 25 segments fly
       end-to-end (103.3 s) in their designed shapes, the ACMI parses (1033 jet frames,
       bandit lifecycle, roll unwrapped over −498…+416°) and is byte-stable across runs.

- [x] **U12 state-scaled laws — the open-loop templates' climb/dive, throttle and afterburner
       scale from the live energy state** (2026-12-27, code `a34a53d`; the plan's
       "state-scaled laws (execution variety)" unit, `docs/maneuver-plan.md` U12, scoped
       2026-12-26 from the user's observation 2 — *climb-and-bank maneuvers should vary in
       intensity, altitude, speed instead of replaying the same shape*). The closed-loop laws
       (`Aim`/`Notch`) already scale and are untouched; the open-loop templates now do too, so
       two jets at different energies flying the same kind fly **different command signatures**
       — the fight varies the maneuver, not a seed's (principle 2: all pure functions of the
       state, no RNG; per-pilot execution personality stays deferred to U9/AGSM). **YoYo:** the
       up-leg's climb scales with the energy above corner (`EnergyIntensity` — 1.0 at the merge
       line, the 0.25 floor as it sheds toward corner; the F3 `CanClimbShed` selection guard is
       untouched), the throttle sheds only what the margin affords (`PartPowerThrottle` above
       corner, full in trouble); the down-leg's dive deepens with the speed deficit
       (`DeficitIntensity`, from the 1.5×stall gain line down to stall); AB only below corner.
       **Reposition** is rewritten around a new `RepositionVertical` enum (`Up`/`Down`/`Arc`/
       `Flat`) and fixes the two 2026-12-26 TacView shape defects: the wingover is now the
       climb→apex→descend arc (climb while the margin pays, dive on the deficit once spent —
       the net-altitude-neutral reposition) instead of a flat rolling turn byte-identical to
       the high-G barrel roll, and the climb-carrying kinds fly **wings level** (roll 0)
       instead of tumbling `RollAttitude` past 90° where the flight model's
       `cos(RollAttitude)` factor inverted the climb command mid-maneuver; the high-G barrel
       roll keeps its continuous roll (the roll *is* the maneuver, climb zero). **Scissors/
       Break** couple the afterburner (and the scissors' throttle) to `PsMargin < 0` — below
       corner full power + AB (a saturated scissors would stall itself), energy-rich the
       margin pays for the bleed. `Roll` is deliberately **not** scaled (the plan's
       lowest-priority item — the flight model already speed-scales the roll channel's
       authority). New `Tuning.Bfm` registry section (decision D7 — knobs land in the
       registry): `PartPowerThrottle` 0.5 / `MergeSpeedFraction` 0.8 / `GainSpeedFraction` 1.5
       (same-valued **moves** of the laws' inline and trigger conventions into one source, the
       B3 rule) + `EnergyIntensityFloor` 0.25 (new model value); `TuningRegistryTests` pins
       all four. Tests: scaling pinned per state (same kind at two energy states → different
       commands; the wingover's climb sign-flips across the corner; the roll decoupling);
       the moved AB pins carry U12 comments; the Aim/Notch/exit/duration pins are untouched.
       `BfmRegressionTests`' scissors test is **re-derived** (setup, not pins): Blue starts at
       250 m/s, not 300 — U12's AB coupling lets an energy-rich defender break efficiently
       and out-run the attack into a wide orbit, so the chase never closes to the scissors
       geometry; at 250 Blue is still energy-rich (`PsMargin > 0` — the scissors branch, not
       the extension) and the faster pressure closes the chase, so the pinned premise (the
       scissors emerge from geometry, ending on its exit condition) holds again.
       **Behavior-changing** — it moves every engagement's defensive/repositioning command
       stream: the fast suite is 1277/1279 (the two documented stale reds; the third —
       `ShotRecordTests.Damage_Is_Recorded…` — flips **green** under the trajectory shift,
       no pin edited), and the 20-seed matrix holds the five stale reds (the `ModernBattle`
       golden measures `62f9f0d8…` off the `b6824b9b…` pin; F16vMig29, F22vSu35, Fa18F and
       SpitfirevBf109 stay stale-red — the WWII kill rates come back **in band** but the
       first-kill anchor stays red at 58.3 s [60–300]) and flips `NavalBattleCanary`
       **green** (the seed-pinned stochastic canary's documented RNG-stream sensitivity; the
       assertion holds at seed 1000, no re-pin). The twitch saturation moved 6.75% → 9.87%
       (ceiling 6.07%; already stale-red pre-U12 — measured by stash-comparison; the laws'
       turn commands are byte-identical, so it is a pure trajectory effect, no law
       over-saturation; no re-pin). The golden re-pin + both cadences' re-derivations stay
       **pending the Windows golden-windows leg**; no pin was edited (never bless a failure
       by hand).

- [x] **U5 attack selection — a live guns-cone solution is held, not thrown away by a
       committed maneuver** (2026-12-27, code `8426b3a`; the plan's D4 "no maneuver is a
       chosen option" unit, `docs/maneuver-plan.md` U5, scoped 2026-12-26). `SelectAttackManeuver`
       now splits **position first**: a target inside the forward guns cone (`|Aspect| < π/3`,
       `AttackConeRad`) is a *live* pursuit solution, so the pilot **holds** it — `DoAttack`
       falls through to `NavigateTo(InterceptPoint)` + guns — instead of the old always-commit
       that discarded the solution. Off-cone, past a 1.0 s hysteresis window (`_offSolutionTicks`
       — the selection-layer mirror of the F2 flap guard), the commit is energy/aspect-aware via
       the new pure `SoloAttackCommit`: a rear-hemisphere threat (`DefenseTrigger`) routes to the
       defensive law (`DefensiveManeuver`), an energy-poor jet (`PsMargin < 0`) extends to regain
       speed (`UnloadedExtension`), an energy-rich jet flies the existing family (high-side pass
       above; high-G/regular barrel roll by energy). The wingman branches (sandwich/pincer/
       offensive-split) are unchanged; honest sensing — the `BfmState` is built from the
       contact's *estimates*, never truth. The guns envelope (0.55 rad ≈ 31.5°) is narrower
       than the hold cone, so a guns-only jet always holds at guns range; the off-cone commit
       is reached in-fight through a missile envelope and pinned at the selection layer (five
       new U5 units + the repurposed guns-range test). **Behavior-changing** — it moves every
       engagement's attack-selection command stream, so it rides the matrix + golden
       re-derivation: the fast suite is green (1273/1276; the 3 documented stale reds), and
       the 20-seed matrix flips **`SpitfirevBf109` stale-red** (Blue kill rate 4.15 [band
       2.648–3.972], median time-to-first-kill 58.3 s [band 60–300] — a <5% move: holding the
       live solution makes the WWII merge more decisive, first kill sooner, more kills). The
       golden re-pin + both cadences' band re-derivations stay **pending the Windows
       golden-windows leg**; no pin was edited (never bless a failure by hand). The 60° hold
       cone (vs the 31.5° guns envelope) is a recorded design choice: within 60° a pursuit arc
       drives the aspect into the guns envelope (or a missile solution holds), so holding beats
       an aggressive repositioning maneuver.

- [x] **Missile TVC + oriented airframe envelope — terminal weapon geometry measures the
       true swept airframe, not a point** (2026-12-26, code `8590cf4`). Three interlocking
       parts, one batch (`docs/missile-tvc-plan.md` records the TVC landing; the plan's
       AeroG authority floor + body-pointing stay proposals). **(1) TVC drag exclusion:**
       `thrustVectoring` — an optional bool on `MissileType` (JSON, default false), loaded
       by `MissileTypeLoader`, enabled on exactly four files (aim9x, r73, iris-t, pl10);
       `MissileAero.SustainedLoadFactor` excludes zero-lift drag from the sustained-turn
       budget only for flagged types during boost (`age < BoostTime`) — vectoring steers
       motor thrust, so the course correction does not pay the aerodynamic drag penalty;
       sustain/coast keep the thrust-drag balance, `StepSpeed` keeps its physical drag
       integration, the instantaneous aero-g cap is untouched. No launch-gate widening
       (T4.3(a) holds), no guidance/speed changes, unflagged types byte-identical. The
       AIM-9X's boost window moves 2.0 → 5.0 s in the same landing (data + the plan's
       published-figures table) — a motor data change with real flight consequences; every
       measurement includes it. **(2) Oriented envelope geometry:** all 37 aircraft JSONs
       declare length/wingspan/height; the loader requires the all-or-nothing triple
       (partial/negative → `InvalidDataException`; all-zero stays the legacy point-target
       mode). `Aircraft` carries the swept-envelope state (PrevPos + PrevHeading/PrevPitch/
       PrevRoll/PrevStateValid — `FlightModel` captures the pre-step pose; landed/retired
       aircraft invalidate it). Terminal fuze/Pk/lethality/closest-approach geometry
       measures the oriented box swept over the tick at the true `Aircraft.Pos`/`PrevPos`:
       fixed-pose exact segment-vs-box solve; rotating search = best-first branch-and-bound
       (Lipschitz + interval + fixed-pose-Hausdorff bounds); cutoff queries return
       +infinity only for certified rejection, exhausted budget keeps a finite sampled
       distance, the first-tick endpoint witness preserves known crossings.
       `Contact.EstimatedPosition` guidance + the launch gate unchanged; `Guns.cs`
       deliberately unchanged (center-point; the 9–12 m kill / 15 m severe-damage experiment
       stays separate). Telemetry: `Shot.ClosestApproach` = whole-flight minimum,
       `Endgame.MissDistanceAtFuze` = the synchronized distance the Pk roll consumed, fuze
       Miss vs OutOfEnergy/Expired distinguished. `SegmentToBox`'s parallel-face branch now
       measures |c| − halfExtent (the face, not the mid-plane) — output-identical by
       construction, the review's honesty follow-up. **(3) Airframe dimension data
       corrections** (web-sourced review, user-approved): nine fields across eight files —
       E-3 length 55.5 → 46.6, F-35A height 5.4 → 4.4, F-35C length 17.7 → 15.7 + height
       5.4 → 4.5, F/A-18F wingspan 11.4 → 13.62, Bf 110 wingspan 18.0 → 16.25, Su-27
       height 6.4 → 5.92, Su-35 height 6.4 → 5.9, MiG-31 length 21.82 → 22.69. The E-3
       fix is a canonical no-op (support airframes not fielded); the Bf 110 fix a WWII
       no-op (guns-only). **Validation, honestly:** the golden moves (`b6824b9b` →
       `b615bb52` measured — the re-pin waits for the Windows cross-platform check); the
       20-seed canary subset shows the five documented reds, no new failures; the data
       corrections move exactly one leg — Fa18FvSurfaceGroup (Red kills 0.75 → 0.9, TTFK
       875.4 → 817.1 s, ship SAM Pk 0.01027 → 0.01279 — already red, deepened, all three
       out of band); F22vSu35/F16vMig29/naval byte-identical. Three fast-suite pins went
       stale with the batch (measured green at HEAD, red now: the ShotRecord damage
       contract, the twitch ceilings, the defender-policy baseline) — documented, pins
       untouched, re-derivation at the epoch boundary with Windows confirmation. Fast
       suite: Core 1268/1271, Terminal 147, Web 90, Frontend.Shared 250, MapGen 37; build
       0 warnings. Full record: status.md's Validation posture + the commit.

- [x] **IIR/IRCCM flare-discrimination scoping — the imaging-IR seduction gap measured,
       deferred behind decision 10 (a); decision point 11 opened** (2026-12-20, docs only —
       the measurement record in `/tmp/opencode/iir-probe/`). F4's countermeasure
       discrimination keys on `IsRadarGuided` alone (`ElectronicWarfareSuite.DecoyProbability`):
       every IR seeker — the AIM-9X's imaging-IR (IIR/IRCCM) seeker included — shares one
       flare-seduction physics, while the radar side already discriminates (the ARH chaff
       ×0.25). The scope probe measured what imaging-IR discrimination would buy — a
       dose-response factor on the five FPA seekers' seduction (AIM-9X, ASRAAM, IRIS-T,
       MICA-IR, PL-10), the legacy IR as the control; the probe loop is `ValidationMatrix.Run`
       (its 20-seed found set matches the `MatrixPins` PrSubset pins bit-for-bit), factor
       1.0 bit-identical to baseline. The harm is re-lock energy cost, not missile loss:
       93–95% of AIM-9X decoys re-acquire after the 2 s `reacquireDelay`, each a 2 s
       straight coast on a boost-only motor that bleeds the terminal budget and feeds the
       expired-short class (AIM-9X's largest loss class). Seduction 1.0 → 0.0: the F-16
       leg's AIM-9X Pk 0.016 → 0.074 monotonic (20 seeds), 0.017 → 0.049 at 100 seeds
       (+19 kills, the kill ratio 3.25 → 4.76); the F-22 leg flat (its IR residual isn't
       decoy-driven); pooled +52%. Even at factor 0 the 0.1 Pk anchors stay open —
       expired-short dominates, and decision 10 (a) (motor/energy) is the anchor-closer —
       so the unit is a fidelity fix + partial closure, sequenced after (a). The landing
       schema (`imagingIR` bool on `MissileType` + the loader, default false;
       `Tuning.Countermeasures.IirFlareDiscrimination` 0.3 tested; the five FPA seekers
       flagged, the legacy IR not; the registry pin + an EW-suite test; the full
       matrix/golden/subset re-derivation) + the R-73 `reacquireDelay: 0` side-finding
       (its JSON omits the field — the loader default 0 = "cannot re-acquire", every decoy
       permanent; a separate data-level decision, not folded into the unit): decision point
       11 in the plan; the full record in validation.md + status.md's countermeasures
       bullet. Docs only — no model change; the probe artifacts reverted, the tree clean,
       nothing blocks the live plan.

- [x] **Gate/fly-out loft consistency — decision 10 (c): the no-escape two-body check
       now models the loft climb the fly-out actually flies (the loft-and-miss false
       positive retires)** (2026-12-20, code `63b6c76`). The fly-out lofts (T2.1c: a shot
       beyond 0.25 × MaxRange from a loft-capable type climbs at `LoftAngle` through the
       whole burn, coasts in thin air, then dives onto the target), but the no-escape
       envelope did not model the climb — it integrated a direct lead-point flight the
       missile never flies, and it refused shots below the 37.5 km loft threshold, so in a
       gated battle the loft could never fire (gate and fly-out disagreed about loft; the
       gate won by refusing). `MissileIntercept.Intercept` is now loft-aware — the launch
       decision's own predicate (`MissileEmployment`: `LoftAngle > 0 && dist > 0.25 *
       MaxRange`) and the live guidance block's climb override (`MissileGuidance`) — so
       the gate and the fly-out agree on the profile, and the gate no longer blesses a
       loft shot whose lofted fly-out overshoots. The memo key now mixes `LoftAngle` +
       `MaxRange` (the T4.1(f) stale-entry rule — a loft-only mutation must hash
       differently). **Measured, honestly: a consistency fix, not an envelope extension.**
       The A/B probe through the real memoized gate (bvr-launch-profile-analysis §8)
       refutes the reach premise the option was scoped on: the loft-aware envelope is
       neutral against the evading geometries (head-on 22.3 = 22.3 km, tail-chase 18.9 =
       18.9, crossing 0.7 = 0.7) and *shorter* against a near-stationary one (88.9 →
       70.7, −18.2 km) — the gate's representative defender evades (evasion from a fixed
       reaction time), where the loft's reach gain (§8's 60–75 km) exists only against a
       never-reacting target. So the "surprise window" does not materialize as an envelope
       extension in a gated battle; the landing is the consistency fix + the
       false-positive retirement, and the defender model stays conservative.
       **Detection-gated defender evasion** — a target at BVR range should not evade until
       it detects the missile going active (N5 already re-timed the live pilot's cue to the
       seeker turn-on; the gate's *representative* defender still evades from a fixed
       reaction time, which keeps the envelope conservative) — is the documented follow-up,
       measurement-first. The gate consumes **no RNG** — every move is the changed shot set
       (the loft-consistent gate refuses some long shots the direct model blessed). The
       golden is unchanged (`b6824b9b…` holds — the loft-consistent gate flips no launch
       decision in the canonical battle). Everything re-pinned from measurement: the subset
       pins re-derive from the 20-seed found set (F-22: the AIM-120D guard + anchor and the
       R-77 guard re-close — refusing the overshooting loft shots lifts the survivors' Pk —
       five standing trips hold; F-16: guards hold, the convergence-bound TTFK anchor
       re-closes; the nightly 100-seed pins wait for the epoch boundary), the twitch window
       re-pins (lead jitter 137,000 → 192,000, setpoint 3,520 → 3,820 — the
       geometry-contamination loosening, the wag-fix precedent; measured lead jitter
       182,667, setpoint 3,638 on seeds 1000–1002), and the stealth fixture moves under the
       built-in ARH's 7.5 km loft threshold (target 10 km → 7 km). Docs come current:
       status.md (the missile-model gate paragraph + the loft-consistency bullet), the
       plan's decision 10 (c) → landed + the detection-gated follow-up, and
       bvr-launch-profile-analysis §8's addendum (the battle-level measurement that settles
       the verdict's open question). The temp A/B probe test is deleted before commit
       (report in `/tmp/opencode/loft-gate-probe/report.txt`).

- [x] **The seeker-lock model — lever 3 (decision point 9's terminal-guidance realism
       fix: the seeker's own lock problem replaces the uniform beam starvation)**
       (2026-12-19, code `c556b20`). N5's diagnosis had separated the two conflated
       halves: the ~3 g beam figure is **guidance** starvation, not airframe authority
       (the `maxTurnG` / dynamic-pressure channel was already honest and
       aspect-independent) — and the real mechanism behind the starvation is the
       seeker **losing lock**: a Doppler seeker discriminates the target on its range
       rate, and a held break drops the range rate into the clutter notch.
       `SeekerLock.Efficiency` models it: the lock ramps linearly on |range rate|
       against `NotchClosing` (120 m/s — the absolute-m/s band the ground radar's MTI
       notch precedent (`RadarPhysics.NotchWidth`) sets, widened for the missile's
       terminal seeker). A **radar** seeker collapses to zero at the beam — a held
       perfect notch defeats the missile (the PN residual *and* the F2 lead bias starve
       together: `closing = max(lockEff × floor, −radial)` is effectively N × lockEff
       in the starved regime); an **IR** seeker has no Doppler gate and is
       notch-resistant, degrading only to `IrLockFloor` (0.85 — the T4.3(d) anchor: a
       defender does not notch a heat seeker). The lock is read on the **true**
       geometry at the terminal-seeker step (the F1 gimbal's capability-limit basis —
       deterministic, no noise flicker); midcourse datalink and pitbull pass full lock
       (the missile's own seeker is not tracking there); the launch gate is untouched
       (T4.3(a)'s boundary — the gate's two-body check is the launch decision). The
       model is pure arithmetic and consumes **no RNG** — every move is the changed
       fly-outs. Measured, honestly: the mechanism fires — the calibration was
       measured, not hand-set: N5's scatter notches (±15° reference error, ≈250 m/s
       residual closing) sit over the 120 m/s scale and **hold lock**, converting as
       before; only the perfectly-notched tail starves. The cross-check agrees: all
       six AIM-120D rows byte-identical (closing aspects hold lock; the beam rows were
       already OutOfEnergy — the missile expires on energy before lock is the
       discriminator), the three AIM-9X rows drift slightly (the 0.85 floor reshapes
       the close interactions when evasion swings the aspect toward the beam), no
       outcome flips, agreement holds 8/12. The 20-seed aggregate is
       reshuffle-dominated, as N5's was (F16vMig29: AIM-120D Pk 0.118 → 0.123 — the
       same 21 kills on 7 fewer shots; R-27 4/168 → 2/167; R-73 0 → 1/144; the guard
       set holds on all five entries, the anchor set grows three → four — the
       convergence-bound TTFK anchor opens at 375.4 s against its 400 s floor).
       Everything re-pinned from measurement: the golden moves (`d842147a…` →
       `b6824b9b…`), the F16vMig29 subset pin re-derived (the TTFK anchor joins the
       three known-gap Pk canaries; the nightly 100-seed pins wait for the epoch
       boundary), and the cross-check baseline re-pinned (the three AIM-9X rows; no
       outcome flips). The canaries survive un-repinned (the head-on AIM-120D seed
       1032 + the SEAD seed 1006 both still pass — the fly-outs they pin never
       moved). The new tests pin the contract: `SeekerLockTests`' nine mechanism tests
       (radar: full lock closing / above the notch scale / the linear ramp below /
       lock loss at a held perfect notch; sign-independence — the Doppler magnitude is
       what matters; IR: full lock closing / the beam residual / degrade only to the
       floor, never zero; radar and IR differ exactly at the beam), `GuidanceLawTests`'
       three wiring tests (a closing aspect bit-identical, zero lock starves both the
       PN command and the bias, partial lock reduces the notched command but never
       reverses it), and the registry pin for the two new constants (`NotchClosing`,
       `IrLockFloor` — new model values, not B3 moves). Docs come current: status.md
       (the guidance paragraph + the lever-3 bullet + the `Guidance.*` knob entry +
       the N5 bullet's cross-ref), the plan's decision point 9 → resolved, TODO
       T4.3(d)'s refinement note.
- [x] **The imperfect defender — N5's two levers on the BVR warning/evade chain
      (the realized-Pk realism fix)** (2026-12-18, code `d43679f`). The BVR trace's
      diagnosis (F16vMig29 seed 1000): the realized BVR Pk was dominated by
      terminal-phase losses — on a beam aspect the missile's PN authority collapses
      to the `BeamAuthorityFloor` residual (~3 g at ~500 m) — but the warned defender
      entered Evade ~0.5 s after the cue and flew a textbook-perfect break (a
      full-authority notch held at the exact beam, 8 g, sustained), starving the
      missile's guidance. Two levers: **(1) the seeker-active MAW gate** —
      `IncomingMissileOn` now requires `MissileState.Seek` (N4's emission half: the
      launch-aim coast is silent; bombs are consequently never MAW-cued), so the
      warning starts at seeker activation, not at launch (trace: the merge-shot R-27s
      cue +1.3 s from launch now, +0.1 s before). **(2) the break scatter** — one
      seeded draw per inbound missile (`BreakScatter`; `Pilot`-drawn, the evasion
      layer RNG-free; skill-scaled by (1 − skill), skill ≥ 1 draws nothing): a commit
      latency (uniform [0, 1.5 s], the general hard-break defense flies meanwhile) +
      a reference error (uniform ±15°, the threat reference rotated about the aircraft
      before selection/step/fallback — the flown aspect rides off the true line of
      sight, the residual closing speed keeps the PN law working). `Tuning.Evasion`
      holds the two new model values. Measured, honestly: the mechanism moves — the
      gate-vs-live cross-check's two AIM-120D head-on rows flip Miss → Hit / Kill at
      the merge geometries (beam rows byte-identical: no cue there, no draw, the
      stream intact) — but the 20-seed aggregate is reshuffle-dominated: F16vMig29's
      AIM-120D Pk holds flat (0.117 → 0.118, 24/205 → 21/178), F22vSu35's drops
      (0.168 → 0.097 — stream shift + the commit-phase fallback's peak-G side effect,
      mean peak G 6.8 → 7.1 + low-count scatter); lever 3 (raise beam authority)
      stays in reserve. Everything re-pinned from measurement: the golden moves
      (`56d1a500…` → `d842147a…`), the twitch window re-measures (seeds 1000-1002,
      891 aircraft-min — CRR 5.82 / saturation 5.78 / toggles 4.52 / setpoint 3,352:
      all four ceilings loosened per the F2/F3 precedent, the two-phase break's
      reversal + sustained hard-break phase; transitions 0.777 + target switches
      0.058 held; **G-LOC holds at 0.0**), the head-on AIM-120D canary re-pins to
      seed 1032 (mid-run of seven consecutive hitting seeds; every swept seed's
      fly-out still fuzes inside the gate), the cross-check baseline re-derived
      (agreement 7/12 → 8/12), and both BVR legs' subset pins re-derived (F-16: the
      Blue kill rate + AIM-9X trips join; F-22: the TTFK trip returns, the AIM-120D
      flips under its floor and its anchor opens with it; the nightly 100-seed pins
      wait for the epoch boundary). The fixtures follow the new gate (~45 failing tests
      fixed - 25 explicit fixture edits, some via the shared NewInboundMissile helpers;
      `Missile.State` defaults to Coast, the model's only seeker-turn-on is the 1.2 s
      coast; skill 1.0 where a selected maneuver is asserted), and the new tests pin
      the contract: the gate's cue test, the scatter's bounds/skill-scaling/no-draw-at-
      top-skill, per-seed determinism, the two-phase commit, `RotateForExecution`'s
      geometry, and `Tuning.Evasion`'s values. TODO N4's emission half closes.
- [x] **Su-27 Flanker — the 37th airframe, and the modern roster's new sixth Red type
      (the classic Flanker swaps in for the MiG-35)** (2026-12-18, code `922523c`). The
      user's request: the Flanker family's baseline belongs in the modern roster.
      `data/aircraft/su27.json` fields the 1980s interceptor honestly — 17 t over 62 m²
      (the Flanker family's wing, ~274 kg/m²), 2×AL-31F at the published afterburner figure
      (245 kN, T/W 1.47), 700 m/s, 18 km ceiling, 8.5 t of internal fuel, the N001-family
      radar at 100 km (between the roster's base-N001 MiG-29 at 70 and the N001VE Su-30SM
      at 150), the OLS-27 at 10 km (the MiG-29's fit), the GSh-30-1, and the classic
      loadout — 6×R-73 + 4×R-27, the SARH BVR one generation behind the R-77 the Su-30SM/
      Su-35 field. `ModernBattle`'s Red array names it in place of the MiG-35 (the MiG-35's
      data stays in the roster; the hand-built fixtures still field it). A different airframe
      is a different battle: the golden moves (`0573163b…` → `56d1a500…`), the twitch window
      re-measures (seeds 1000-1002, 832 aircraft-minutes — CRR 5.06, ceiling loosened to 5.3
      per the F2/F3 precedent as the Su-27's merges run hotter; toggles 3.84 / transitions
      0.786, ceilings tightened to 4.05 / 0.83 per the counters-fall rule; saturation, target
      switches, and setpoint jitter held on thin margins; **G-LOC holds at 0.0** — the FL400
      G fix carries over to the new roster), and both seed-pinned canaries survive
      un-repinned (SEAD 1006's kill chain; three-Fox 18 — the R-27 keeps Fox 2 in the field).
      The matrix legs are hand-built canonical engagements — untouched. The four gate tables
      take the entry (References / IrstData / GunData / ConventionalJets → 19), the
      roster-count pins move 36→37, and the docs come current (AGENTS.md, README.md —
      including its stale missile count, adding-content.md's aspect paragraph stale at 34 →
      the true 37 = 7 anchored + 19 modelled + 11 generic, status.md).
- [x] **The FL400 G-moderation extension — the modern scenario's 12,000 m deployment flies
      without blacking pilots out** (2026-12-18, code `d9617cb`). The scenario altitude bump
      (baseAltitude 8,000 → 12,000 m, centerAltitude 9,000 → 13,000 m — a ≈39,400 ft
      FL400-class deployment; `maxAltitude` is only a climb gate, so the F-35C's ceiling
      question is moot) exposed the G-LOC epidemic the prior epoch's moderation had kept in
      check at 8-10 km: the probe read **13/13 blackouts** (seeds 1000-1002), from two writer
      gaps — the **saturated override writers** (the SAM break, the map boundary: `err * 2.5`
      straight to the rails, uncapped by the P2 design) resolved against the instantaneous
      ceiling above a low-skill pilot's 7-9 g tolerance and rode it until the exposure clock
      filled, and a **stale command** on a no-write state transition (a Reform wingman reaching
      its slot, the Loiter/Escort resumes, the JoinMateElement hand-off) froze the last hard
      pull at its old, higher tolerance while the tolerance decayed toward the floor (the 13th:
      a frozen 0.171 command at tol 8.10 while tol decayed to 3.50, g pinned 8.11 for ~4 s
      into a 5 s episode). The fix is behavioral only — `GLocThreshold` and the physiology
      untouched: `PilotControlShaper.CapOverrideTurn` bounds both saturated writers by the
      same G-tolerance cap (the maneuver cap's precedent — the limit, not smoothing of
      deliberate aggression; 12/13 blackouts), and the `CapOutputTurn` output chokepoint
      re-asserts the cap on the live command once per tick after every writer has run (the
      stale-command case; idempotent on the capped paths — the tolerance is fixed at the top
      of `UpdateBody` — and the manual seam returns before it). Measured: blackouts **13 → 0**,
      the twitch meter's G-LOC axis back at its true upper bound **0.00**/100 aircraft-min,
      the ceilings re-pinned from the measurement (CRR 4.9, saturation 5.25%, toggles 6.15/min,
      transitions 0.91/min, setpoint 3,250 m/s; target switches and lead jitter held). The cap
      is **not** a no-op at the matrix's 8-10 km deployments — the ~6 g lift-limit figure is
      the corner-speed one; at engagement speed q rises and the hard ceiling binds above the
      tolerance there too — so the 20-seed attribution (chokepoint disabled) splits the matrix
      shift cleanly: F22vSu35 + Fa18FvSurfaceGroup move on the chokepoint (both recover in
      band without it), F16vMig29 + SpitfirevBf109 on `CapOverrideTurn` (both stay out with
      it off) — and all four canonical legs' subset pins are re-derived from the measurement
      (the nightly 100-seed pins wait for the epoch boundary; the R-27's dead-weapon trip's
      third coming-and-going — alive at 3/174). The golden moves (`a9e70b36…` → `0573163b…`);
      the BFM regression test 2 is re-scoped (its old pass rode a boundary-ride G-LOC artifact
      — a 200 km box + a closure-based re-engagement assertion now, in a box the merge never
      leaves); the SEAD canary re-pins to seed 1006 (the RNG stream moves wherever the cap
      binds — the documented re-pin policy; seed 1006 is a clean Blue-only kill chain: all 6
      launches F-15EX AGM-88s, 2 hits, the Red SAM Battery + Early Warning destroyed). Tests:
      the twitch ceilings' re-pin (the G-LOC axis pinned to its true upper bound — any
      blackout is a regression that re-pins deliberately), the golden + the seed-pinned
      canaries, the four re-derived subset pins, the re-scoped BFM test, the SEAD re-pin.

- [x] **The missile log's damage column — how much a hit actually took** (2026-12-18,
      code `1533c32`). The per-shot missile log gains a `dmg` column: the structural
      integrity delta (0..1) the hit removed from its target, measured at resolution
      around the lethality call — what the target actually absorbed, never the applied
      amount's overkill. A wound carries its 0.5-0.9 integrity; a kill its full
      remaining integrity (a mission kill — the pilot / flight-controls subsystem loss —
      destroys through the structural channel too, and records as a Hit carrying the
      full delta); a finished-off wounded jet carries only what it had left. Null —
      printed "-" — for the outcomes that damaged nothing (a miss, a flyout failure),
      for gun rounds (their damage model stays out of the record), and for a bomb blast
      that hurt nobody; a bomb that hurt somebody carries the max single-unit damage
      (the record's "best consequence across the blast" semantics). Core addition:
      `Shot.Damage` (appended last after `LaunchRange` — the named-arg test constructions
      stay source-compatible), passed by the fuze site for all three target kinds
      (aircraft / ground / ship) and by the bomb detonation. Diagnostic only: a read-only
      state capture around the `ApplyMissileHit*` calls — no RNG, no behavior — the
      golden fingerprint is unchanged (the 18-test Slow subset + the 20-seed matrix green
      un-repinned; the fast suite green). Invariant-culture like the rest of the table
      (the de-DE console test pins "0.65", never "0,65"). Tests: the Core damage-contract
      test (a damaging outcome carries the delta in (0, 1]; every miss / flyout failure
      and every gun round null) + the terminal's summary-section test (the value and the
      header) + the culture test.

- [x] **The end-of-battle weapon summary — the shot records as a battle report** (2026-12-18,
      code `14cb50c`). When a scenario finishes in the terminal — non-interactive, interactive
      end, or replay verify all ride `PrintSummary` — the summary now prints the battle's
      weapon story in four sections, each shown only when it has content: **(1) weapon
      performance**, the per-weapon table the validation harness measures from
      (`EngagementOutcome.Weapons`): shots / kills / damaging hits / implied Pk; **(2) the
      missile log**, one row per missile / bomb resolution in resolution order: launcher →
      target by callsign, outcome, the launch range the shot was fired from, the closest
      approach, and the notes (decoy, pitbull guidance loss, the terminal Pk the roll was
      tested against); **(3) gun fire**, aggregated per launcher (rounds / hits / kills) —
      gun rounds dominate the record (~1000 of a 20k-tick battle's 1155 shots), so they
      aggregate instead of burying the table; **(4) kills by launcher**, the resolved AAR
      timeline grouped, with the weapon breakdown (`AIM-120D x2, gun`). A guns-only WWII
      battle shows the aggregate and no missile log; a battle that fired nothing stays
      silent. Core addition: `Missile.LaunchRange` — the **true** launcher-to-target
      distance at launch (the fire gate's decision uses the sensor estimate; the record
      reports the physical fact) — set at all six launch paths (air gate, canary, AShM,
      ground SAM, ship SAM, ARM) and at bomb release, riding into the new `Shot.LaunchRange`
      field (appended last — the 11-arg test constructions stay source-compatible; null for
      gun rounds and unrecorded launches). Diagnostic only: never read by sim logic, no RNG
      — the golden fingerprint is unchanged (`ModernBattle_Hashes_To_The_Golden` passes
      un-repinned; fast suite + the 20-seed canary subset green). Invariant-culture
      throughout — the de-DE console test pins "24.3 km", never "24,3 km". Two formatting
      bugs found by eyeballing real battles and fixed before commit: the clock's rounded
      minute sprang a whole minute off near boundaries (now truncated minutes + tenths), and
      the closest column now follows the `Endgame` contract — a fuze outcome shows the exact
      swept gate distance the Pk roll was tested against (the tick-sampled flight minimum can
      miss it: ~100 m at Mach 3), a flyout failure shows the flight minimum (a missile that
      hit terrain 42 km from its target no longer reports the resolution distance as
      "closest"). Tests: the Core launch-range value test + the shot-shape test's new
      invariant (every missile shot carries a launch range, every gun round none); the
      terminal's summary-section tests (clock, km/m scale, decoy/pitbull flags, the guns-only
      and no-shots silences) + the culture test.

- [x] **The residual wag + the pristine damage evasion — the continuous deadband, the geometric
      closing, and the lead's velocity filter; the damage factor drives HardMaxG, roll rate, and
      bank lag** (2026-12-17, code `2c39685`). The Windows-cockpit track's hand-verification
      flight surfaced two Core faults in one investigation. **(1) The residual wag** — the
      pilot-smoothing epoch's last two L3 roots: the lead wagged after BVR→WVR contact, the
      wingman before contact. The wingman's was the deadband's discontinuity
      (`PilotControlShaper.Shape` held heading inside the 2° band and fed the *raw* error to the
      P term outside it, so the command jumped 0 → `gain·deadband` the tick the error crossed the
      edge — a ~55° bank step at cruise; a formation slot's ~2° lateral offset subtends the band
      edge at range, so the wingman's station-bearing limit-cycled a one-tick bank blip every
      ~7 s). The lead's was L3's amplifier meeting the track's raw velocity: the closing proxy
      `a.Speed + 0.5·|v_target|` was a head-on guess that put the setpoint off the aircraft's own
      nose even on a collision course, and the lead term multiplied the track filter's ~800 m/s
      RMS velocity noise by tGo — tens of seconds at BVR — so the aim point swung tens of
      kilometres per tick. The fix (three parts, one unit): the deadband is **continuous at the
      edge** (P/D act on `sign(err)·max(0, |err| − deadband)`, the previous effective error
      zeroing inside the band — no stale derivative kick); the closing speed is the **geometric
      range rate** `dot(ownVel − targetVel, lineOfSight)` floored at 100 m/s (a collision-course
      target yields a setpoint straight down the nose); and the lead's target-velocity input rides
      its **own first-order low-pass** (`Tuning.Pilot.InterceptVelocityTau` 60 s, seeded **zero**
      on the first call / target switch — pure pursuit while the filter builds the lead), chosen
      from a τ sweep (15/30/45/60/90 s over five seeds: the lead role's bank reversals ~44/min →
      1.3–7.2/min, 60 s at the knee). Measured (the meter's window, seeds 1000–1002, 867
      aircraft-min): **CRR 12.05 → 4.31 (−64%)**, **setpoint jitter 5,282 → 1,809 m/s (−66% — the
      strongest single-axis fall the meter has seen)**, saturation 3.82%, toggles 5.01/min (−53%),
      **G-LOC 0.0 holds**; lead jitter rises 37,013 → 130,441 m/s — the documented
      geometry-contamination path (the smoother intercepts fly longer BVR exposures with larger
      tGo; the coarse detector's ceiling re-pins, the fine guard is the setpoint). **(2) The
      damage-agility fix** — a damaged jet still evaded like a pristine one: the roll rate, the
      bank-response lag, and the hard-G transient ceiling all read the pristine values, so a jet
      with a wounded engine / controls still out-turns and out-rolls a pristine one in a missile
      defense. One shared `Aircraft.DamageManeuverFactor` ((0.45 + 0.55·Integrity)·(0.5 +
      0.5·FlightControls) — the structural ramp times the I1 controls ramp, 1.0 pristine) now
      drives `EffectiveMaxG`, the new `HardMaxG` (the pristine hard ceiling `min(MaxG·1.8, 13)` ×
      factor², floored at 1 g — the old `min(EffectiveMaxG·1.8, 13)` let a 20%-integrity jet still
      pull ~9 g, the factor cancelling against the fixed cap), the roll rate (× factor), and the
      bank lag (τ = 0.15/clamp(factor, 0.25, 1)); `InstantaneousTurnRate`/`InstantaneousTurnRadius`
      read `HardMaxG`, so the `PilotEvasion` F-pole energy-escape check degrades with damage too
      (the no-escape gate keeps its pristine representative airframe by design). Measured (the
      damage probe): severe-damage max bank rate 5.00 → 3.21 rad/s (heavy 3.57, moderate 4.22);
      target peak G under missile flight severe 6.54 → 4.52, heavy 6.33 → 4.29; damaged jets
      slower (severe avg 288 vs pristine 397 m/s) and die more (severe-band shot kill% 6.7 vs
      pristine 6.3). The pins re-derived from the runs (never hand-edited): golden `a4591039…8c11`
      → `a9e70b36…6da`; DefenderPolicy cross-check agreement 8/12 → 7/12; the twitch meter
      re-pinned (every axis improves or holds); `MatrixPins` re-derived at both cadences — at the
      100-seed authority the three legs move (**F16vMig29's guards grow 3 → 5 as the R-27 earns
      its first 100-seed kills** — 0.01176, 9/765; the smoother intercepts hold the launch
      geometry longer and the eroded evasion lets the SARH fly its full envelope, silencing the
      dead-weapon guard while its zero-floor band becomes the trip — while the AIM-120D + TTFK
      anchors re-close; SpitfirevBf109 gains a Red kill rate trip over its ceiling; F22vSu35's
      guards narrow 5 → 3 as the AIM-9X + R-77 guards retire); the naval + SEAD legs unchanged.
      Mid-epoch: the bands stay put, the pins carry the trips (re-centering on the honest Pk is
      the epoch boundary's job). **The mutation check's zero-motor assertion does not trip on the
      reshaped geometry** (`MutationCheckTests` unchanged; verified 5/5 green). Both cadences'
      matrices 5/5 green; the Nightly legs green; fast suite 1,698 green, build 0 warnings. The
      chronicled record: validation-history.md's wag-and-damage section.

- [x] **In-flight G moderation: the residual G-LOC fix — the BFM maneuver's turn command
      now rides the G-tolerance cap — and the mission-kill accounting fix it surfaced**
      (2026-12-16, code `a3c61ba`). The post-P6 G-LOC residual had a named root: the
      maneuver channel. P6's G cap shaped the navigation/evasion paths, but principle 4
      kept the BFM maneuvers unshaped — the gate bounded a maneuver's *entry*, and
      `StepManeuver` wrote the BFM law's turn command straight through, uncapped. The
      tracer split of the 22.0/100 aircraft-min baseline: **CombatSpread 55.4% + Wingover
      29.6% of all blackouts** — each riding the 13 g instantaneous ceiling (~2× the 7–9 g
      threshold) for its whole committed window, nothing easing the pull as the exposure
      clock filled. The fix (one routing line + one shaper method):
      `PilotControlShaper.CapManeuverTurn` bounds the maneuver's turn command by the same
      tolerance the shaped paths ride (`CapForG`), gated by the same moderation line — the
      BFM law is untouched, the deadband/gain/slew shaping stays off (a physiological
      limit, not smoothing), and below the line a single hard pull flies free. **Principle
      4's amendment, documented:** the G cap now reaches the maneuver's *output* command
      ("never alters a maneuver once flying" reverses for this cap alone; the law and the
      entry gating are untouched). Measured: blackouts **314 → 0** (tracer seeds
      1000–1004), maneuver max G 13.00 → 9.11, the twitch meter's G-LOC axis **21.11 →
      0.00**/100 aircraft-min with saturation 9.24 → 4.89 and lead jitter 49,850 → 37,013
      m/s — every axis improves or holding; the G-LOC ceiling pins to its true upper bound
      (0.0 — deterministic, so any blackout is a regression). The same commit carries **the
      mission-kill accounting fix** — a pre-existing bug since I1 that the reshuffle
      surfaced: a hit losing the pilot / flight controls logs a `Crash` event (I1's design
      — not a credited shoot-down) but recorded as a `Kill` shot, so the kill events and
      the kill records diverged (`The_Outcome_Accounts_For_Every_Aircraft`'s agreement held
      only while no mission kill landed in the battle it measures). `DamageOutcome` (None /
      Shootdown / MissionKill) now routes the recorders: a Shootdown records `Kill`, a
      mission kill or wound `Hit`; the ground/ship paths keep their bool semantics.
      Record-only and proven neutral — RNG-identical draws, untouched event stream,
      observer-only records, and the dead-weapon guard counts Kill + Hit alike. The
      consequence is the honest-lower Pk (a mission kill is a crash, not a shoot-down),
      which the mid-epoch pins carry. The pins re-derived from the runs (never hand-edited):
      golden `0d9478ef…37cbe` → `a4591039…8c11` (every maneuver turn moves the battle; the
      accounting fix is golden-neutral by construction — verified by identical fingerprint
      via a temporary probe); DefenderPolicy 6 of 12 rows move (**AIM-120D tail 25 km
      `Miss` → `Kill`** — the fidelity win the fix exists for: the tail-chase defender
      eases its Notch inside tolerance instead of riding the 13 g ceiling into a blackout;
      gate verdicts unchanged, agreement holds 8/12); the twitch meter re-pinned (every
      axis improves or holds); `MatrixPins` re-derived at both cadences (the guard sets
      turn over on four of five legs — F16vMig29's R-27 trip retires as its mission kills
      reclassify to Hits while three trips open below their floors; F22vSu35 opens five;
      the naval leg turns fully clean at the subset and gains the ship SAM's trip at
      nightly; the F-16's AIM-120D anchor re-opens at 0.08863 and its TTFK anchor trips at
      394.4 s). **The mutation check's zero-motor assertion re-derives with the unit** —
      measured, not assumed: the G-capped geometry keeps the merge from closing as tightly,
      so the point-blank window a coasting (zero-motor) missile needs never opens (the
      no-escape envelope collapses below the 500 m arming floor) — the probe fires **0
      missiles at 100 seeds where HEAD fired 18** (AIM-120D 2, AIM-9X 5, R-27 2, R-73 9;
      all four dead-weapon guards tripped there), and the mutated matrix's 7 failing checks
      now carry **four never-fired Pk checks** instead of guards (the guard skips
      `Shots == 0` by design). The assertion now accepts missile-specific evidence in
      either shape (a never-fired Pk or a dead-weapon guard) — band-agnostic and
      discriminating as the geometry moves; the mutation itself is unchanged. Both
      cadences' matrices 5/5 green (100-seed 29m 18s, 20-seed 6m 8s); the Nightly legs
      green (the re-derived mutation check + the halved motor + the high-altitude BVR leg);
      fast suite 1,697 green, build 0 warnings. The chronicled record:
      validation-history.md's residual-G-LOC section.

- [x] **Missile guidance: the acquisition transient — the seeded midcourse handoff, the
      two-point velocity init, and the one-tick steer hold** (2026-12-16, code `3f71dd2`).
      The Track B hand-flight fault — a missile that visibly veered one way then the other
      and flew past the player — traced to the seeker's cold re-acquisition: a cold Kalman
      track's first fix carries position only, the velocity channel zero, and the PN law's
      `N·V_c/dist` gain amplifies that error into a large wrong-way command, worst at close
      range (tracer: a 395 m/s velocity error at 311 m → a 3729 m/s² command, a 50 g slam
      that bled the missile 727 → 514 m/s, flipped the turn sign, and left it crossing at
      21–33 m against an 18 m fuse). Three elements, all in the seeker's own track:
      `KalmanTrack.Seed` hands the midcourse estimate to the reacquired track at its own time
      base (the filter's own `Predict` crosses the estimate→acquire gap exactly once —
      caller-side extrapolation double-counted it; a freshness gate keeps the cold re-acquire
      across a decoy gap); the second cold fix fills the velocity by two-point finite
      difference (what a real cold seeker does, the covariance carrying the differentiation
      noise); and `HasVelocityEstimate` holds the steer one tick on a cold first fix rather
      than feed the law a zero-velocity estimate. Acquisition velocity-error spikes fall from
      the 451–495 m/s band to the 14–64 m/s noise band. The pins re-derived from the runs
      (never hand-edited): golden `0d9478ef…37cbe`; the weapon canary bound 17 → 19.5 m (the
      fix's honest flyout is looser than the defect's lucky starved-velocity artifact on the
      canary's straight-and-level geometry — worst 18.5 m, still inside the 25 m fuse);
      DefenderPolicy 4 of 12 rows move (the fidelity win: the AIM-120D head-on 25 km shot no
      longer bleeds out — `OutOfEnergy` → `Miss`/reached; agreement 9/12 → 8/12); the twitch
      meter re-pinned (every axis improves or holds vs F2/F3 — the transient-shaped threat
      geometry is gone); `MatrixPins` re-derived at both cadences (F16vMig29 gains the
      R-73/R-27 trips, F22vSu35 the AIM-9X/R-77 subset trips, the ship-SAM anchor re-opens at
      the subset). +2 `KalmanTrack` tests; the fast suite 1,697 green, build 0 warnings. The
      chronicled record: validation-history.md's acquisition-transient section.

- [x] **The M-press scaffolding comes out: crash capture + guards removed now the span is
      hand-verified — the two audio contract guards stay** (2026-12-16, code `847c3c3`). The
      dual-4K span works (hand-verified: the second 4K display carrying the 3D picture beside
      the HUD), so the crash hunt's scaffolding goes per the plan's "remove both once the fault
      is fully fixed and hand-verified": `CrashCapture.cs` (the file, the `Program.cs` hooks,
      the per-frame state line, the `tv-span:` stamp), the TV-path guards (`ActivateTvMode`'s
      span rollback, `RestoreSingleScreenQuiet`, the topology poll's catch, the `DrawSplitView`
      crash-loop guard — back to the direct calls they wrapped; the fault that motivated them,
      the Reach profile's 4096 ceiling, is fixed at the root by HiDef), `WriteTvSpanDiag` +
      `tv-span-diag.txt`, and `View3D`'s diagnostics writer + `view3d-diag.txt` (the
      black-terrain flight's confirmation landed two iterations ago — colored vertex samples,
      screenshot-graded terrain/sky/fog). **The one deviation, flagged:** the two *audio*
      guards stay — `AudioEndpointSource.EnumerateRenderEndpoints` and `CockpitAudio.Start`'s
      Play guard. They are not crash-hunt scaffolding: they keep the class's own documented
      contract ("failures here are quiet by contract" / "a silent flight, not a crash") that
      the pre-hunt code did not keep — a device-manager or WASAPI refusal would take the
      flight down. Their crash-hunt comments are cleaned to plain contract language.
      `MonitorSource`'s guard (pure scaffolding, no contract behind it) goes with the rest.
      What stays: HiDef (the root fix), the size-aware MSAA (the insurance — the span rides
      single-sampled), the TV-mode machine itself. No Core code moves — the golden holds by
      construction. Build 0 warnings; fast suite green (1,695).

- [x] **The M-press crash's root cause: MonoGame's default Reach profile caps the back buffer at
      4096 — the dual-monitor span does not fit; HiDef raises the ceiling to 16384**
      (2026-12-16, code `2f7bfb3`). The size-aware MSAA fix moved the failure — and that was
      the answer. The second `cockpit-crash.txt` arrived at `Factory.CreateSwapChain` (the
      rebuild path) instead of the first capture's `ResizeBuffers` (the in-place path): the
      `36a7dff` fix worked mechanically (the span's back buffer exceeded the threshold, the
      sample description dropped to 1×, MonoGame disposed the old chain and rebuilt) — and the
      rebuild was refused too, `E_INVALIDARG` again. One wall, two API calls: not the MSAA
      count — the back buffer's *width*. The cause, verified in the MonoGame 3.8.x source:
      `GraphicsDeviceManager` defaults to `GraphicsProfile.Reach` — the app never set a profile
      — and Reach builds the D3D11 device at feature level 9_3 ("first try the highest
      supported 9_X"), whose 2D-texture ceiling is 4096 per side and a swap chain's back
      buffer *is* a texture. The single-screen 1600×900 fits under it (which is why only M
      ever broke); the dual-monitor span — 4388×1234 virtualized, or 7680×2160 physical at
      the reporter's two-4K 175% topology — does not, at any sample count. The community's
      "mg 3.6 crashes over 4096px" thread is the same `E_INVALIDARG` on the same stack, fixed
      the same way. The fix: `GraphicsProfile.HiDef` → feature level 11_0 (10_1/10_0
      fallback) → 16384 ceiling; nothing in the renderer is profile-specific (BasicEffect +
      vertex buffers work on both), so this only raises the ceiling. The size-aware MSAA stays
      as conservative insurance for the huge span surface: the span rides single-sampled, and
      AA-on-span is a one-constant follow-up once the span is verified up. Also
      `tv-span-diag.txt` — written before `ApplyChanges` on every span attempt (never on the
      catch path, so the outcome cannot color it): the displays as the OS reports them (their
      bounds also reveal DPI virtualization), the plan, the requested back buffer, the window's
      state, the device's profile, the adapter's name. (The last capture's state line was in
      the per-frame format and carried `backbuffer=1584x861` — a value no code path sets —
      despite line numbers matching the stamped build; the diag file makes the next flight's
      data trustworthy regardless.) Build 0 warnings; fast suite green (1,695). No Core code
      moves — the golden holds by construction.

- [x] **The M-press crash, diagnosed: the dual-4K span exceeds the driver's MSAA ceiling — the
      span rides single-sampled** (2026-12-16, code `36a7dff`). The capture build's
      `cockpit-crash.txt` arrived with the fault pinned: `E_INVALIDARG` from
      `SwapChain.ResizeBuffers` via `GraphicsDeviceManager.ApplyChanges` → `ApplyTvLayout`.
      Verified against the MonoGame 3.8.x source: MSAA rides the swap chain's sample description
      (the back buffer *is* the multisampled surface), `CreateSizeDependentResources` clamps the
      count by quality level only — no size protection anywhere — and `ResizeBuffers` keeps the
      existing description. The reporter's topology (two 3840×2160 at 175%, second one left) spans
      the back buffer to 7680×2160 physical — or ~4388×1234 when DPI virtualization kicks in
      (MonoGame's WinForms platform sets no DPI awareness, and neither does the app) — either width
      past the 4096-per-side ceiling drivers place on multisampled surfaces. Single-screen 1600×900
      is far under it — which is why only M ever broke. The fix keys the existing
      `PreparingDeviceSettings` override on size: 4× while both dimensions fit `MsaaMaxDimension`
      (4096), 0 beyond. The toggle is safe on MonoGame's own mechanics (verified in source): when
      the sample description changes, `CreateSizeDependentResources` disposes the old chain and
      rebuilds — the span comes up single-sampled, the way back to 1600×900 restores the 4× chain;
      the device-resident resources (vertex buffers, textures, the batch, the effects) survive both
      ways. Trade-off, documented: no MSAA on the TV picture — the alternative is no span at all.
      The guard's catch now stamps the span's requested dimensions into the state line before the
      capture writes it (the per-frame snapshot predated the press). The capture + guards stay for
      one confirmation flight. Build 0 warnings; fast suite green (1,695). No Core code moves.

- [x] **The M-press crash: a crash capture + guards on every fragile site of the TV-mode path**
      (2026-12-16, code `ff9696d`). "The windows ui is crashing when I press M" — the TV-mode
      toggle, the app's most invasive operation (borderless window placement across both
      monitors, swap-chain resize, audio re-resolution), with no crash capture anywhere: an
      exception on the path killed the process with no trace. The diag-build pattern again —
      measurement + defensive fix in one flight. **Measurement** (`CrashCapture` + `Program.cs`):
      `cockpit-crash.txt` beside the exe — the exception, its full stack + inner chain, plus a
      one-line state snapshot the game refreshes every frame (TV active, planned layout, window
      position, borderless flag, back-buffer size); both escape routes land in it (the AppDomain
      hook for background threads, Main's catch for everything else — the rethrow keeps the exit
      behaviour). **Guards** (the failure sites a static read of the M path exposed): the span
      itself (`ActivateTvMode` rolls the mode back on refusal — deactivate, restore the V-toggle
      state, restore the window best-effort — and the HUD says why); the same window-geometry
      surface in `DeactivateTvMode` + the topology poll (`RestoreSingleScreenQuiet` + a catch
      around the re-plan); `DrawSplitView` (a split frame the platform refuses must not
      crash-loop — capture, drop the mode, notice); `AudioEndpointSource.EnumerateRenderEndpoints`
      — the class doc promised "failures here are quiet by contract" but the code didn't keep it,
      and this call rides the M path **unguarded** (the TV endpoint hint) — it now reads as "no
      endpoints" on a device-manager refusal; `CockpitAudio.Start` — `WasapiOut.Play` sat outside
      the guarded region (a device dying between init and play); `MonitorSource.EnumerateDisplays`
      — an OS refusal reads as "no displays" (the single-monitor fallback keeps the window). The
      guards downgrade to a notice, not a fix: whichever site actually throws on the reporter's
      topology, the next press either survives (HUD explaining) or leaves `cockpit-crash.txt` for
      the diagnosis. Removed once the crash is diagnosed. No Core code moves — the golden holds by
      construction. Build 0 warnings; fast suite green (1,695).

- [x] **The chase camera closes in — the jet was a dot because the slot AND the follow lag both
      stacked up at speed** (2026-12-16, code `95dc391`). "Can we move the camera closer in chase
      view, the jet is barely visible" — and the math says two factors stack at cruise: the slot
      itself (55 + 0.18·v ≈ 100 m astern at 250 m/s) **and** the exponential follow's
      steady-state lag — a 3/s follower trails a target moving at v by v/stiffness ≈ 83 m in
      straight flight. The effective gap was ~180 m, where the 13.6 m wingspan reads ~4° — ~5%
      of the frame. The tuning (shared `ChaseCamera`; the only production consumer is the Windows
      cockpit): stiffness 3 → 6/s (the lag halves to ~42 m; 1/6 s time constant still reads
      smooth), back-off 55 + 0.18·v → 20 + 0.055·v (~34 m at cruise), up 12 + 0.045·v →
      6.5 + 0.016·v (~10.5 m — a low skim over the lagoon; the 8 m ground clearance still lifts
      it over terrain), lead 0.30 → 0.15·v (~37.5 m — the jet stays framed instead of sitting
      below a far look-at point). Effective cruise gap ~75 m: the jet reads ~2.4× larger (~11%
      of frame width vs ~5%). Tests re-pinned to the new numbers (seven sites; the qualitative
      contract unchanged). No Core code moves — the golden holds by construction. Build 0
      warnings; fast suite green (1,695).

- [x] **The all-blue picture was the fog knee, not the renderer — the patch now centers on the
      camera and the haze completes at the far plane** (2026-12-16, code `7333f81`). The flight
      after the iteration-3 fix showed the renderer working — the gradient dome on screen at
      last, the terrain drawing — but "everything seems to be a shade of blue". Not a rendering
      fault: the first true eye-grading of B3's knob. The jet spawns at 8 km altitude and the
      camera looks near-horizontal, so the ground the frame shows is 20–30+ km away — while the
      fog completed at the patch's half-extent (24 km): every visible vertex came out 70–100%
      sky color, the olive lowland (72.8% of the spawn patch) and the lagoon's blue blended into
      the sky before reaching the eye, and the lagoon is flat (−6.7 .. 232.5 m over the patch) —
      no relief to punch through the haze. Fixed: `PatchCells` 48 → 80 (the patch is 80 km wide,
      its half-extent — and the derived `FogFarM` — 40 km, exactly the far plane; the squared
      knee stays, so 8–25 km reads at fog 0.04–0.39, the horizon stays hazy, and the rim sits
      exactly at the clip plane: fully hazed, never a seam, in any direction), and the patch
      **centers on the camera** (the corner anchor left the south-west quadrant empty — flying
      that way the ground vanished at the camera). The diagnostics' vertex samples derive from
      `PatchCells` now (nine spread points). Note for the next flight: the spawn sits deep in
      the lagoon — the nearest ≥ 1500 m terrain is 95.7 km off, the nearest > 300 m terrain
      48 km — so the snow knob grades on the flight toward the Alps, not from the ramp.
      Windows-side only — no Core code moves, the golden holds by construction. Build 0
      warnings; fast suite green (1,695).

- [x] **The black terrain was `LerpColor`'s truncation, the missing sky the buffers never
      uploaded — the diagnostics file proved both, CPU-side** (2026-12-16, code `2507d3b`).
      The flight the diagnostic build (`6a54086`) was shipped for returned the file that
      settled it — and overturned the GPU-side theory: every sampled terrain vertex read
      color `(0,0,0)` while its normal and the shader's sun term (dotL 0.77) verified
      healthy; the GPU was faithfully drawing black data. Two CPU-side bugs, both in
      `View3D`: (1) **`LerpColor` truncated its own result** — it lerped through `Vector3`
      (`Color.ToVector3` normalizes to 0–1) and cast the 0–1 components back to byte, so
      every call truncated to `(0,0,0)`: the terrain's water + snow (B5), the fog's sky
      target (`SkyAt`, B3/B4), and the dome's gradient were all downstream of that first
      lerp. Fixed to a byte-space lerp — the shared palette's own truncating arithmetic —
      and the previous build's bake comes out with it (the fault was never GPU-side: the
      jet/darts/interior ride the same lit rig in the same flight and were never reported
      black; B1's design stands — the terrain draws on the lit rig again). (2) **The sky
      dome + sun disk buffers were never uploaded** — `BuildSkyDome`/`BuildSunDisk` fill
      the CPU arrays, but no `SetData` reached the GPU buffers: they stayed zeroed, every
      vertex sat at the origin, the triangles degenerated into nothing. The "sky" of every
      flight since B4 was the flat clear color — exactly what the reports described ("sky
      and no terrain", "sky is just blue": flat, no gradient, no sun disk). Both builders
      now `SetData`. The diagnostics stay for one confirmation flight (the vertex samples
      should now read colored), then come out. Windows-side only — no Core code moves, the
      golden holds by construction. Build 0 warnings; fast suite green (1,695).

- [x] **The black-terrain flight: the rig bakes into the vertex colors + a
      diagnostics file — the measurement and the fix candidate in one flight**
      (2026-12-16, code `6a54086`). The Track B hand-verification flight over
      venice-lagoon reported the terrain rendering black (the sky "just blue").
      The CPU-side chain verifies clean, twice over: an offline repro of
      `EnsureTerrain`'s vertex math plus BasicEffect's lighting math over the
      real map computes all 2,401 patch vertices sun-lit (dotL 0.71–0.80,
      luminance 130–200/255, zero black vertices); the decompiled 3.8.6.1
      confirms the ambient fold (`AmbientLightColor` reaches the shader via
      `EmissiveColor` = ambient × materialDiffuse) and the light convention
      (`dotL = -Direction · N`, flat ground +0.77); the D3D11 input layout is
      derived purely from the vertex buffer's declaration. The fault, if any,
      lives GPU-side — unobservable from this host. The diagnostic build ships
      both halves: **the bake** (`EnsureTerrain` folds the rig's sun + ambient
      into the terrain's vertex colors — albedo × clamp(ambient + sun ×
      max(0, N·sun), 0, 1), the shader's own math; the terrain draws on the
      unlit effect in both views; device-independent, and if the rig was healthy
      the picture is visually identical — the same numbers, the faint sheen
      drops) and **the diagnostics** (`view3d-diag.txt` beside the exe, one block
      per view on its first frame: the terrain type — FlatTerrain = the
      pre-venice-lagoon build, HeightmapTerrain = the current one — the patch's
      height range, the device + MSAA, both effects as configured, and eight
      spread terrain vertices with the shader's own dotL; removed once the fault
      is diagnosed). Windows-side only — no Core code moves, the golden holds by
      construction. Build 0 warnings; fast suite green (1,695).

- [x] **The cockpit flies venice-lagoon: the "no terrain" flight was the flat map,
      not the renderer** (2026-12-16, code `7484146`). The Track B hand-verification
      flight over the default Modern battle showed sky and no terrain — and the
      diagnosis is no fault in the renderer at all: the Modern scenario's area is the
      flat prototype terrain (`BattleArea.ForEra` → `FlatTerrain`, every cell at sea
      level), which B5's water rule (h ≤ 0 → water) paints as one uniform sheet with
      no relief to see; the Windows cockpit had no map loading at all, though the
      plan's B6 checklist names a heightmap map ("terrain character visible on a
      heightmap map"). `CockpitScenario` now loads `data/maps/venice-lagoon.json`
      (the B5 showcase: lagoon water under the Alps' snow caps) and applies it with
      `Scenario.WithArea` — the terminal's `--map` call (placements scale
      proportionally; the missile catalog rides through `WithArea`). The map is
      400×400 km — the modern era box's own size — so the battle's placements scale
      1:1 and its geometry is unchanged; the player squadron's placement scales to
      the loaded area the same way. Windows-side only — no Core code moves, the
      golden holds by construction; the combination smoke-ran end-to-end (modern ×
      venice-lagoon, 2,000 ticks). The clouds the flight also missed are by design —
      the sky is the gradient dome + the sun disk; no cloud system exists in any
      track. Build 0 warnings; fast suite green (1,695).

- [x] **The flight-behavior arc — the TacView replay's four symptoms, measured to their
      source and fixed where they live** (2026-12-15/16, code `bbc9e98`). The user's
      replay of the `modern` scenario named four flight behaviors that did not read
      right: post-contact oscillation (the waggle), few BVR shots, high-yoyo stubs that
      never climbed, and pre-merge energy bleed. The arc's discipline (L5): instrument
      before fixing, measure first, fix second — and F4/F5 (the escalation legs) were
      *not needed*, decided on measurement. (The arc's F-numbers are its own; the plan's
      Track F — the endgame program — is a separate, completed one.) **F1 — the
      launch-gate telemetry** (`8d458be` + the tally fix `86bfb92`): the "few BVR shots"
      question answered with data — every refused missile attempt now names the gate
      that refused it (a pure observer side-channel: no events, no ACMI record, no RNG
      draw, the golden proven unmoved; the first run's empty-rack entries were masking
      the distribution — the corrected tally names the longest-range *loaded*
      candidate's first fail). The measured modern-battle distribution: AlreadyEngaged
      4,452 (the data-link deconfliction reserving a target while a mate's missile flies
      — the largest gate, by design), NoEscape 4,382 (the two-body envelope), Aspect
      3,397, TrackQuality 2,728, IrLockRange 1,614, NotCarried 900 — physics and
      doctrine, not a mis-wired gate; no gate fix needed, the diagnosis closed. **F2 —
      the evasion hysteresis** (the waggle): two mechanisms at the source. The F-pole
      selector now reads the stub's own exit threshold (`airspeed > StallSpeed * 1.5`):
      a fast jet that cannot out-turn the missile flies **Break** — the geometric exit
      (the reference swings 90° around the nose, or the range opens), never a
      LowYoYo/UnloadedExtension stub that ends on its first check — while a slow jet
      keeps the energy dive (the dive is already at its goal for a jet that slow); plus
      a pilot-level **flap guard** (a maneuver that ends within 1.5× its minimum hold is
      a stub — the same kind is refused for `Tuning.Pilot.FlapCooldownSeconds` = 3.0 s;
      a different kind is never refused, a running maneuver is never interrupted, and
      the evasion's hard-break fallback — not a maneuver — is never gated, so the
      defense stays alive on the refused ticks). **F3 — the yo-yo power realism** (the
      stubs + the bleed): the climb-shed selections now ask whether the jet can hold a
      real climb at the power the up-leg flies — `FlightModel.ClimbAuthority` (the
      bit-exact wings-level mirror of `Step`'s energy block) at 0.5 military throttle,
      no AB (the YoYo law's setting), gated at `Tuning.Pilot.YoYoClimbAuthorityFloor` =
      0.10 (≈6° sustained climb). Measured over the whole 36-airframe catalog: **no
      airframe holds a meaningful climb in the merge-speed band at half throttle** (the
      authority is negative for every jet at 0.8+ MaxSpeed — the measured floor is
      −0.1…−4), so the gate binds exactly where the stub pathology lives: DoEngage's
      HighYoYo merge climb falls through to the plain converging intercept, the evasion
      fast-branch's HighYoYoDefense/Pitchback fall through to the scissors family
      (FlatScissors high / RollingScissors mid). The jet no longer picks a climb it
      cannot physically hold — the flat glide that bleeds the speed the maneuver exists
      to manage. **The measured battle (the modern scenario, the default seed):**
      LowYoYo starts 161 → 11, HighYoYo 8 → 0, Break 36 → 129, UnloadedExtension 20 → 6;
      the consecutive same-kind LowYoYo runs — the stub cycle's signature — fall 28 → 1
      with the max run 14 → 2 (the flapcheck over the ACMI event stream); the battle
      resolves 27:13 → 23:13 (17 → 14 kills, Red wiped — the faster WVR convergence).
      **F4/F5 decided not needed:** the stub mechanism is measurably dead; the twitch
      meter's residual (+4% CRR) attributes to Break-boundary reversals and the faster
      convergence, not to any surviving stub — documented in the meter's re-pin, no new
      mechanism built. **The epoch close (the nineteenth band re-derivation):** the
      golden re-pinned (`df14dcf9…` → `078082f1…` — every merge, every evade selection,
      every maneuver start/stop moves; intended and deterministic, neither change
      touches the RNG: the flap guard is timer arithmetic, the gate pure arithmetic over
      existing state); the matrix pins re-derived at both cadences from the runs' found
      sets (at the 100-seed authority the guard sets are empty on all five legs — the
      R-27's dead-weapon trip stays retired on its second kill (2/752) — and the
      failing-anchor set is decision point 2's nine known-gap canaries: the epoch
      re-opens the F-22's AIM-9X (0.1188 → 0.07007 — a documented dynamics coupling, the
      set growing back eight → nine) while the naval leg's ship SAM closes at both
      cadences (0.04709 ∈ [0.009, 0.057]); at the 20-seed subset the F-16 leg carries
      only the R-27 dead-weapon trip (147 shots, 0 damaging hits — dead at the subset
      only), the F-22 leg only the R-73's low-count Pk swing (4/255, 0.01569 — 1.4% over
      the re-derived ceiling), the naval leg two marginal sampling trips (the Red kill
      rate 3.7 vs 3.672, 0.8% over; the SAM Pk 0.05679 vs 0.05651, 0.5% over), and the
      WWII / SEAD legs are clean); the bands re-center ±20% character-preserving on all
      five legs — the two stale-band guards that tripped (the F-16's R-27 Pk over its
      ceiling, the F-22's AIM-9X Pk under its floor) are legitimate dynamics moves the
      re-centering absorbs, and the SEAD leg's bands stand byte-identical (the arc never
      reaches stand-off suppression); the twitch meter re-pinned on five axes with each
      move's measured cause (loosened: CRR 12.75 → 14.0 — the Break-boundary reversals;
      target switches 0.08 → 0.10 — the same; G-LOC 25.0 → 31.0 — the hard-break flying
      is g-heavy, 28.97/100 aircraft-min; tightened: toggles 13.5 → 12.0 and setpoint
      jitter 8,900 → 6,800 — the geometric exit is smoother than the stub flap, measured
      11.47/min and 6,464 m/s; saturation/transitions/lead jitter held). The manual seam
      untouched, the deliberate aggression unshaped, the RNG stream sacred. **The arc's
      last gate is the user's:** the hand-verification flight on real Windows hardware.
      Details: the validation-history chronicle + status.md's arc paragraph + the
      tuning-knobs entries.

- [x] **Display units: the cockpits speak feet + knots** (2026-12-15). The US/NATO
      pilot reads feet and knots, so every display surface switched — **the internals
      did not**: the sim core and the data catalog stay SI end to end (meters, m/s —
      the whole 36-aircraft/30-missile JSON catalog speaks it), the golden is untouched
      (no sim code moves), and the conversion happens at the display boundary the way a
      real PFD converts from the bus. The shared `HudUnits` (Frontend.Shared) owns the
      derivation both cockpit frontends ride — the exact definitions (1 ft = 0.3048 m,
      1 kt = 1852 m / 3600 s), the instrument readouts' rounding (the 10 ft altimeter
      step, whole knots), and the Mach derivation from the flight model's own
      `SpeedOfSound` (not drawn by HUD v1 — the real cockpits put Mach on the MFDs,
      which carry no text). The Windows HUD's tapes now tick in feet/knots (the physical
      span unchanged: 200 ft minor / 1000 ft labels, 20 kt minor / 100 kt labels) with
      the readout boxes at 10 ft / whole knots; the terminal's squadron line and summary
      sample print `kt`/`ft` (its own `DisplayUnits` copy — it references Core only);
      the web viewer's entity tooltip prints ft/kt. The web scenario editor keeps meters
      (an authoring surface — the data catalog is SI). Pinned by `HudUnitsTests`; the
      frame tests still pin the SI readings (the frame is unchanged).

- [x] **P5 — the pilot-smoothing epoch boundary: the eighteenth band re-derivation +
      the twitch-fix arc's close** (2026-12-15, code `f5b4b84`). The review plan's fourth *epoch boundary*
      (decision point 1's rule) and the close of the twitch-fix arc
      (`docs/pilot-smoothing-plan.md`): the user's report *"the AI pilot still seems very
      twitchy"* + the G-LOC frequency question turned out to be one root chain, and the arc
      fixed it layer by layer — **P0** (`64538a5`) the twitch meter (the observer that
      pinned the baseline: CRR 58.28, saturation 22.1%, toggles 26.3/min, transitions
      1.04/min, lead jitter 90,006 m/s, G-LOC 54.1/100 aircraft-min), **P1** (`6b41465`)
      the dt-aware track filter (`Tuning.Tracking`: position τ 0.4 s / velocity τ 1.5 s —
      CRR −45%), **P2** (`4ed9f02`) the control shaping (`PilotControlShaper` — deadband +
      retuned P gains with derivative damping + command slew + throttle latch), **P3**
      (`975893b`) the setpoint stabilization (the intercept solution rides a per-pilot
      first-order low-pass, τ 0.75 s — CRR −60% cumulative), **P6** (`ab6d84c`) the G-aware
      flight (the T3.1a physiology's behavior layer — moderation ramp + G cap,
      skill-scaled anticipation, the sustained-commit gate, the deliberate recovery, the
      post-blackout cautious window — **G-LOC −54%**, the first sustained elimination
      path), and **P4** (decision hysteresis) **measured-untriggered** (`ae504b5` — the
      instrumentation + probe evidence; the committed target reads 0.073
      switches/aircraft-min, no mechanism landed; its fast-suite re-pin rode `85ca38f`).
      The meter's spine across the arc: CRR 58.28 → 12.62 (−78%), saturation 22.1% → 9.0%,
      G-LOC 54.1 → 23.56 per 100 aircraft-min, lead jitter 90,006 → 39,602 m/s. The golden
      moved with each behavior-changing unit and stands at P6's `df14dcf9…`; **P5 moves it
      no further — behavior-preserving by construction** (the measurement layer only: the
      bands + the pins + the fixtures; no tick path, no RNG draw, no sim code). **The
      re-measurement (100 seeds — D3's authority):** the smoothed pilots fly slightly less
      effective intercepts (the budget the plan named): the F-16's edge 4.23 → 3.7, the
      F-22's 4.03 → 3.59, the WWII dogfight's 1.74 → 1.39 (the stable gun platform lifts
      the gun Pk 0.00116 → 0.00141), the SEAD landings 286 → 600 (the fuel economy lets
      the dry-wing RTB complete), the naval leg keeps its one-hull-per-battle character
      (the ship SAM 334 → 322, Pk 0.0545 → 0.0514). **The epoch's two headlines:** the
      R-27's first kill (1/735 — its 0 baseline goes non-zero for the first time, retiring
      the 0-baseline fixed-ceiling exception: the 0 floor stays, the ceiling re-centers to
      0.001633) and the F-22's AIM-9X ≥0.1 anchor closing (0.05798 → 0.1188 — 91/766; the
      first known-gap closure since decision point 2, the known-gap set nine → eight). The
      bands re-center ±20% character-preserving on every leg (the eighteenth re-derivation;
      the four stale-band guard failures against the old bands are all legitimate moves the
      re-centering absorbs), and both cadences' pins re-pin from the runs' found sets
      (never hand-edited — at 100 seeds the guard set is empty on all five legs; the
      20-seed subset carries the sampling residuals, commentary included). The mutation
      checks stay loud (the zeroed motor trips the dead-weapon guard, the halved motor
      trips the Pk bands — structural assertions). **The epoch's last gate is the user's:**
      the hand-verification flight on real Windows hardware (chase + cockpit + TV) — the
      twitch is a *felt* property; the close-out's full nightly runs via `workflow_dispatch`
      on origin. Details: the validation.md epoch update + the validation-history chronicle
      + the plan's status block.
- [x] **Track B follow-up — the 3D view's sky draws apply their pass (hand-verification crash)** (2026-12-15).
      The first flight of Track B's hand-verification: switching to the 3D view (V) — or to
      the cockpit (F) — crashed the app immediately, on both. B4's sky blocks were the only
      draws in `View3D` that set the effect's matrices without calling `pass.Apply()` — and
      `Apply()` is what binds the effect's shaders (BasicEffect pushes its matrices there
      too). Without it the device kept the previous frame's shader bound — the HUD's sprite
      shader on the first 3D frame, B1's lit rig from the second on — while the sky/sun
      buffers carry no normals: MonoGame derives the D3D11 input layout at draw time from
      (current vertex shader, current vertex buffer), the signature mismatch fails
      `D3D11CreateInputLayout` (E_INVALIDARG), and MonoGame's `InvalidOperationException`
      ("the current vertex declaration does not include all the elements required by the
      current vertex shader" — read off the shipped 3.8.6.1 assembly) was unhandled. Fixed
      `bcba061`: every draw applies its effect's pass (the sun re-applies after its World
      change, the pattern W6's cockpit already uses); even without the crash the missing
      Apply would have drawn the dome + disk under stale matrices. Build 0 warnings; fast
      suite 1,639 green. Frontend-only; no Core code touched.
- [x] **Track B — cockpit graphics: tier 1 lighting + atmosphere (B1–B6)** (2026-12-15).
      The cockpit-realism plan's second track (`docs/cockpit-realism-plan.md`, B1–B5 landed
      `9fe5ed2` / `1cc2369` / `ed3e75e` / `831cae1` / `7412905`, B6 = the docs). The 3D
      picture read flat — unlit vertex colors, hard edges, no atmosphere — and the fix stayed
      renderer-internal (`View3D` + the MSAA handler in `CockpitGame`): **B1** moved the
      buffers to `VertexPositionColorNormal` under one `DirectionalLight0` sun + a sky
      ambient (BasicEffect carries only directional lights — no point light, verified against
      the shipped assembly — so the cockpit's "light at the eye" became the ambient fill),
      real normals replacing the baked fake shade, tracers/MFD screens/HUD glass keeping
      their look on a second unlit effect; **B2** asked the back buffer for 4× MSAA through
      the manager's `PreparingDeviceSettings` override (the device clamps; the swap chain
      resizes in place, so the TV toggle needs no rebuild hook — D4); **B3** baked
      camera-anchored fog into the vertex colors (the squared knee over the patch's
      half-extent — and it fixed an inherited W4 fault honestly: the old edge fade measured
      from the patch center while the camera rides the patch corner, inverting the fog);
      **B4** added a gradient sky dome + a sun disk (the fog now targets the dome's own color
      at each object's elevation, so a fully hazed object matches the sky behind it); **B5**
      gave the terrain water + snow (D5(a): a Windows-side modulation over the shared palette
      — `TerrainPalette` + the web viewer untouched, pins intact). The hand-verification's
      first flight caught B4's crash (the entry above — fixed `bcba061`); the full picture
      grading is the user's. Frontend-only throughout; no Core code touched, the golden holds
      by construction. Build 0 warnings; fast suite green per unit.
- [x] **Track A follow-up — the slower prop chug (hand-verification)** (2026-12-14).
      Third piece of flight feedback: the prop noise cycle read too fast. The chop was baked
      at 12 Hz and the bridge's rate scaling (0.85→1.35) put the perceived chug at 10.2→16.2 Hz —
      a fast flutter where a piston engine's putt-putt reads slower and heavier. `PropChopHz`
      12→8 (whole cycles per second, so the loop + envelope stay seamless; perceived range now
      6.8→10.8 Hz). The chop pin is unchanged in shape (the 20 ms window still sits well inside
      one ~125 ms period); re-measured: swing 4.96→5.00×, low-band 0.89 unchanged. Build 0
      warnings; Frontend.Shared 247 green. Frontend-only; no Core code touched.
- [x] **Track A follow-up — the throaty prop bed (hand-verification)** (2026-12-14).
      Second piece of flight feedback: the props "should sound more throaty". The bed was a
      fairly clean 100 Hz drone + noise; throatiness lives in the exhaust's low-mids. Recipe
      (every harmonic stays whole cycles per second — loopability + the chop envelope untouched):
      a **200/300 Hz throat** (the 2nd/3rd harmonics) joins the body (rebalanced: sub 0.28, saw
      0.40, triangle 0.24, throat 0.18 + 0.10, body weight 0.6→0.55); the **exhaust rasp doubles**
      (weight 0.10→0.20) with its low-pass dropped 900→600 Hz (rasp, not hiss); the chop noise
      rides 0.35→0.40. The 12 Hz putt-putt envelope is unchanged. Pins re-measured: chop swing
      4.87→4.96×, low-band fraction 0.90→0.89 (the rasp's weight is the point — still far above
      the 0.6 pin); determinism/seed/length/audibility unchanged. Build 0 warnings;
      Frontend.Shared 247 green. Frontend-only; no Core code touched.
- [x] **Track A follow-up — de-chugging the jet bed (hand-verification iteration 1)** (2026-12-14).
      The first hand-verification on real hardware caught two character faults: the jet bed
      "sounds like a choo choo train", plus "a high pitch that didn't seem to belong". Both
      turned out to be structural, not balance:
      **(1) The chug — periodic amplitude dips in the looped beds.** The wind layer (W3, untouched
      by Track A) still looped with fade-to-zero edges: every loop dropped the hiss toward
      silence (measured: quietest 10 ms window at 54% of the middle window's level) — a ~2 Hz
      periodic dropout, a textbook chuff. Measurement also exposed a sibling defect in the shared
      `LoopedNoise` crossfade: blending two independent noise realizations halves the power at
      w=0.5, so every noise bed carried a once-per-loop amplitude dip in its fade region. Fixes:
      `LoopedNoise`'s crossfade is now **power-preserving** (the blend is divided by its own RMS
      factor), and `Wind` is rebuilt on it (RC-derived 2 kHz cutoff — sample-rate-consistent,
      unlike the old fixed-alpha filter); the roar's periodic 4 Hz sine undulation (±18%) is
      replaced by an **aperiodic noise-driven wander** (2 Hz-lowpassed noise mapped to ±6% —
      nothing regular for the ear to lock onto), and the roar's low-pass now actually applies the
      two cascaded poles its comment always promised. The fade-to-zero helper `ApplyEdgeFade` is
      deleted — it's a demonstrated defect for loops, and the iOS bridge shouldn't inherit it.
      **(2) The high pitch — the whine layer too prominent.** A clean ~2 kHz tone spooling to
      ~3.2 kHz at gain 0.56 — a co-lead where a real turbine whine is a faint character under the
      roar. The bridge demotes it: gain curve 0.03→0.22 (was 0.06→0.56), base 1.6 kHz (was 2 kHz —
      the spool peaks ~2.6 kHz at power instead of ~3.2 kHz). The synth's neutral 2 kHz default is
      untouched (the "not a WWII hum" pin still measures it).
      **Tests:** the wind test's old edge-fade assertion is replaced by a no-seam-dropout pin
      (quietest 10 ms window > 0.7× the middle window's — the old buffer measured 0.54, the new
      0.91); every spectral/chop pin re-measured (roar low-band 0.95, whine dominant ~1.9 kHz /
      ~1.5 kHz at the two bases, prop chop 4.9×). **Verification:** build 0 warnings;
      Frontend.Shared 247 green (the rewritten wind test among them); the Core/MapGen/Terminal/Web
      legs are host-blocked here (SAC on freshly rebuilt assemblies — none of them touched by this
      fix); CI's clean runner is the gate. Frontend-only; no Core code touched.
- [x] **Track A — cockpit audio: the engine bed revoiced (modern jet + era-correct props)** (2026-12-14).
      The cockpit-realism plan's first track (`docs/cockpit-realism-plan.md`, A1–A3 landed
      `40766f3` / `8b8cc2c` / `826a10f`). The WWII feel had a precise diagnosis: the single
      `WaveformSynth.Engine` bed was a pure 110 Hz triangle+saw hum with ±0.5-semitone pitch across
      the whole throttle range — no spool-up, nothing above ~500 Hz (exactly a piston drone's
      timbre). The fix, shared-first: **`EngineRoar`** (deterministic noise low-passed into a
      ~50–250 Hz rumble + a 4 Hz combustion-instability wobble; looped via a tail-into-head
      crossfade — no silence dip at the seam) + **`EngineWhine`** (~2 kHz blade-passing harmonic
      stack, zero-phase harmonics so the one-cycle buffer closes on zero, fast AM buzz — the
      turbine character), both peak-normalized so the bed balance is the weights' job; and
      **`EngineProp`** (D3 — the old hum's timbre descendant: a 100 Hz saw/triangle body over a
      50 Hz sub + a deep ~12 Hz amplitude chop baked into the timbre — the putt-putt — + exhaust
      roughness). **The selection was free:** `AircraftModel.Propeller` (added with T4.2a) already
      splits the roster 8 props / 28 jets — `CockpitGame.LaunchBattle` reads the player's airframe's
      existing field at battle start: zero new data, zero Core changes. The bridge (`CockpitAudio`)
      loads all three beds and drives two curve sets: jets — roar rate 0.85→1.25 / gain 0.15→0.9 +
      the AB roar boost (D2, gain-only first pass), whine rate 0.7→1.6 (the steeper curve — it
      scales with RPM while the roar doesn't) / gain faint-idle → prominent-power; props — the
      single bed, rate 0.85→1.35 / gain 0.2→0.95, no AB branch (the era-appropriate flight model
      never lights the AB cue for a prop). `CockpitAudioLayer.Engine` splits into the three (all
      looped; the mixer's loop machinery is generic and untouched); the old `Engine` synth is
      retired. The tests pin the spectral character — the whine's dominant frequency > 1 kHz (the
      explicit "not a WWII hum" pin, read off a looped buffer's zero-crossing rate), the roar/prop
      keep ≥ 75% / ≥ 60% of their energy below 500 Hz (a one-pole analysis filter — ZCR proved the
      wrong proxy on filtered noise: the residual ripple overstates it), and the prop's windowed-RMS
      swing (window inside one chop period) proves the chop is really in there. **Verification:**
      build 0 warnings; Frontend.Shared 241 → 247 (6 new); Core 1,123 + MapGen 37 green; the
      Terminal + Web test legs are red on this host for an environmental reason (Smart App Control
      blocks loading freshly rebuilt unsigned test assemblies — `0x800711C7`, fails identically on
      the clean tree; CI's clean runner is the gate). **Hand-verification (the user's), both eras:**
      the throttle sweep in a modern jet (spool audible, AB lands as a deeper roar) + the chug in a
      Zero or Bf 109. No Core code touched: the golden holds by construction.
- [x] **W6 — Windows cockpit interior: first-person view, chase ↔ cockpit switchable** (2026-12-14).
      The M5b analogue, shared library first per the two-consumer rule (13 new tests, 228 → 241
      project total): `JetBasis` + `JetAttitude.FromAngles` — the jet's attitude basis lifted out
      of the W4 renderer (one derivation both views ride, and iOS M5a/M5b will need the identical
      basis) — and `CockpitPose` + `CockpitCamera.Pose`, the rigid first-person attachment (the
      eye rides the jet's basis: sight line = the nose, up axis = the canopy, so the view rolls
      with the jet; the shared `EyeOffsetLocal` (0, 0.8, 3.0) is the one constant both frontends
      frame their interior around). **The latent W4 bug found + fixed** while lifting the math:
      `ChaseCamera.ForwardFrom` (and the renderer's local copy) had the forward vector's Y and Z
      components **swapped** — level north flight pointed the nose straight *up* (`Aircraft.
      Velocity` is the ground truth: `FromHeading(heading) * speed + (0, 0, climb)`, so level
      north is +Y). The view had never been runtime-verified (SAC), so nothing else rode the
      wrong numbers; the corrected formula now lives at the single source both the basis and the
      chase camera ride, pinned by the shared tests. **The renderer:** `View3D.DrawCockpit` — the
      eye + rolled sight line + a 0.3 m near plane (the chase view's 2 m would clip the interior),
      the procedural cockpit interior (instrument panel with three MFD screens + the HUD combing
      glass, glareshield, canopy bow + side rails, consoles, stick + throttle, floor — open quads
      in a fixed palette, built once in jet-local space, placed by the jet's world matrix; the
      no-asset-pipeline convention holds: no textures, no 3D text), the terrain patch + contact
      darts + streaks unchanged, and the exterior jet model dropped (the camera is inside it).
      `RasterizerState` is now explicitly `CullMode.None` — the W4 "both sides read" comment was
      never real (MonoGame culls back faces by default) and the open-quads interior needs it.
      **The wiring:** **F** / **Select** toggles chase ↔ cockpit in-flight (both free — Select is
      unbound in the XInput default profile); like TV mode it forces the 3D view on, **V** still
      toggles the whole view, and the mode is **not** gated on TV mode — the TV picture is
      switchable chase ↔ cockpit (the plan's "W5's TV view becomes switchable"; the second-screen
      plumbing is untouched). **Verification:** build 0 warnings; the fast suite 1,633 green (the
      13 new shared tests included); the cockpit framing + the corrected basis are the
      hand-verification (launch, press **F**, roll) — not runnable on this host (SAC), so the
      platform glue stands compile-verified like W1–W5. No Core code touched: the golden holds by
      construction.
- [x] **W5 — Windows cockpit second screen: 3D on the TV, HUD on the desktop** (2026-12-14).
      Decision #5's mechanism, exactly as scoped: one **borderless window spanning desktop+TV**
      with two viewports — the HUD holds the desktop monitor's region, the 3D chase view the TV's,
      both rendering every frame side by side (no either/or, no `RenderTarget2D`, no encode
      pipeline). **The shared library** went first per the two-consumer rule (27 new tests,
      201 → 228 project total): `DisplayInfo` / `LayoutRect` / `CockpitLayout` + `TvLayout.Plan`
      — the split's planning rule (the HUD takes the **primary** display, the 3D view the
      **largest non-primary** — the TV is typically the biggest secondary; ties fall to list
      order; fewer than two displays plans nothing: the single-monitor fallback keeps the W1–W4
      layout) — and `TvMode`, the state machine (activation needs a plannable topology; a
      topology poll re-plans in place when the desktop moves, auto-deactivates with a one-shot
      notice when the TV goes away, and never re-activates on its own); `AudioEndpointSettings.
      Resolve` gained the optional `tvFallbackEndpointId` step — saved choice → TV hint → system
      default, so an explicit settings-screen choice always wins (decision #6: the sound follows
      the picture, desktop speakers stay an option). **The Windows glue** (thin, compile-verified
      per the W1–W4 precedent): `MonitorSource` — WinForms `Screen.AllScreens` → the shared
      vocabulary (the WinForms flag's injected `System.Drawing`/`System.Windows.Forms` usings are
      removed from the implicit set — they collide with MonoGame's `Color`/`Keys`);
      `AudioEndpointSource.FindTvEndpointHint` — the best-effort name-marker match for the TV's
      audio endpoint (Miracast/wireless first, then HDMI/DP/"High Definition Audio"; the OS
      exposes no display→endpoint mapping, and a wrong guess only ever affects the
      no-explicit-choice case); `CockpitAudio.SetTvFallback` + a re-`Start` on toggle (the
      bridge's fresh-output-per-start contract re-resolves the chain). **The wiring:**
      **M** / **DPadRight** toggles TV mode in-flight (both free — the flight d-pad uses are
      Up/Down/Left); a ~4 Hz topology poll keeps the split honest; windowed-mode `ApplyChanges`
      only (the swap chain resizes, the device-resident resources survive — no fullscreen
      transitions anywhere). **The draw routing:** the spanning buffer clears to sky; the 3D view
      takes the TV region via the **device viewport** (the D3D11 rasterizer's viewport transform
      clips every draw to the rectangle — a guaranteed contract), with the region's own aspect
      for the projection; the HUD takes the desktop region via the **SpriteBatch transform
      matrix** (the batch source confirms `Begin` never reads the viewport — the matrix rides the
      sprite effect's pixel space; the region path scales the 1600×900 design picture into the
      rectangle over its own black backing). Miracast (Win+K) rides the same path — the wireless
      TV is just another display. **Verification:** build 0 warnings; the fast suite 1,620 green
      (the 27 new shared tests included); multi-monitor behavior is the plan's hand-verification
      (a test TV — HDMI/Miracast both covered) — not runnable on this host (SAC blocks freshly
      built exes), so the platform glue stands compile-verified like W1–W4 and every decision CI
      covers. Docs: windows-cockpit-takeover.md's W5 section, frontend-shared-core.md's
      Shared-library note + second-screen milestone contents, status.md.

- [x] **FL350-450 BVR measurement leg** (2026-12-14, `HighAltitudeBvrTests`). The question
      that named it — "did the BVR tests run at 35,000-45,000 feet?" — answered **no**: the
      canonical matrix deploys at 8,000/10,000 m with a 9,000 m engage point (~26-33k ft).
      The new leg re-runs the F-16 vs MiG-29 matchup inside the band — 11,000 m (FL361) /
      13,000 m (FL427) deployment, 12,000 m (FL394) engage point — deliberately *outside*
      the canonical-matrix machinery (adding a sixth leg would re-derive every pin for a
      measurement question): three Slow+Nightly tests (the PR gate stays lean; the nightly
      run is the measurement loop) — same-seed determinism, the altitude-sensitivity
      canary (the 8-10 km baseline vs the FL350-450 leg must fingerprint differently — the
      radar-horizon / missile-energy / jet-drag couplings staying live at battle level),
      and the exchange measurement. **First read (5 seeds, seed 1000):** the jets do not
      hold the band to the first shot (the launcher sits at 8,441 m / ~27,700 ft — the
      height trades for the launch geometry); Blue 16 / Red 3 kills (ratio 5.33, 5W/0L/0T,
      2/5 decisive, median TTFK 348.3 s), gun kills dominate (12 of 16); AIM-120D Pk
      0.09615 (52 shots — just under the 0.1 floor the canonical leg closes at 100 seeds),
      AIM-9X 0.0625, R-27 dead at the band (37 shots, 0 damaging), R-73 1 damaging of 40.
      The F-16's edge reads larger at altitude than the canonical 4.23, but n=5 is scatter
      territory — a band would need the nightly seed count. Docs: validation.md's pointer +
      TODO.md's backlog entry (the F-22 extension; the graduation question). **Verification:**
      build 0 warnings; the three tests green — first run captured the measurements above,
      and the final file state re-verified 3/3 (40 s) after the doc/assertion polish (a
      mid-edit rebuild hit the host's SAC block, the known constraint; it cleared on retry).

- [x] **W4 — Windows cockpit 3D chase view + terrain: the shared 3D-view kit + the
      MonoGame renderer** (2026-12-14). Phase 1 of the canonical 3D-view concept
      (`frontend-shared-core.md`), the shared library first per the two-consumer rule.
      **The shared library** (39 new tests, 162 → 201 project total): `TerrainSampler` —
      the web viewer's bilinear `HeightAt` lifted byte-for-byte (the square-grid assumption
      is the original contract) — and `TerrainPalette` (the elevation ramp as RGB bytes,
      byte-identical to the web's `TerrainColor`); `ChaseCamera` (exponential smooth-follow
      with speed-scaled back-off/height/look-ahead + `ClampAbove`/`Snap`/`ForwardFrom`); and
      `ViewFrame`/`ViewFrameBuilder` — the honest 3D picture: the player jet blends the sim's
      `PrevPos`/`Pos` by the tick loop's `Alpha` (the factor was carried for exactly this),
      contact tracks keep two time-stamped generations of sensor estimates with a freshness
      rule (a generation rolls over only if observed within 1.5 ticks, so dropout/
      reacquisition snaps to the fresh fix instead of sliding from a stale estimate).
      **The Web switch-over:** Web references Frontend.Shared, its local `TerrainSampler`
      deleted, `TerrainSurface.TerrainColor` reformats from the shared palette —
      byte-identical output, pinned by the existing Web tests. **The Windows glue:**
      `View3D` — MonoGame `BasicEffect`, no content builds (vertex colors only; the
      no-asset-pipeline rule holds in 3D too): the camera-snapped, world-anchored terrain
      patch mesh sampled from the sim's own `ITerrain` + the shared palette with a sky-edge
      fade; the procedural jet (diamond fuselage, swept wings, canopy — fake-light shading,
      no light rig); contact darts colored by the track's `Identification`; tracer/missile
      streaks within visual range of the player (a physical-visibility convention, not a
      track feed — the tactical picture stays strictly the sensor's). Wired into
      `CockpitGame`: **V** / **DPadLeft** toggles the view mid-flight (both free in the
      XInput default profile), the camera snaps on toggle/launch and clamps above the sim's
      terrain, and the HUD stays the default view (phase 1 is pure 3D — no overlay). Honest
      sensing holds at the pixel level: the camera rides the player's own jet, the darts are
      the jet's own picture (`Aircraft.Contacts` via the frame), the labels are the HUD's.
      **Terrain reality check:** `Scenarios.ModernBattle` maps to `FlatTerrain`, so the
      cockpit's battle is flat until a map with elevation loads — the machinery + tests
      cover the loaded-map path; the map picker stays backlog. **Verification:** build green
      (0 warnings, solution-wide); the fast suite 1,593 green (the 39 new shared tests run
      on this host; no Core code touched — the golden holds by construction); runtime
      verification = compile-verify (the host's Smart App Control blocks freshly built exes —
      the W1–W3 precedent); all shared math is testable here and fully covered.

- [x] **Audio endpoint selection (decision #6) — NAudio WASAPI backend + endpoint picker**
      (2026-12-14, the W3 follow-up). The deferred endpoint spike's verdict became the backend:
      `CockpitAudio` moved off MonoGame's default device onto one NAudio 2.4.0 WASAPI output on
      the user's chosen render endpoint. **The shared library** (30 new tests, 162 project
      total): `CockpitMixer` — the mix DSP (looped engine/wind/warning layers with resampling +
      per-layer gain, one-shot transients with the dogpile guard, the clamped 16-bit sum; the
      WaveformSynth split — synthesis shared, plumbing platform; iOS's future bridge rides the
      same core) — and `AudioEndpointSettings` / `AudioEndpointInfo` — the output choice + the
      resolve rule (the saved endpoint when present, the system default when not or gone; strict
      JSON in the `BindingProfile` family). **The Windows glue:** `AudioEndpointSource` (the
      NAudio device-manager surface: enumerate / default / open), `AudioStore` (`audio.json`
      beside `bindings.json` — the same per-user settings split), `AudioState` + the audio
      output screen (menu `O` / gamepad `B`: the system-default row + every active render
      endpoint; the cancel-safe clone pattern; the choice applies on the next launch/resume),
      and `CockpitAudio` rebuilt on a `WasapiOut` + the mixer adapter — the same cue-driven
      layers, curves, and gun cadence the XAudio2 bridge had. A device that dies mid-flight is
      rebuilt chosen→default (after a start grace, so a fresh output is never mistaken for a
      dead one); no endpoint at all = a silent flight, not a crash. **Verification:** build
      green (0 warnings, solution-wide); the fast suite 1,554 green (the 30 new shared tests
      run on this host; no Core code touched — the golden holds by construction); the NAudio
      mechanics themselves were runtime-verified by the decision #6 spike (3 endpoints
      enumerated; per-endpoint + simultaneous dual-endpoint playback all PASS — the W5
      TV + desktop case).

- [x] **W3 — Windows cockpit sound: shared synth + canonical event→cue mapping +
      XAudio2 playback bridge** (2026-12-14, code `859d193`, `9d0afc0`). The third unit of
      the Windows cockpit track (`windows-cockpit-takeover.md`). **The shared library**
      (`src/AirCombat.Frontend.Shared`, 20 new tests): `WaveformSynth` — procedural 16-bit mono
      PCM synthesis (engine hum, wind hiss, gun crack, launch whoosh, explosion, hit, warning
      tone; deterministic per sample rate + parameters, no platform audio types — 8 tests);
      `CockpitCues` — the canonical per-frame cue frame (haptic motor drive + the audio cue
      state: the held gun trigger, launch/kill/hit/radio transients, the RWR alert, the inbound
      missile + bearing, engine throttle, airspeed, afterburner — every field an honest observer
      of the player's own picture: own command edges, the held trigger, the HUD frame's EW
      warnings, the sim's event log; no god-view state reaches a cue); and `CockpitCueMapper` —
      the single source of truth for which battle condition becomes which cue (12 tests), so
      audio and haptics consume one frame and stay in lockstep. **The Windows glue**
      (`CockpitAudio`): the thin MonoGame/XAudio2 playback bridge — a looped engine layer
      (pitch/volume follow throttle + afterburner), a looped wind layer (volume follows
      airspeed), a looped RWR warning bed while the RWR alerts, the gun crack retriggered at a
      fixed burst cadence while the trigger is held (the sim meters the real shot rate; this is
      the audio feel), and one-shot transients for launch, hit, kill/crash, and the radio blip —
      driven per frame from the canonical `CockpitCues`. `VibrationController` shrank to a
      consumer of the same cue frame: W2's provisional platform-side event→cue mapping is
      canonicalized in the shared library, as W2's decisions promised. Radio chatter stays the
      text ticker (W1's HUD) + a blip cue; TTS is backlog (shared with iOS). **The decision for
      this unit:** endpoint selection (the plan's decision #6, "sound routes explicitly") is
      deferred to a spike — the bridge plays through MonoGame's default audio device, which
      follows the OS default (and so follows the TV/HDMI route W5's split relies on); NAudio vs
      hand-rolled device enumeration is tracked as a follow-up in `TODO.md`. **Verification:**
      build green (0 warnings under `TreatWarningsAsErrors`); 20 new shared-library tests (132
      project total); the fast suite green; no Core code touched — the golden holds by
      construction. The runtime — XAudio2 playback, the devices — is a Windows-host concern, as
      with W1/W2.

- [x] **W2 — Windows cockpit controls: the shared input mapper + the
      gamepad + the remap screen** (2026-12-13, code `c1bc1b1`,
      `b627197`, `0f8df96`). The second unit of the Windows cockpit track
      (`windows-cockpit-takeover.md`), in three commits: **the shared input
      mapper** (`c1bc1b1` — `src/AirCombat.Frontend.Shared`: `ControlSlot`
      the device-neutral slot vocabulary, `InputSample` the per-frame
      snapshot, `ManualAction` the action vocabulary + kind helpers,
      `InputBinding` / `BindingProfile` the binding model with the
      `XInputDefault` preset and the strict hand-editable JSON
      round-trip, `AxisFilter` the center/gain/clamp/dead-zone/smoothing
      shaping, and `InputMapper` — the source-agnostic `ManualInput`
      producer the two-consumer rule names: gamepad first, CoreMotion tilt
      later; pure, no sim or `Pilot` types, 58 tests pinning the contract
      both front-ends build on). Axis full-scale is the sim's own
      constants (`BfmController.MaxTurn` / `MaxClimb` / `MaxRoll` — one
      source of truth; calibration scales the command, not the ceilings).
      **The Windows glue** (`b627197` — `GamepadInput` the thin XInput
      polling — the only place a MonoGame input type is touched; MonoGame's
      sticks are already +1 = up/right, matching the slot convention, so
      the raw values pass through with no inversion — `CockpitGame` with
      gamepad-priority / keyboard-fallback source selection, both routes
      riding the same M1 seam and the attached `ManualInput` following the
      active source so an unplugged pad hands the jet to the keyboard, and
      `VibrationController` — gun rumble, launch transient, directional
      MAW buzz off the HUD's honest EW bearing, kill/crash confirmation;
      provisional platform-side, W3 canonicalizes the event→cue mapping).
      **The remap screen** (`0f8df96` — `RemapState` + `RemapStore`: the
      editable binding-profile settings screen the plan names as W2's first
      UI — a cancel-safe working clone of the live profile, the
      "press any control" capture through the raw press edges, reset-to-
      defaults, and the per-user JSON in `%LOCALAPPDATA%\AirCombat`
      (broken file fails loudly; missing file is the normal first run)).
      **The decisions for this unit:** keyboard stays platform-side (the
      shared mapper targets the two-consumer rule's named sources; W1's
      `CockpitInput` remains the out-of-the-box fallback); the sign
      convention is platform-glue-normalized (+1 = the action's positive
      direction, triggers 0..1) with the binding's `Invert` flag owning any
      flip; vibration is provisional pending W3's shared cue mapping.
      **Verification:** build green on Linux (0 warnings under
      `TreatWarningsAsErrors`); 58 new shared-library tests (112 project
      total); the fast suite green (Core 1123 / Terminal 142 / Web 90 /
      MapGen 37 unchanged); the golden `cb99fcb5…` holds — no Core code
      touched (re-checked before push: unchanged). The runtime — the
      window, XInput, the motors, the settings file — is a Windows-host
      concern, as with W1.

- [x] **W1 — Windows cockpit skeleton: the shared frontend library + the
      MonoGame app with HUD v1** (2026-12-13, code `dc82361`). The first unit
      of the Windows cockpit track (`windows-cockpit-takeover.md`): the app
      skeleton on the canonical tick loop, the Modern roster battle with the
      seed + full-roster airframe pickers, take-controls on one jet through
      the landed M1 seam, and HUD v1 — built so the two-consumer rule holds
      from day one (the shared math first, the platform assembly thin).
      **The shared library** (`src/AirCombat.Frontend.Shared`, plain
      `net10.0`, in the solution, Linux-CI-covered — the contract in
      `frontend-shared-core.md`): `TickLoop` (the fixed 0.1 s display-link
      accumulator — the sub-tick interpolation factor, the backlog-drop
      death-spiral guard, the NaN/negative/zero guards), `HudMath` (the
      heading/scope/tape geometry: the 0 = north clockwise heading
      convention, the heading-up nose-up scope projection with the rim clamp,
      the auto-range ladder 10–400 km, the tape ticks, the pitch/elevation
      angles), `HudModel` + `HudFrame` (the per-render-frame snapshot — a
      pure observer over the battle, the TacView-exporter pattern: honest
      contacts only in the ascending-id order the log replays, display units,
      stores with Fox numbers, EW warnings with the inbound bearing, the
      12-line event ticker), and `GlyphFont` (the procedural 5×7 HUD face —
      no asset pipeline; the glyph data + layout math shared, each platform
      rasterizes with its own primitives). **The app** (`src/AirCombat.Windows`,
      WinExe `net10.0-windows`, `MonoGame.Framework.WindowsDX` 3.8.6.1 with
      `EnableWindowsTargeting` — it builds anywhere the .NET SDK runs; no MGCB
      content builds, the data JSON ships beside the exe by the terminal's
      `LocateDataSubDir` discovery pattern): the menu (seed ±1 / R randomize,
      the airframe picker over every type in `data/aircraft`, launch), the
      flying state (T take / Y release / P pause over the M1 seam — the jet
      flies through the same flight model and the same honest weapon gates as
      an AI jet), the thin W1 keyboard mapping (W2 replaces it with the shared
      gamepad mapper), and the HUD v1 renderer drawing exactly the canonical
      list: horizon + heading/speed/altitude tapes, the honest radar scope
      (identification symbols, the selection bracket, the rim tick for
      out-of-range tracks), the gunsight with the selected pip, the stores/
      fuel panel, the RWR/MAW/GND lamps, and the event ticker. **The
      decisions for this unit:** the picker fields the picked airframe as an
      extra Blue squadron on `Scenarios.ModernBattle`'s mutable spec list
      (the era battle's own placement geometry — no Core changes, one code
      path, duplicate types acceptable); `HudFrame` is a per-render-frame
      snapshot built by `HudModel.Build` (the HUD instruments render at tick
      resolution; `TickLoop.Alpha` is carried for W4's 3D interpolation); the
      glyph font lives in the shared library as plain data (shape-testable —
      7 rows × 5 cells, case-insensitive lookup, unknown → space); and no
      `.acrep` export UI in W1 (the terminal replayer rebuilds by scenario
      name and cannot rebuild the cockpit's scenario — the M1 input log
      records automatically, and the export/verify UI is a later milestone;
      don't ship unverifiable export). **Verification:** the build is green
      on Linux (reference assemblies, 0 warnings under
      `TreatWarningsAsErrors` — the Windows app cannot *run* here; its runtime
      is a Windows-host concern, recorded honestly); 54 new shared-library
      tests pin the accumulator contract, the HUD geometry, the frame
      builder's readings, and the font's shape + vocabulary; the fast suite is
      green (Core 1123 / Terminal 142 / Web 90 / MapGen 37 unchanged); the
      golden `cb99fcb5…` holds — W1 touches no Core code at all (re-checked
      once: unchanged).

- [x] **M1 — Manual-flight seam in Core** (2026-12-13, code
      `270cdfe`). The manual-flight seam — the prerequisite for the
      Windows cockpit track (its W0) and the shared base the iOS plan
      consumes (`frontend-shared-core.md` § M1, the canonical spec).
      **The decisions for this unit:** the seam bypasses the AI
      orchestrator *and* its collaborators (evade must not steal the
      stick mid-missile-break, weapon employment stays silent on the
      player's jet); the player's weapons ride their own command channel
      on the same seam (gun / Fox 1-2-3 / cycle / countermeasures),
      executed at a fixed point of the tick through the same honest
      weapon gates the AI's shots use; **every** player-intent channel —
      flight, weapons, countermeasures, wingman orders — lands in the
      battle's input log (omitting one makes a manual battle
      non-replayable); the log extends the `.acrep` replay format to
      version 2 instead of inventing a new one, and `BattleFingerprint`
      verifies a replay byte-for-byte. **The seam:** `ManualInput` (the
      player's flight commands per manual jet — turn / climb / roll /
      throttle / afterburner, raw commands in the sim's conventions)
      assigned to `Pilot.Manual`; `ManualCommandKind` (FireGun /
      LaunchIr / LaunchSarh / LaunchArh / CycleTarget /
      DeployCountermeasures) queued via `Pilot.QueueCommand`. A non-null
      `Manual` takes the jet after the alive/landed retirement check:
      the manual path writes the same control channels the AI's
      decisions do (so `FlightModel.Step` flies the jet through the
      identical physics path — weather, terrain, stall, fuel), keeps the
      emission discipline, and executes the tick's queued commands; the
      state machine never transitions, no auto-launches, no evasion, no
      radio, no G-LOC / SA / reaction gating. Takeover supersedes the
      AI's in-flight work (the `OnNewOrder` discipline); release hands
      the jet back and drops the pending commands. Selection and Fox
      resolution are honest: `CycleTarget` walks the jet's own contact
      picture (ascending id — the deterministic order the log replays),
      a Fox command picks the first air-to-air type of that number the
      loadout carries (FoxNumber 1 = IR, 2 = SARH, 3 = ARH; ARMs /
      bombs / anti-ship excluded; ties break on launch range then
      name). The manual countermeasure deploy is the automatic burst's
      geometry / seeker model with two deliberate differences: no range
      gate (the player decides when to dispense) and no
      one-burst-per-missile latch (a failed burst may be retried).
      **The input log:** `BattleSimulation.InputLog` — a sparse per-tick
      record (one entry per tick that carries player intent: flight
      snapshots of the manual jets including the explicit release
      off-records, the queued commands, the squadron orders),
      snapshotted centrally at the tick start before anything reads it;
      squadron orders ride `Squadron.SetOrder` (the canonical order API
      — the terminal's and the web's order channels land in it for
      free; skipped before the first tick, the scenario's initial orders
      are part of the scenario). `ApplyInputs` re-applies an entry at
      the tick boundary it was issued; the terminal's `--replay` loop
      feeds the log back tick for tick and the fingerprint verifies the
      rebuild. The `.acrep` format bumps to 2: the `Inputs` list rides
      along (enums as readable strings), the loader validates every
      entry (tick ≥ 1 and unique, ids ≥ 1, throttle 0..1, order
      squadron + point triple), and a format-1 file fails loudly rather
      than being misread. AI-driven battles never write to the log —
      the snapshot early-outs, `TickCount` is inert metadata — so the
      golden holds by construction. **Acceptance:** the manual commands
      fly the jet through the same flight model; AI bypass (a manual jet
      with a hostile in the envelope fires nothing on its own; takeover
      supersedes the AI's in-flight commands; release returns the jet to
      the AI, which engages); the weapon / countermeasure commands fire
      through the same gates (the gun burns ammo inside its envelope,
      Fox 1/2/3 pick the matching rack, countermeasures burst at the
      nearest inbound missile with the retry branch, and off the jet's
      own picture nothing fires and nothing selects); every
      player-intent channel lands in the log and an AI-driven battle
      logs nothing; the log survives the `.acrep` round trip field for
      field and malformed entries are rejected; a scripted manual
      session — taken over, flown, shot at, ordered, released — replays
      from its log byte-for-byte, end to end through the terminal's
      `--record` / `--replay`. Tests: `ManualFlightTests` (12) + seven
      `ReplayFileTests` input-log round-trip / validation facts + the
      terminal's manual-session replay fact; Core fast 1 104 → 1 123,
      Terminal 141 → 142, Web 90, MapGen 37; the Slow PR gate green
      (canaries + the 20-seed matrix subset); the golden re-checked once
      (`cb99fcb5…` holds). Details: the validation-history chronicle.

- [x] **K4 — After-action review timeline** (2026-12-13, code
      `a27f633`). The fourth unit of Phase 8 (Track K): the after-action
      review — the sim-as-learning-tool payoff. **The decisions for this
      unit:** the timeline model is the AAR report (a pure observer over
      the battle's existing records — the event stream + the shot
      records; the plan's "cheap" reading, since the frontend backlog's
      scrubber/slow-mo vision needs replay snapshots the forward-only
      sim doesn't have); the surface is Core + the web panel (the viewer
      is the only real UI front-end — K2 set the precedent, the other
      platforms adopt); view-only — no file format (the ACMI export
      carries the raw record for sharing/watching). **The model:**
      `AarReport` — the headline (label, seed, duration, battle over,
      result), the outcome measurement, the resolved kill timeline, and
      the event stream as a point-in-time snapshot; `AarKill` — one
      kill-outcome shot with its participants resolved to names (the
      callsign / unit name, a defensive `#id` when unresolvable). A pure
      observer: reads the state and the diagnostic records, never
      mutates, never draws randomness — the same contract as `Shot` and
      `BattleFingerprint`. The stats layer reuses the validation
      harness's own measurement (`EngagementOutcome.FromSimulation`):
      kills / crashes / landed / flying per faction, ground kills /
      ship sinks, per-weapon Pk + gate agreement, the exchange ratio,
      the first-kill time — tallied from the shot records, not parsed
      from the display-only event messages (a bullet hit raises no
      event, so gun Pk would be unobservable from the stream). One sim
      addition: `BattleSimulation.Seed` — inert battle metadata (the
      ctor argument, stored; no tick path, no RNG draw, no outcome reads
      it). **The web panel:** `BattleRunner.BuildAar` is the seam (the
      view never touches the sim — the same contract as `BuildFrame`),
      and the event-line formatter moves to `BattleRunner.FormatEvent`
      (the HUD log and the AAR timeline share one line; invariant
      culture, T3.4(f)). The viewer grows the After-Action Review
      overlay — opened from the result banner when the battle is over,
      built once on open (the battle is frozen), cleared on restart: the
      result, the losses, the weapons table (shots / damaging hits /
      kills / Pk / the gate column), the kill timeline (time · weapon ·
      launcher → target, the decoy flag), and the event stream with a
      type filter. **Acceptance:** the report carries the battle (the
      label / seed / duration / result off the sim, the kill timeline
      resolved to names, the event snapshot); the tally matches the
      harness's conventions (the d2 exchange convention); purity (the
      fingerprint holds, the snapshot is point-in-time); a kill shot
      without a target id stays out of the timeline; the same battle
      rebuilds the same report; the web bridge carries the label / seed /
      kills / events over a real `DataCatalog` battle, deterministically.
      Tests: `AarReportTests` (6) + the two `WebFrontendTests` bridge
      facts; Core fast 1 098 → 1 104, Web 88 → 90, Terminal 141, MapGen
      37; the golden re-checked once (`cb99fcb5…` holds — the AAR is an
      observer and the one sim addition is the inert seed). Details: the
      validation-history chronicle.

- [x] **K3 — Campaign/attrition persistence** (2026-12-13, code
      `3643106`). The third unit of Phase 8 (Track K): a campaign is an
      ordered list of missions plus the squadron state that persists
      across them — **hard attrition** (the decision for this unit):
      everything carries as-is (composition, fuel burn, stores,
      structural + subsystem damage, pilot skill), airframes destroyed
      are lost for good, landed survivors return exactly as they landed;
      squadrons with no record field fresh (reinforcements), and ground
      units / ships / civilians are base deployments that field fresh
      every mission. Core-only this unit — the campaign file is the
      shareable artifact decision 8 gates K5 on; front-end play is a
      follow-up. **The model:** `Campaign` (name + missions + squadron
      records) / `CampaignSquadron` (the key — faction + name — the
      survivors + the cumulative loss counter) / `CampaignAircraft`
      (callsign, model, fuel, guns/missiles/flares/chaff, integrity, the
      four subsystem channels, skill) / `CampaignMission` (factory name +
      seed + map + the bound `Scenario`); `Campaign.Capture(sim)` replaces
      every squadron in the battle with its survivors.
      `Scenario.Build` gains an optional campaign parameter — the
      record's presence is the switch (an empty survivor list = wiped,
      stays wiped), the spawn convention stays the scenario's, and the
      spec's Count / Loadout / Skill yield to the record; with no
      campaign the build is byte-for-byte the pre-K3 one. **The format:**
      `CampaignLoader` in the `ScenarioLoader` family's style —
      `LoadJson` (parse + structural validation, name-free), `Resolve`
      (binds the mission factories — the same names the terminal's
      `--scenario` takes — and the airframe/missile/map names; a null
      loadout materializes as the airframe default, the K2 semantics),
      `ToJson` (missions export by factory identity, the state
      explicitly — a campaign file is a state record, not a diff). Three
      `ScenarioLoader` helpers went `internal` so the two loaders share
      one resolution path. **The runner:** `CampaignRunner.Run` flies the
      missions in order (each built with the campaign's current state,
      flown to `BattleOver` or a 45 000-tick cap — the validation
      harness's longest — captured back into the campaign) and returns
      one result per mission; deterministic: the same file + rosters +
      catalog + maps rebuild the same trajectory, mission for mission —
      the campaign's replay record. **Acceptance:** persisted survivors
      replace the fresh formation (state carries exactly); losses persist
      (a destroyed jet never returns); a wiped squadron stays wiped; fuel
      burns persist across missions (air conservation holds: survivors +
      losses = the fielded complement); the file round-trips exactly
      (write → parse → resolve → state equal, the write stable); the
      runner replays deterministically and the save/load loop continues
      from a re-resolved save. Tests: `CampaignTests` (10); Core fast
      1 088 → 1 098, Web 88, Terminal 141, MapGen 37; the golden
      re-checked once (`cb99fcb5…` holds). Details: the validation-history
      chronicle.

- [x] **K2 — Scenario editor in the web UI** (2026-12-13, code
      `1e8c20e`). The second unit of Phase 8 (Track K): drag units on the
      isometric map, set loadouts and waypoints, then run the edited
      scenario or export it as the same `Scenario` JSON — the round-trip
      rebuilds the same battle. Web-only and additive: the format/loader
      is a Core addition, the editor lives in the web front-end, no sim
      behavior moves, and the golden holds by construction. **The
      format:** `ScenarioLoader` in Core — `ScenarioFile` + nested `*File`
      types (plain data, zero NuGet); `LoadJson` parses + structurally
      validates, `Resolve` binds names against the caller's
      roster/catalog/maps (the parse is name-free, so one file resolves
      against any catalog), `ToJson` writes with
      `JsonIgnoreCondition.WhenWritingNull` (nulls omitted, empty lists
      as `[]`, positions as `[x, y, z?]`) — the read side follows the
      `MapLoader` family's options style, the write side the `ReplayFile`
      family. Weather is not editor-settable (the presets have no stable
      identity; every canonical scenario clears it) and `TargetId`/
      `EscortId` order fields are not representable — the editor's
      surface is exactly what the spec can round-trip. **The editor:**
      `ScenarioEditor` (web) — squadrons / civilian traffic / ground
      units / ships, faction-flavoured unique default names, add/remove,
      hit-test (screen-constant pick radius, altitude-compensated), drag
      clamped to the map, and `BuildScenario(area, catalog)` — the editor
      owns its missile catalog, which fixes the round-trip catalog
      mismatch (both sides of the comparison field the same one);
      `MapProjection.Unproject` is the ground-plane inverse of the
      projection, and `ScenarioEditor.WorldUnderCursor` the
      altitude-compensated unproject that makes the whole drag chain
      (hit-test → convert → move) pure C# and testable. Editor headings
      are degrees (UI ergonomics), converted to radians in
      `BuildScenario`; a null loadout means the airframe default. **The
      view:** an Edit toggle in the topbar, the editor aside (scenario
      options, add-unit buttons, the unit list, per-unit property panels
      including the loadout override, Run / Export / Delete), the
      selection-ring + waypoint-line/dot overlays, and a preview frame
      synthesized from the editor state and rendered through the same
      `MapRenderer` (the editor never forks the rendering path). Export =
      `ScenarioLoader.ToJson` + a slugified filename via `acDownloadText`
      (view.js — a Blob + a synthetic anchor click: the static-host
      download GitHub Pages requires). **Acceptance:** export → parse →
      resolve → build → the same `BattleFingerprint.Of` (tick-0 and after
      500 ticks) for Skirmish, ModernBattle, a hand-built full-surface
      scenario, and the editor's own state (a squadron with a loadout
      override + a Move waypoint, a ground unit, a ship, a civilian
      tanker). Tests: `ScenarioLoaderTests` (19 — incl. the 12-case
      malformed-JSON theory + the three canonical round-trips) +
      `ScenarioEditorTests` (15); Core fast 1 069 → 1 088, Web 73 → 88,
      Terminal 141; the golden re-checked once (unchanged). Details: the
      validation-history chronicle.

- [x] **K1 — AWACS + tanker entities + aerial refueling** (2026-12-13, code
      `c60f30e`). The first unit of Phase 8 (Track K), and decision 7 resolved
      as recommended: a **role-tagged `Aircraft` first** — no new entity kind,
      no new C2 system. The data link is already faction-wide, so an AWACS is
      just an aircraft with a big radar and the link: `AirframeRole`
      (Fighter / Aew / Tanker — the loader's optional `"role"` field, Fighter
      the default, so all 34 pre-K1 airframes are unchanged) gates what the
      airframe *does*, not what it *is*. Two new data files, published figures,
      `"generic": true`: the **E-3 Sentry** (450 km radar + datalink,
      weaponless) and the **KC-135R Stratotanker** (90.7 t fuel, 8 t reserve,
      weaponless). **The refueling model:** `Refueling.Step` is tick step 7b —
      after the physics (the positions are the ones just flown), before the
      weapons (a jet that tops off does not flame out mid-engagement on the
      same tick): same-faction tankers above their own `FuelReserve` transfer
      `RateKgPerSecond × dt`, shared evenly among the receivers inside the
      150 m `Envelope`, each capped by headroom + offloadable (clamping exactly
      to `FuelCapacity`). Pure state — no RNG, no events. The tanker flies a
      **racetrack**, not a loiter circle: 40 km legs joined by 180° turns at
      π/75 — re-derived from measurement (the standard-rate π/60 saturates the
      KC-135's sustained-turn floor at cruise and bleeds it to a stall; π/75
      needs n = 1.32 and holds 198–200 m/s through the whole 75 s turn).
      **The pilot diversion:** a Fighter-role jet below the distance-aware
      bingo level (`BingoFuel` = dist/speed × MilitaryFuelFlow + FuelReserve)
      diverts to the nearest friendly tanker inside the 150 km `DiversionRange`
      instead of returning to base — `PilotState.Refuel`, `PendingKind.Refuel`,
      between RTB and attack/disengage in the urgency ladder. The approach is a
      two-phase formation law (`RefuelApproach`): a braking-curve dash outside
      a derived gate (the 0.9 m/s² deceleration the speed plan assumes, capped
      40 m/s over the tanker's speed), a terminal distance P-loop inside it
      (gain 0.02, closure cap 8 m/s, hold point 80 m astern — the boom position
      in effect), with a turn-energy throttle. Exit is idempotent (leaving
      Refuel re-arms the same decision only, never resets the reaction timer —
      the frozen-jet/RTB-rearm churn the first design hit). Two role gates come
      with it: the `weaponsExpended` RTB trigger and the Loiter leader-resume
      are Fighter-only (an E-3 under Engage stays Loiter with no target —
      acquisition discipline); both change nothing for the pre-K1 roster, so
      the golden is safe by construction. **Golden preserved by construction:**
      no canonical scenario fields support airframes, no pk data moves, the new
      tick step is inert without a tanker (`cb99fcb5…` holds — the Slow gate's
      golden canary). Scenario fielding is a deliberate follow-up unit (it
      would move the golden). **Acceptance met (seed 1003, measured):** (1) the
      AWACS extends the faction picture measurably — at 200 km the F-16
      receives the E-3's shared track (q 0.38, the range ramp) at tick 0, the
      E-3's own detection of the same MiG is 0.75; without the E-3 the F-16's
      contacts stay zero all window; the E-3 stays Loiter (detection is not
      latching). (2) A tanker refuels a receiver measurably — the full sequence
      on the dash-in fixture: a fuel-critical F-16 (500 kg) 12 km astern diverts
      on the first seconds (2.2 s, the reaction gate), closes the braking-curve
      dash, arrives matched at the hold point (envelope entry ~690 s), tops the
      tank to capacity (~908 s, 2 557 kg transferred), and resumes Engage
      (~910 s) — conserving fuel (the tanker's loss exceeds the jet's gain by
      the combined burn, ~150 kg). A leg-end turn can throw the receiver out of
      the envelope; the approach law re-intercepts and the top-off completes a
      turn later — the milestone times are banded, the mechanism pinned. (3)
      Canonical baselines unchanged. Tests: `AewTests` (3) + `TankerTests`
      (9 — three diversion decisions, three pure `Refueling.Step` guards, the
      1 000 s determinism twin, the racetrack + full-sequence top-off Slow) +
      the `TuningRegistryTests` K1 pin; Core fast 1 058 → 1 069. Details: the
      validation-history chronicle.

- [x] **H3 — Seeker–weather coupling: cloud cells blind the missile seeker in
      flight** (2026-12-13, code `8b37de9`). The second unit of Phase 7, and the
      weapon-side counterpart to H2: a missile could fly through a cumulonimbus
      with no effect on its seeker (review gap #6's second face — H2 covered
      acquisition at the launcher's sensors; H3 covers the weapon in flight).
      The gate is the **fourth seeker gate** in `MissileGuidance.StepMissiles`,
      beside `seekerLive` (SARH illumination) and `inGimbal` (the F1 cone): when
      the missile→target ray pierces a cloud cell — or ends inside one — H2's
      `OpticallyBlocked` predicate (unchanged: binary, exact segment-vs-cylinder
      geometry), the seeker folds no measurement and steers nothing, and the
      missile falls through to the guidance fallbacks it already has — an IR
      missile (no datalink, no pitbull) coasts straight on its last velocity,
      exactly as a gimbal break or a lost illumination does. The seeker
      re-acquires when the ray clears through the **existing stale-track window**
      (> 1 s stale ⇒ fresh track, the L15 reset) — one policy source, the B1
      lesson; no new missile state, no new events. **IR seekers only**
      (`!IsRadarGuided` mirrors H2's optical/IR split): SARH/ARH/SAM/ARM are
      radio — all-weather — and the check short-circuits before the cell geometry,
      so a radar-guided missile never pays for the cells. **Precipitation stays
      statistical** (the `MissileFactor` term on the terminal Pk + the no-escape
      range): the acceptance is cell-based, and a new in-flight precip term would
      double-count. **Golden preserved by construction:** no canonical scenario
      ships cloud cells, the gate short-circuits on the empty-cell count check,
      and every canonical battle is clear — H2's inertness contract extended to
      the weapon (`cb99fcb5…` holds, matrix pins unmoved). **Acceptance met:** a
      shot through a cloud cell degrades measurably — the `SeekerWeatherTests`
      crossing fixture (F-16 north, MiG-29 crossing east, both pinned, the single
      scripted shot): the clear AIM-9X fuzes inside the 18 m gate (14 m) while the
      same shot through a full-coverage cloud bank does not fuze and never gets
      within a kilometre of the target — measured flight-min 1 775 m (F0's
      `Endgame.MinDistance`, the honest signal for a shot that never fuzes); the
      mid-course band fixture pins the track-loss mechanism itself (fresh → stale
      past the 1 s gap → fresh again, sustained — the L15 re-acquire); clear-weather
      baselines are unchanged — the clear fixture fuzes exactly as the pre-H3
      flyout does, the radar twin (AIM-120D through the identical cell) fuzes
      inside the gate, and the blocked fixture is deterministic (twin runs
      identical — the gate consumes no RNG). Scope notes: the launch-gate
      no-escape prediction keeps its statistical weather term (a geometric
      "will the seeker survive the cloud" prediction at launch time is a documented
      follow-up); the decoy re-acquire path is not separately gated (the gimbal
      doesn't gate it either). Tests: `SeekerWeatherTests` (5 — the clear baseline,
      the cloud degradation contrast, the radar pass-through, the re-acquire
      trace, the determinism twin); Core 1053 → 1058. Details: the
      validation-history chronicle.

- [x] **H2 — 3D weather volumes: cloud cells that occlude, turbulence that
      perturbs, icing that costs thrust** (2026-12-13, code `22621ba`). The
      first unit of Phase 7: weather had been a scalar field — presets scaled
      sensor ranges and the Pk weather term statistically, with no geometry at
      all (review gap #6). H2 gives weather volume, and the golden is unchanged
      **by construction**: every mechanism is inert under clear weather (no
      cells, zero wind, warm and dry), and all five canonical scenarios are
      `Weather.Clear()` — bit-for-bit the pre-H2 simulation (`cb99fcb5…` holds).
      **The model:** `CloudCell` — a cylinder (center X/Y, radius, base, top) on
      `Weather.CloudCells`, static scenario data, orthogonal to the scalar
      `CloudCover` (the statistical range scaling — a cell is a solid volume you
      cannot see through, whatever the cover says); `Weather.OpticallyBlocked`
      — exact segment-vs-cylinder geometry (the XY projection against the cell
      circle as a quadratic in the segment parameter, intersected with the Z
      band), binary occlusion, a grazing ray counting as blocked; the gate sits
      in `SensorSystem` beside the terrain march (kept separate: the
      `FlatTerrain` fast-path must not skip clouds) and blanks the visual /
      IR-lock / IRST branches only — radar is all-weather and passes through —
      with an existing track coasting exactly as it does for terrain masking.
      **Turbulence:** intensity `clamp(WindSpeed / 40, 0, 1)`; the `At(pos)`
      snapshot carries a deterministic gust vector — each axis a sum of two
      sines with golden-ratio-scaled frequencies over (position, time), the C7
      scan-ripple trick, a pure function, no RNG — which `FlightModel` adds to
      the air-mass drift beside the wind. **Icing:** `IcingFactor` (1 = none)
      from the local temperature (onset +5 °C, severe −15 °C) and moisture
      (cloud + precipitation), scaling thrust — a minimal continuous model; an
      accumulating ice state is a documented follow-up. The `At()` same-object
      fast path survives for calm air, so Clear weather keeps its zero-allocation
      sampling. **Acceptance met:** a jet in cloud loses visual/IR acquisition
      (the `WeatherVolumeTests` fixtures: a visual, an IR-lock and an IRST fix
      each erased by a cell on the ray — the IR lock isolated in hazy air, where
      the visual range has shrunk below the target — while the radar contact
      holds through the same cell, source, range and quality alike); turbulence
      perturbs the flight path deterministically (the gust wiring pinned at the
      model level — a 10 m/s gust over 10 s drifts a jet ≈ 100 m east — the gust
      a pure function of (position, time), bounded by the wind-scaled amplitude,
      and storm twin-runs identical while a stormy battle diverges from its
      clear twin); weather presets remain reproducible (fresh instances of the
      same preset sample identically; no built-in preset ships cells). Tests:
      `WeatherVolumeTests` (16 — the geometry, the three sensor gates, the radar
      pass-through, the gust determinism + bound + flight-path wiring, the storm
      twin-runs, the icing factor + thrust wiring, the preset posture); the
      `WeatherFieldTests` constant-field pin splits into the calm-field identity
      (the golden-critical `At()` fast path) and the new gust-carrying snapshot
      pin; Core 1036 → 1053. Details: the validation-history chronicle.

- [x] **I3 — IFF / ROE / civilian traffic: identification, the release gates,
      and blue-on-blue** (2026-12-13, code `b9df731`). The third unit of Phase
      6: the simulation had no notion of *whom* a pilot is allowed to shoot —
      every detected contact was an enemy and every weapons release a bare
      faction check. I3 adds an **opt-in** identification model, and the golden
      is unchanged **by construction, not by audit**: `Scenario.Iff` defaults
      off, so every existing scenario keeps the enemies-only detection invariant
      and the bare faction gates — bit-for-bit the pre-I3 simulation
      (`cb99fcb5…` holds). **The model:** `Classification` (Military / Civilian)
      on the airframe + `Aircraft.IffOn` (the runtime transponder state) +
      `AircraftModel.HasIff` (the equipment side); `Identification`
      (Hostile / Friendly / Unknown / Neutral) stamped at detection by
      `SensorSystem.Identify` — a pure, RNG-free, sensor-source-independent
      function (civilian → Neutral; the other coalition → Hostile, the
      enemies-only invariant; same-coalition → Friendly when the IFF answers and
      the airframe is equipped, else Unknown) that rides the track (a coasted
      contact keeps it instead of reverting to Hostile) and the data link;
      `Roe` (HostilesOnly / WeaponsFree) per squadron, with `RoeRules.Permits`
      the single release predicate the pilot's targeting gates *and* the weapons
      gates both read (Hostile always engaged, Friendly always held — you do not
      shoot your own on a known track — Unknown / Neutral engaged only under
      WeaponsFree), so "whom may I shoot" and "may I release" can never
      diverge; and `CivilianSpec` traffic — `Classification.Civilian`, no pilot
      (the pilot-less flight model holds a fixed transit), no weapons, stamped
      Neutral regardless of coalition. **The events:** `SimEventType.RoeViolation`
      (a release at a contact that is not a confirmed hostile — at the missile
      *and* gun gates) + `Fratricide` (a same-coalition hit — the missile fuze
      and the gun rounds), appended after `Sunk` (golden-safe: the fingerprint
      hashes ordinals, not messages, and IFF-off raises neither). **The gates**
      branch on `IffEnabled` — the A2A missile gate, the gun gate, the pilot's
      `AcquireTarget` / `MayEngage`, and order adoption; off, the bare faction
      check stands verbatim. Bombs / ARM / AShM target ground and sea and are
      untouched. **Acceptance met:** a WeaponsFree squadron engaging an
      IFF-silent friendly produces a fratricide — the `IffRoeTests` acceptance
      fixture flies a pinned straight-line tail-chase (inside the launch gate's
      ~1.5 km no-escape envelope against a fleeing target, the reviewed model's
      binding constraint) and takes the shot through the live fire gate on the
      contact the launcher's own sensors stamped; seed 1003 is measured to hit.
      ROE violations are logged at the missile and gun gates. Existing
      engagements are unchanged (IFF off by default — the golden holds and the
      four canonical legs are byte-identical). Tests: `IffRoeTests` (15 — the
      release-predicate truth table, the detection stamping, the enemies-only
      invariant, the ROE hold/fire gates, and the fratricide fixture); Core
      1021 → 1036. Details: the validation-history chronicle.

- [x] **I2 — Armed, damageable ships: the hull as a target, the sea as a
      detection surface, and the fifth canonical engagement** (2026-12-13, code
      `6ad85c3`). The second unit of Phase 6 (**decision 6 resolved 2026-12-13:
      arm and damage them** — the only way "combined arms" is true): ships were
      static and invulnerable — no radar of their own, no weapons, no damage
      path, no way for an aircraft to find them over the water. **The model:**
      ships now carry structural `Integrity` with the ground-unit wound semantics
      (a hit inside the warhead's lethal radius sinks outright — the anti-ship
      effect the warhead class implies; outside it a 0.5–0.9 wound), and the
      `Sunk` event names the ship and its killer. The area defence: an armed
      ship runs the SAM-site pattern on a hull (its own radar feeds its own
      contacts; the launch gate reads the radar estimate, not truth), while an
      unarmed or sunken ship stays dark and silent — no radar, no launches, no
      RNG draws (**the dark-ship invariants are the test-level proof the golden
      is unchanged**: `cb99fcb5…` holds; ModernBattle fields no ships).
      Detection: the aircraft's own radar sees the hull as a separate
      `SeaContacts` picture — the return is off the hull (a dark ship is still
      detectable), the clutter-scaled RCS folds into the range's ¼-power scaling
      (`Tuning.Naval.SurfaceRcsFactor` 0.02), pure geometry (range + LOS, no
      noise draw); ships never feed the air-to-air logic or the data link —
      only the anti-ship side action reads `SeaContacts`, so the honest-sensing
      convention holds. **The weapon:** the AGM-84D (the 30th catalog entry) —
      Fox 3 fire-and-forget, sea-skimming, `isAntiShip` (250 m/s, 130 km,
      proximity fuze at a 30 m lethal radius, blast warhead), employed at the
      strike gate (`Tuning.Naval.SeaSkimLaunchFloor` 300 m, `StrikeCeiling`
      9 000 m) with an explicit 2× loadout per strike jet; its proximity fuze
      sits exactly at the lethal radius, so every fuze resolution is a sink (the
      measured Damaging = Kills = 100/100). The fuze-vs-terrain ordering is
      fixed **ship-scoped only**: an AShM diving on a sea-skimming ship can
      reach the waterline in the same tick it closes inside the fuze radius,
      and the terrain exit would log that as a miss before the swept fuze rolls
      — but a detonation inside the fuze radius is a hit, not a terrain impact,
      so `MissileGuidance.shipFuzePending` skips the terrain exit exactly when
      the fuze's own condition holds for a live ship target; no other path
      changes, which is why the four air legs are byte-identical. **The fifth
      canonical engagement:** `Fa18FvSurfaceGroup` — an 8× F/A-18F strike
      package (one-sided; `RedModel = null`) vs three armed Red ships
      (frigate/corvette/destroyer, 8/4/8 area-defence SAMs) on the
      english-channel map, `MaxTicks` 45 000; `ValidationMatrix` gains the map
      loader + the `BlueShipsSunk` tally, and `--validate` wires the fifth leg +
      the `fa18fvsurfacegroup` alias. **Acceptance met:** an anti-ship strike
      sinks a ship (100/100 battles, exactly one sink each — the salvo economics:
      the whole 16-round package commits on the nearest hull, the rest overkills
      the wreck, the same pattern as the C4 leg's AGM-88E); the C4 naval half is
      a measurable canonical engagement (bands + pins at both cadences,
      re-derived from measurement — never hand-edited); the maritime maps matter
      (english-channel hosts the leg). **Not an eighteenth re-derivation:** the
      golden is unchanged and the four existing legs are byte-identical, so
      their bands do not move — the naval bands are the fifth leg's bands from
      its own first 100-seed measurement under the same ±20% rule. **Measured
      (100 seeds):** 0 Blue aircraft kills / 334 Red (ship-SAM attrition, 3.34
      jets per battle), 0W/96L/4T, median TTFK 411.8 s, AGM-84D Pk 0.0625
      (1 600 shots — the dilution is the 1 467-shot short-expiry tail chasing
      the sea-skimmer, 133 gate-reached, 0 TargetLost), ship SAM Pk 0.0545
      (334/6 125). The **SAM Vietnam anchor `[0.009, 0.057]` is re-enabled** by
      this leg — the C4 SEAD leg's stand-off suppression left it dormant (the
      SAM never fires) — and **closes at 0.0545**; the 20-seed subset measures
      it at 0.0575, opening the 0.057 ceiling by 0.8%, so the anchor is pinned
      subset-only (the AIM-120D subset-scatter precedent; nightly is the
      authority). The AGM-84D is **banded, not anchored** — the Falklands 1982
      Exocet record (5 fired / 3 hits / 2 sunk; hit 0.6, sink 0.4, ~1.8 hits
      per sink — USNI/migflug) is an n=5 hit record with ambiguous quantity
      mapping, so the C5 dropped-SAM-band precedent governs (qualitative cite +
      a ±20% regression band). **Validation posture:** full build 0 warnings /
      0 errors; the fast suite (Core 1021 / Terminal 141 / Web 73 / MapGen 37 =
      1272) green with the golden unchanged (`DeterminismTests` 2/2); the
      100-seed matrix 5/5 and the 20-seed subset 5/5 at the measured pins; the
      canaries job green (Core 16/16 incl. `NavalBattleCanary` + the 20-seed
      subset, Web 2/2, Terminal 1/1 `RunValidation`); the mutation check 2/2
      (F16vMig29-only — I2 is inert there, golden-unchanged is the proof).
      Tests: `NavalStrikeTests` (8 unit tests — the ship's picture, the
      area-defence launch, the dark-ship invariants, sea-contact detection +
      range, the AShM side action + its negative case — plus the
      `NavalBattleCanary` Slow end-to-end sink), `WeaponsLethalityTests` +4
      (ship fuze semantics), `CanonicalEngagementTests` +2 (shape + map), the
      `TuningRegistryTests` naval pin; Core 1006 → 1021. Details: the
      validation.md naval-leg update + the validation-history chronicle + the
      plan's I2 entry.

- [x] **I1 — Subsystem damage: the location model, the mission effects, and the
      Track I epoch** (2026-12-12, code `2a496f1`). The first unit of Phase 6 and
      the opener of the Track I epoch: damage was one `Integrity` scalar with
      lethal-radius kill semantics — a hit damaged *something*, but nothing
      specific. **The model:** every damaging aircraft hit now rolls a **location**
      (`Lethality.RollLocation` — one RNG draw per damaging hit, weighted by
      `Tuning.Subsystems`: engine 0.30, radar 0.20, controls 0.25, pilot 0.25); the
      struck subsystem takes the damage **on top of** the structural channel
      (`Integrity` still takes the full amount — the kill/abort semantics are
      preserved); each subsystem's health is 0..1 (`AircraftSubsystems`, zeroed with
      the airframe on destruction). **The mission effects:** engine loss → thrust
      factor 0 + the glide-home decision (base within `GlideRatio` 10 × AGL → glide
      home, else eject + an `Ejected` event); radar loss → the radar darks
      immediately (`RadarServiceable` false — the SARH illumination coupling reads
      it, stranding in-flight SARH) + radar-guided shots refused at **both** gates +
      `EffectiveRadarFactor` on the sensor ranges; controls/pilot loss → immediate
      crash; pilot injury → the G-LOC threshold ×(0.7 + 0.3 × health), the SA decay
      ×(0.5 + 0.5 × health), the recovery ×(1.5 − 0.5 × health). Partial damage is a
      ramp, not a cliff: a wounded engine makes only its share of thrust (and the
      fuel burn rides the live thrust), a wounded radar sees less, wounded controls
      cost G authority. The events name the subsystem: `Damage`/`Ejected` (new
      `SimEventType`s; the Terminal summary gains an `Ejected` counter; TacView
      flows through unchanged). **Acceptance met:** the mission kills occur and are
      measurable (crashes 0/2 → 6/8 on the F-16 leg, 0/0 → 12/9 on the F-22 leg —
      the engine-loss glide/eject + the controls/pilot crashes), the event log names
      the subsystem (`Damage Su-35S 1 lost engine power` in the canonical Modern
      Battle), and the gun/IR Pk anchors shift only where the model says they should
      — the WWII leg's **systematic attrition split** (crashes 346/130 → 320/115,
      landings 98/233 → 117/268: the fuel burn rides the live thrust, so a
      gun-wounded engine sips less fuel and more aircraft reach base to land instead
      of fuel-exhaustion crashing — I1's first measured second-order effect, the
      model's own design producing it with no new tuning). A documented design
      characteristic (not fixed): every damaging hit damages `Integrity` by the full
      amount while only one subsystem takes damage — subsystem health ≥ Integrity
      always, so full subsystem loss essentially never occurs on a surviving jet;
      **partial** subsystem damage is the common mission effect, and the full-loss
      branches are exercised deterministically by `SubsystemDamageTests` (18 tests +
      the registry pin; Core 987 → 1006). **The Track I epoch re-derives** (the
      seventeenth band re-derivation, the same ±20% character-preserving rule, both
      cadences from measurement — never hand-edited): the F-16 / WWII / F-22 bands
      re-center on the I1 baselines (the F-16's edge grows 3.63 → 4.23; the F-22's
      holds 4.23 → 4.03 with the decisive ends easing 27 → 19 as the mission kills
      appear; the WWII dogfight moves by one kill, 363/208 → 362/208; the SEAD leg
      stands byte-identical — stand-off suppression kills no aircraft, the location
      model never reaches it); the epoch's one genuine guard failure: the **R-27 is
      dead at both cadences** (785 shots, 0 damaging hits — its one F5 damaging hit
      did not survive the I1 RNG reshuffle, the C1/C2/C7 dynamics-dependence, now
      pinned at 100 seeds too); both AIM-120D ≥ 0.1 anchors **hold** (F-22 0.15324 —
      barely touched; F-16 0.10359 — cost ~20%, still over the floor, marginally; the
      F-16 band floor now sits below the anchor floor, a documented choice); the nine
      known-gap anchors (decision 2) are unmoved. **The golden moves** (`32977596…`
      → `cb99fcb5…` — the location roll is an RNG draw per damaging hit inside the
      weapons step, reshaping the whole battle's damage outcomes; intended,
      deterministic per seed). **The Fox-2 canary re-pins** (seed 6 → 18: I1's
      reshuffle moves seed 6 out of the SARH window — 76 Fox calls, zero Fox 2, and
      zero subsystem-damage events, so the radar-loss gate never fired; the mechanism
      is healthy — the F16vMig29 leg alone fires its R-27 785×, and 20/24 scanned
      seeds still pin the full progression; seed 18 carries the most SARH margin,
      47/8/64). Per-airframe subsystem vulnerability is a documented follow-up (a
      data unit). **Validation posture:** full build 0 warnings / 0 errors; the fast
      suite (Core 1006 / Terminal 141 / Web 73 / MapGen 37) green with the golden
      re-pinned (`DeterminismTests` 2/2); the 100-seed + 20-seed matrices 4/4 at the
      re-pinned pins; the canary subset 14/14 (Release, 20 seeds — the Fox-2 canary
      at its seed-18 re-pin); the mutation check 2/2 (the degraded catalogs still
      fail the re-derived bands — the location roll rides the same `ApplyDamage`
      path). Details: the validation.md epoch update + the validation-history
      chronicle + the plan's I1 entry.

- [x] **F5 — Phase 5 epoch boundary: the sixteenth band re-derivation + the
      decision-2 known-gap record** (2026-12-12, code `a23589f`). The sixth unit of
      Track F and the review's second *epoch boundary* (decision point 1): with F1–F4
      landed, re-measure the 100-seed matrix, re-derive the bands + pins once for the
      whole F-track, and resolve every failing anchor as closed or an approved known
      gap. **Behavior-preserving by construction** — no sim code moves, so the golden
      holds (`32977596…`; verified, not assumed: the fast suite's determinism canary
      passes unmodified) and the re-derivation is a measurement-layer change.
      **Decision 2 (approved 2026-12-12): known-gap canaries — all nine.** The epoch's
      100-seed re-measurement closes **both AIM-120D ≥ 0.1 anchors by meeting the
      floor** — F-16 0.0897 → 0.12897 (resolving F3's carry-over, 0.10089 → 0.09645),
      F-22 0.09652 → 0.15633 (closing the leg's dynamics-coupling chronicle: Tier-4
      exit closed, C2 re-opened, C7 held open, G1 closed at the 20-seed subset, G3
      re-opened, and the F1/F2/F4 cumulative endgame work closes for good). The nine
      remaining gaps — the six low-Pk missiles (AIM-9X / R-27 / R-73 on each BVR leg),
      the WWII TTFK (58.5 s < 60 s, pass-geometry limited), and the SEAD AGM-88C /
      SAM — **stay at their published floors** as dated, sourced known-gap canaries:
      re-anchoring them to a lower sourced range would bless the honest energy/
      semantics gap, which the standing rules forbid ("no anchor edit that merely
      blesses a failure"). The acceptance is met in its second form — the validation
      gate is green, and every remaining red is an explicitly approved, dated, sourced
      decision — each recorded in `validation.md` with its physics argument +
      loss-class breakdown. The common limiter, from the endgame report: the
      **expired-short energy budget** (the expired shots' median closest approach
      430–970 m — the finite motor running out chasing a defending target) plus the
      terminal Pk roll for the shots that do arrive; the R-77 is the named exception
      (Pk-failed-dominated, 799 vs 350 expired — the SARH illumination-loss/fuze
      path, not the motor). A missile motor/energy unit is the candidate follow-up —
      the kinematic limiter F0 named that Track F did not own.
      **The bands re-derive a sixteenth time** (the same ±20% character-preserving
      rule): the F-16 and F-22 bands re-center on the new baselines (F-16 363/100,
      ratio 3.63 — the edge grows; F-22 440/104, ratio 4.23 — the edge shrinks as the
      endgame work lands the Su-35's missiles too: its R-77 0.02664 → 0.03815 and R-73
      0.00962 → 0.01586), absorbing the Phase 4 era's over-ceiling guards — all
      improvements; the Spitfire and SEAD bands stand unchanged (the byte-identical /
      identical-lethality baselines — the WWII dogfight is guns-only, the F-track has
      no missile model for the props to move; the SEAD leg shifts one landing, 287 →
      286 — an F1/F2 flyout-timing cascade). **The pins re-pin at both cadences** from
      the runs' found sets, never hand-edited: the 100-seed guards are clean on all
      four legs (the R-27's one damaging hit of 711 shots keeps the dead-weapon guard
      silent); the 20-seed subset keeps the F-16 leg's two genuine sampling trips (the
      R-27 dead-weapon re-trip at 145 shots — the C1/C2/C7 dynamics-dependence — and
      the low-count R-73 Pk dip, 0.00966, 2/207); the anchor sets shrink 11 → 9.
      F2's 8/12 gate cross-check carry-over resolves as a documented known gap (the
      two-body gate's honest limit the abort clause anticipated, pinned by
      `DefenderPolicyCrossCheckTests` — a future gate-fidelity unit owns it, not a
      tuning target). **Validation posture:** full build 0 warnings / 0 errors; the
      fast suite (Core 987 / Terminal 141 / Web 73 / MapGen 37) green with the golden
      unchanged; the 100-seed + 20-seed matrices 4/4; the canary subset 14/14
      (Release, 20 seeds); the mutation check 2/2 (F5 moves no sim code, so the
      degraded catalogs stay physical-only against the re-derived bands). Details: the
      validation.md epoch update + the validation-history chronicle + the plan's F5
      entry.

- [x] **F4 — countermeasure discrimination: flare seduction + chaff-cloud competition**
      (2026-12-12, code `a47451b`). The fifth unit of Track F: flares and chaff
      worked as a single flat burst probability — one decoy roll — not as physics.
      **The model:** `DecoyProbability` keeps the shared T2.2b geometry terms
      (aspect — flares favor the rear hemisphere, angle-off, range, a modest skill
      multiplier) and adds a seeker-type term. **IR seeker (Fox 1) — flare
      seduction:** an altitude factor (a cold, clean sky background lets the flare
      stand out as a hot point source — `FlareAltitudeGain` 0.25, ramping to
      `FlareAltRefAlt` 10 km), a thrust factor (an afterburning plume outshines the
      flare, so seduction of an afterburning jet is harder —
      `FlareAfterburnerMask` 0.65), and a burst-count factor (more flares, more
      competing IR sources for the seeker to discriminate — `FlareBurstFloor` 0.70 →
      1.0 at a full burst; this is also how depletion bites: a depleted loadout
      presents a weaker burst). **Radar seeker (Fox 2 SARH / Fox 3 ARH / Fox 0
      command SAM) — chaff:** the centroid-vs-range-gate competition — a burst forms
      a dipole cloud whose effective RCS (`ChaffCloudRcsPerStrip` 8.0 m² per
      countermeasure) competes with the target's own aspect-aware RCS (G1) for the
      seeker's centroid — the cloud's share `σ_cloud/(σ_cloud + σ_target)` pulls the
      track off the target — plus an active-seeker discrimination: fire-and-forget
      (Fox 3) carries ECCM (Doppler separates the decelerating, wind-drifting cloud
      from the flying target — `ArhChaffDiscrimination` 0.25), while semi-active
      (Fox 2, riding the launcher's illumination) and command-guided SAM (Fox 0, its
      fire-control track) lack it and are fully pulled (×1.0). **The six constants
      are new model values** in `Tuning.Countermeasures` (pinned; editing one
      re-runs the validation matrix and re-pins the golden); **no new `MissileType`
      data** — the seeker taxonomy derives from the existing `FoxNumber` /
      `IsRadarGuided` / `IsFireAndForget` flags; `DecoyProbability` gains a
      `burstCount` argument and stays pure (the single success roll stays in
      `DeployCountermeasures`), so the determinism contract is preserved.
      **Acceptance #1 met — discrimination moves IR/SARH Pk in the expected
      direction** (the abort clause does not fire): at the unit level the IR decoy
      probability responds to aspect (rear ×1.5 / front ×0.5), altitude, thrust, and
      flare count, and the radar decoy probability responds to chaff count and the
      cloud-vs-target RCS geometry, with the active seeker discriminating the cloud
      (ARH < SARH at the same geometry); at the battle level every IR/SARH/ARH decoy
      outcome shifts. The WWII (guns-only, no missiles) and SEAD (AGM-88 targets
      ground emitters — no aircraft-decoy path) legs are byte-identical — confirmed
      by the 20-seed matrix (both legs pass, pins unchanged). **Golden re-pinned**
      (`d60bc153…` → `32977596…`): the canonical ModernBattle's event sequence and
      end state move — every decoy roll now reads the seeker-type model — an
      intended and deterministic change (the same-seed determinism canary still
      passes). **The 20-seed pins re-derived mid-epoch** (the F-track convention):
      the F-16 leg gains the R-73 Pk guard (0.00966, 2/207 — the IR dip under its
      band floor) + the Red kill rate (1.15 vs its 1.14 ceiling — the re-shaped
      merge favors Red); the F-22 leg swaps the AIM-9X guard for the AIM-120D
      (0.14976, 31/207 — the active seeker's ECCM trims its chaff decoy rate) and
      re-opens the AIM-9X anchor (0.05381, 12/223 — under the 0.1 floor); the
      100-seed table + bands stay deferred to the Phase 5 epoch boundary (known-red
      nightly). **Validation posture:** the fast suite (Core 987 / Terminal 141 /
      Web 73 / MapGen 37) and the canary subset (14/14 at 20 seeds, Release) are
      green; the mutation check 2/2 (the clone carries `FoxNumber` /
      `IsRadarGuided` verbatim, so the motor mutation stays physical-only); 7 new
      tests (6 F4 acceptance + 1 registry pin).

- [x] **F3 — warhead-class lethality: fragmentation falloff + fuze arming**
      (2026-12-12, code `5efe9a7`). The fourth unit of Track F: the terminal-
      lethality model's single lethal radius was too coarse — fragmentation,
      blast, and continuous-rod warheads do not fall off alike. **The geometry:**
      the miss-distance term `L²/(L² + d²)` became `Lⁿ/(Lⁿ + dⁿ)` with the
      exponent set by the warhead class (`Tuning.Warhead`): fragmentation takes
      the cubic tail (n = 3 — a finite frag cloud whose effective density
      collapses beyond the lethal radius faster than inverse-square),
      continuous-rod and blast keep n = 2. The rod/blast term is computed as the
      original product (not `Math.Pow`), so their Pk — and the closed AIM-120D
      anchor and the SEAD leg — are **bit-identical** to pre-F3; L keeps its
      half-Pk meaning for every class (Pk = 0.5·base at d = L). **The class is
      data:** all 29 missile files declare `warheadClass` (22 fragmentation, 1
      continuous-rod — the AIM-120D, the one type whose lethality range the
      radius already carries — and 6 blast: the AGM-88C/E, Kh-31P, CBU-87, Mk-82,
      and the SAM), resolved against the catalog at load; the built-ins mirror it
      (Ir/Sarh/Arh fragmentation, Sam blast). **The proximity-fuze arming delay**
      (`fuzeArmTime`) lands as data + a gate (`m.Age >= FuzeArmTime` before the
      fuze draws) + loader validation + tests, but is **gate-redundant as
      shipped**: every file omits it (default 0 = armed at launch), because the
      launch envelope already carries arming (T4.3(b)) and no sourced per-type
      setback numbers exist — the mechanism stays for a future sourced type,
      documented as gate-redundant, not invented. **Acceptance #1 met — Pk is
      sensitive to warhead class in the expected direction** (the abort clause
      does not fire): at the unit level the fragmentation cubic is pinned denser
      inside one lethal radius and thinner beyond it than the rod/blast
      inverse-square (1/28 vs 1/10 of base at d = 3L); at the battle level the
      frag fuze Pk dips (F-16 AIM-9X 0.236 → 0.182, R-73 0.045 → 0.012 median)
      while the rod AIM-120D's geometry stays bit-identical. The WWII
      (guns-only) and SEAD (blast) legs are byte-identical. **Acceptance #2 — one
      anchor regression, accepted and flagged for F5:** the F-16's AIM-120D
      100-seed Pk fell 0.10089 → 0.09645, under the 0.1 published floor — but the
      AIM-120D is continuous-rod (its geometry bit-identical, same 902 shots,
      91 → 87 kills); the dip is pure coupled dynamics (F3 weakened the MiG-29's
      frag missiles, re-shaping the merge and the terminal Pk rolls around it),
      on an anchor perched barely above the floor pre-F3. 100-seed only (the
      nightly baseline, pins already deferred); the 20-seed PR gate is unaffected
      (AIM-120D closed at 0.13472). F5 (decision point 2) is the designated place
      to close or re-anchor it. **Golden unchanged** (`d60bc153…`): the canonical
      ModernBattle fields 23 fragmentation shots but is a two-hit battle at its
      seed — F3's frag-geometry change flips no event outcome. **The 20-seed pins
      re-derived mid-epoch** (the F-track convention): the F-16 leg gains the
      AIM-9X Pk guard (0.02976, the frag dip under its band floor); the F-22 leg
      gains the Red kill rate + R-77 Pk guards and its AIM-9X anchor closes at
      the subset only (0.1055 — near-field densification + sampling; the 100-seed
      authority keeps it open at 0.079); the 100-seed table + bands stay deferred
      to the Phase 5 epoch boundary (known-red nightly). **Validation posture:**
      the fast suite (Core 980 / Terminal 141 / Web 73 / MapGen 37) and the
      canary subset (14/14 at 20 seeds) are green; the mutation check 2/2 (the
      clone carries `WarheadClass`/`FuzeArmTime` verbatim, so the motor mutation
      stays physical-only); 10 new tests (3 class/fuze terminal-Pk + 6
      loader/shipped-data + 1 registry pin; the warhead-class alias theory is 9
      cases) + the re-derived 25 m miss pin.

- [x] **F2 — endgame guidance completion: augmented PN + the energy-aware turn budget**
      (2026-12-12, code `d5cc5ec`). The third unit of Track F and the one the
      missile-Pk residual was actually about: pure PN's gain scales with the
      closing speed, so on a beam the command starves to the floor residual
      and — on a parallel beam — points anti-parallel to the velocity; the
      missile flies straight past and expires (T4.3(d)'s honest weakness). A
      real seeker completes PN with **lead computation** — it flies to the
      predicted intercept point when the aspect stops closing. Two
      components, both completions of the existing law. **The lead bias:**
      starved-weighted (`Tuning.Guidance.LeadBlendClosing` 0.5 — the gate's
      own "not usefully closing" boundary) and **zero on every closing
      aspect** (the head-on/tail wins of T4.3(a) stay bit-identical,
      pinned), ramping in as the closing starves; the lead point
      extrapolates the estimate by a closing-floored time-to-go
      (`LeadClosingFloor` 1.0 — the gate's effective beam tGo) plus the
      target's acceleration near the fuze (the CA estimate T4.3(a) parked as
      pitbull-only — bounded: it only multiplies a small near-fuze tGo, so
      the noise-amplification T4.3(a) moved away from does not return); the
      gain (`LeadGain` 0.25 1/s) makes the commanded turn rate
      speed-independent. The bias refines, not erases, the notch weakness: a
      crossing beam against a faster missile converts; an outrunning notch
      still defeats the missile. **The energy-aware turn budget**
      (`MissileAero.SustainedLoadFactor`): the thrust-drag balance g —
      n = √(max(0, T−D0)·qS/(K·(mg)²)), the missile analogue of the
      aircraft's sustained bank (T4.2c) — capped at MaxTurnG, floored at 1g,
      legacy types keeping the design limit; fully data-derived (zero new
      constants beyond the three pinned `Tuning.Guidance` values — new model
      values, not B3 moves). The bias is a *sustained* commitment and induced
      drag scales with n²: measured, the uncapped 90° beam commit bled
      1372 → 124 m/s and expired 7 km short (the death spiral F0's trace
      caught); under the budget the missile holds speed through the
      commitment. The PN terminal dash is untouched — a short burst from the
      kinetic reserve, governed by the instantaneous aero-g cap.
      **Acceptance #1 met — beam Pk rises, head-on anchors unbroken** (the
      abort clause does not fire): the F-16's AIM-120D aggregate Pk 0.06358
      → **0.15625** (30/192, 20 seeds) — over the 0.1 floor, **the first BVR
      anchor the F-track closes** (it opened at C2 and stayed open through
      every re-shuffle since); per-aspect beam 0.108 per-shot (0.407
      per-fuze), head-on 0.246, tail 0.120; the F-22's AIM-9X aggregate
      triples (0.03046 → 0.09259, 20/216 — the tail-chase conversion win
      0.078 → 0.182 carries it). The WWII + SEAD legs are byte-identical.
      **Acceptance #2 not met — the cross-check stays 8/12:** the two AIM-9X
      tail rows relabel Expired → OutOfEnergy (both non-reached, one fewer
      maneuver each), the AIM-120D tail-25 + beam-25 divergence maxima drift,
      and the beam-10km optimistic chase resolves 41 → 142 s (the missile
      survives the motor phase at full speed and decays on the coast) — no
      verdict, reached flag, or agreement count moves; the 8/12 ceiling is
      the honest limit of the two-body model the abort clause's own
      parenthetical anticipated — an F5 known-gap-canary candidate / a
      future gate-fidelity unit, not a tuning target. **Golden:** re-pinned
      (`1950d2a7…` → `d60bc153…`) — every missile that crosses the beam
      flies differently (the overshoot recovery, the notch fall-through, the
      terminal lead-pursuit blend); intended and deterministic (the same-seed
      determinism canary passes). **The 20-seed pins re-derived mid-epoch**
      (the F-track convention): the F-16 leg gains the Blue kill rate (3.95)
      + AIM-120D Pk guards — the stale ±20% bands firing on an *improvement*
      — keeps the R-27 dead-weapon trip (150 shots, 0 damaging hits), and
      its AIM-120D anchor closes while the AIM-9X (6/161) + R-73 (3/203)
      anchors stay open (low-count IR sampling + coupled evolution; the
      closing-aspect law is bit-identical); the F-22 leg's AIM-9X climbs
      over its band ceiling, the R-73 dips under its floor (0.00727), the
      AIM-120D anchor holds closed, the R-77 guard clears (9/296); the
      100-seed table + bands stay deferred to the Phase 5 epoch boundary
      (known-red nightly). **Validation posture:** the fast suite (Core 962 /
      Terminal 141 / Web 73 / MapGen 37) and the canary subset (14/14 + the
      non-Core Slow legs — the Web bundle smoke + the Terminal report
      structure) are green; 10 new tests (5 law + 5 sustained-g) + the
      registry pin; the two receding-geometry law tests re-pinned to the
      completed law's command (the receding aspect is starved — the bias
      activates there by design).

- [x] **F1 — seeker gimbal + look-angle limits**
      (2026-12-12, code `ab0ebcc`). The second unit of Track F and the first
      behavior-changing unit of the endgame program: a real seeker loses lock when the
      target leaves its gimbal; the model's did not. **The data:** one new field per
      missile type — `gimbalLimit` (rad, half-angle), the cone around the missile's axis
      the seeker can track within — declared by all 27 non-bomb data files and the four
      built-ins (the two bombs are exempt: unpowered, no seeker; the 0 default is the
      documented unlimited sentinel, like the zero ranges). Values take the wider of a
      sourced seeker field-of-regard and the type's `maxAspect` floor — the launch gate
      permits launching at up to that aspect and a missile launched along the launcher's
      heading starts with the target exactly that far off its axis, so a seeker narrower
      than the launch gate would waste legal launches: the AMRAAM family ±60° (1.047 rad
      — the source binds), the R-73's ±75° in-flight limit (1.309 — the source binds),
      the HOBS IIRs at ±90°+ (AIM-9X 1.6 = its aspect floor; ASRAAM/IRIS-T 1.8), and the
      R-27/R-77/SARH band at the floor (1.0–1.2); the invariant `gimbalLimit ≥ maxAspect`
      is pinned by the data tests (shipped band 1.047–1.8 rad, 60–103°). **One policy
      source (the B1 lesson):** `WeaponsGeometry.SeekerInGimbal` — the live fly-out and
      the gate's two-body prediction ask the same cone test, so they can never disagree
      on the geometry that decides lock. **The live fly-out:** the cone check joins the
      seeker-branch gate (range + seeker-live + in-cone) and reads the *true* target
      direction, not the seeker's estimate — the gimbal is a mechanical field-of-regard
      limit, a geometric fact about where the seeker can point relative to the missile's
      axis, not a sensor measurement (the range gate stays estimate-based; that is the
      acquisition story). Lock loss falls through to the existing guidance fallbacks
      (midcourse datalink for a radar-guided missile, pitbull, or a coast — an IR missile
      has no midcourse to fall back on, so it coasts), and re-acquisition rides the
      existing stale-track machinery (the 1.0 s track-stale reset + the type's re-acquire
      delay). **The gate:** the same cone on the two-body fly-out, with the consequence
      deliberately asymmetric and documented: a blind IR missile flies straight (the coarse
      stand-in for the live coast), a radar-guided one keeps the predictor steer (the
      coarse stand-in for the launcher's midcourse picture the live model falls through
      to). The gimbal limit joins the no-escape memo's type hash — a gimbal-only mutation
      must invalidate the cache (the T4.1(f) stale-entry rule). **Acceptance met — the F0
      report shifts measurably and physically-motivated (the abort clause does not fire;
      the 100-seed re-measure vs the epoch baseline):** the expired-short class — the
      dominant loss class (72% of the F-16 leg's 3340 shots) — moves its closest-approach
      geometry on every weapon the cone binds (AIM-9X 500 → 533 m on the F-16 leg, 430 →
      379 m on the F-22 leg; AIM-120D 943 → 923 / 955 → 929 m; R-77 900 → 915 m), the
      fuze class moves with it (R-73 median miss 10.4 → 12.1 m), and the loss classes
      re-organize where the cone bites (the R-27's pitbull count 204 → 223 — the
      gimbal-blind fall-through; the R-73's decoys 475 → 455 on the F-16 leg). The
      mechanism fires in battle, not just in the geometry tests: the cross-check's
      overshoot case (the AIM-120D tail 25 km) is the gimbal's signature — the missile
      passes behind the hard-turning defender at 55 m / 180°, loses lock, falls back on
      the midcourse picture, and resolves OutOfEnergy instead of re-homing into the
      terrain. Honest caveat: the shift is real but secondary — the expired-short class
      stays ~72% and ~0.9–1 km, so the gimbal is a fidelity layer on the endgame, not its
      dominant lever; F2/F3 (guidance completion, warhead/fuze) own that. The Pk moves
      both ways across the stale bands (the F-16's AIM-9X +21% — 0.04421 → 0.0535; the
      F-22's R-77 +29% — 0.02664 → 0.03437; the F-16's AIM-120D −6% — 0.0897 → 0.08451);
      the WWII leg is byte-identical (no guided missiles), and the SEAD leg barely moves
      (the AGM-88s are delivery-limited: 99/1600 kills, median Pk 0.948, expired 34.1 km
      short — unchanged). **Golden:** re-pinned (`3f7c2f1f…` → `1950d2a7…`) — the gimbal
      reshapes every terminal fly-out; intended and deterministic (the same-seed
      determinism canary passes). **The gate-vs-live cross-check re-baselined:** one row
      changes shape (the AIM-120D tail 25 km overshoot above) and the two beam rows drift
      ≤ ~1% (a beam shot starts ~90° off-axis — outside the 60° cone — so the fly-out now
      begins on the midcourse datalink solution); every verdict, reached flag, and the
      8/12 agreement count are unchanged. **The 20-seed pins re-derived mid-epoch** — a
      deliberate deviation from G1's stale-by-design: the F-track cadence keeps the PR
      gate's canaries green as the mid-epoch merge signal (the plan's organizing
      principle 2), while the 100-seed table and the bands stay deferred to the Phase 5
      epoch boundary (decision point 1): the F-16 leg's found set gains the AIM-120D and
      AIM-9X band checks (0.06358 under its floor; 0.05714 over its ceiling) and keeps
      the R-27 dead-weapon trip (139 shots, 0 damaging hits) + the R-73, while the Red
      kill rate no longer trips; the F-22 leg's AIM-120D anchor *closes* at 20 seeds
      (0.12105 ≥ 0.1 — the closure G1 saw and G3's re-shuffle lost) while its AIM-9X /
      R-73 / R-77 anchors stay open. **The Fox-2 canary moves to seed 6** (G1's
      precedent: seed 1 — G1's own re-pin — now closes at ~1866 s without an IR shot, a
      valid trajectory-sensitive outcome; 23 of the 24 seeds scanned produce the full ARH
      → SARH → IR progression; seed 6 pins it with margin: 6 IR shots, decisive at
      ~3484 s of the 80k-tick cap). **Validation posture:** the fast suite (Core 951 /
      Terminal 141 / Web 73 / MapGen 37) and the canary subset (14/14) are green; the
      100-seed guards moved on both BVR legs (the F-16's R-27 is dead again at 100 seeds
      — 0 damaging hits of 697, the epoch's two hits gone — and its AIM-9X climbs 0.9%
      over its stale band ceiling; the F-22's Red kill rate + R-73 + R-77 climb over
      theirs) — known-red nightly until the Phase 5 epoch re-derives the bands and pins;
      the anchor set is unmoved (9/20 in range — the same eleven failures, the values
      moved).

- [x] **F0 — endgame instrumentation: per-shot endgame capture and report**
      (2026-12-12, code `8382e59`). The first unit of Track F — measurement-first,
      no behavior change. The review's claim about the missile-Pk residual is that it
      is *kinematics, not guidance*; F0 is the measurement that proves or disproves
      it, per shot, before F1–F4 (seeker gimbal, guidance completion, warhead/fuze,
      countermeasures) touch the model. **The capture:** `Shot` now carries a trailing
      `Endgame` record (source-compatible — the positional `Shot(...)` constructions
      are unchanged): the closest point-to-point approach over the whole flight
      (`Missile.MinDistToTarget` — a pure per-tick accumulator in the guidance loop,
      placed before the terrain/area/expiry exits, so every outcome records the tick's
      approach), the target's peak G since launch, the endgame geometry at resolution
      (aspect — 0 = head-on, π = tail-chase; closing speed; LOS rate — from the *true*
      state: the spec's "seeker LOS rate" taken from the truth, because the seeker's
      noisy estimate is not the endgame the target experienced), the exact terminal Pk
      the fuze roll was tested against (passed from the fuze site — the record cannot
      drift from the physics), and the pitbull flag. Guns and bombs carry no endgame
      model (null — the honest output for the guns-only WWII leg is an explanatory
      line). **The report:** `EndgameReport` (`Validation/`) is a pure function of the
      shot records — per-weapon loss classes (shots that closed to the gate:
      kill/wound/Pk-failed, versus shots that never got there: expired/energy-out/
      left-area/terrain, with cross-cutting decoy/pitbull flags), the fuze-class
      geometry (median miss, median Pk, mean peak G, head-on/beam/tail aspect split),
      and the expired-class closest approach. `ValidationMatrix.Run` pools each
      battle's shot records into the aggregate; `--validate` renders the section per
      engagement, and `--endgame <file>` dumps the per-shot CSV (angles in degrees,
      invariant culture — the `--lockloss` pattern). **Acceptance met — the report
      explains why shots miss, and it refines the review's claim** (the 100-seed run,
      the authoritative report, is value-identical to the epoch baseline — zero drift;
      the golden is unchanged `3f7c2f1f…`: no events, no RNG, no feedback, and the
      fingerprint excludes missiles): expired-short dominates every weapon (71% of
      the F-16 leg's 3309 missile shots, median closest approach 500–990 m — the
      missile dies ~1 km short of presenting an endgame; the same story the
      gate/flyout disagreement tells), but countermeasure/guidance losses are the big
      secondary class for the IR/legacy weapons (R-73: 475/942 decoyed on the F-16
      leg, 709/1352 on the F-22 leg — over half; R-27: 201 decoyed + 204 pitbull of
      695), and the fuze-class failures ride honest low Pk at closed geometry (median
      miss 10–15 m; R-73's median Pk 0.055–0.059 — the roll fails as the model says
      it should). SEAD is delivery, not lethality: the AGM-88s die 21–34 km short of
      *stationary* sites (68–73% expired, 26% terrain), but when they reach the gate
      they kill near-certainly (median Pk 0.948; the C kills 99 of 106 fuze shots) —
      the 0.0619-vs-0.2 anchor failure is the flyout, not the warhead. Kinematics is
      confirmed as the dominant loss class; F1 (gimbal) starts from the expired class,
      F4 (countermeasures) from the decoy numbers, and the terminal-Pk residual lives
      where the report says it does: low-Pk rolls at the gate. **Validation posture:**
      nothing moved — the fast suite (Core 940 / Terminal 141 / Web 73) and the
      canary subset (incl. the golden) are green, and the 100-seed `--validate`
      reproduces every epoch-baseline measurement byte-identically (all engagements
      in band, as at the boundary's close).

- [x] **Phase 4 epoch boundary — the validation bands re-derived a fifteenth time**
      (2026-12-12, code `7aedc66`). The first epoch-boundary re-derivation under the
      cadence decision: the epoch groups the three behavior-changing units that landed
      since C7 — G1 (the aspect RCS), G3 (mass as state), H1 (the air-to-air radar
      horizon, latent fidelity) — and re-derives the validation data once for all three,
      from measurement, at both cadences. The merge block holds: nothing else lands
      between the boundary and its re-derivation, and the boundary closes with the full
      suite green (the plan's definition of done; the CI `workflow_dispatch` full job is
      the formal close-out run). No anchor moved (only F5 may move anchors), no `pk` data
      edit, no hand-edited blessing. **The epoch's measured moves** (100-seed
      `--validate`, the authoritative baseline): the F-16's edge shrinks (338/80 →
      311/95, ratio 4.23 → 3.27, decisive ends 92 → 54); the F-22's edge grows (394/84 →
      408/68, ratio 4.69 → 6.0, decisive ends 29 → 19); the WWII dogfight moves for the
      first time since C2 (349/207 → 363/208 — G3's prop burn re-shapes the attrition
      split: 164/17 crashes → 346/130, 213/395 landings → 98/233); the SEAD leg keeps its
      character (0/0, loss-free, 1.0 site/battle) but its ending moves (decisive ends
      100 → 0 — G3's burn/bingo re-shape pulls the dry-wing RTB off the C5 stand-down;
      the AGM-88E's salvo overkill shifts one shot: 0 → 1 kill of 1600). **The
      re-derivation** (`ValidationBands`, the same ±20% character-preserving rule): the
      two stale guards the epoch re-shuffle produced — the F-16's AIM-9X 1% under its C7
      floor, the F-22's R-73 12% under its — are absorbed (the ±20% rule's job); the
      0-floor/0-baseline pins and the SEAD structural pins hold. **The subset pins**
      (`MatrixPins`, re-measured at 20 seeds from the run's own found-sets): F16vMig29's
      guard set re-measures to `[Dead weapon (R-27), Pk (R-73), Red kill rate]`,
      F22vSu35's to `[Pk (AIM-120D), Pk (AIM-9X), Pk (R-73)]` (the R-77's mid-epoch
      failure absorbed), the WWII leg's anchor set gains the kill ratio (2.11 at 20 seeds
      vs 1.75 at 100 — sampling scatter around the 2.0 ceiling), F15ExvSamNetwork green
      at both cadences; the full-baseline guard sets are empty.
      `ValidationMatrixTests`' fixture moves to the epoch numbers (311/95, TTFK 423.1 s,
      the R-27's two damaging hits of 695 shots — measured via a throwaway project; the
      `--validate` report doesn't print damaging hits). **Both cadences green** (the
      100-seed matrix 4/4, the 20-seed subset 4/4), the anchor set unmoved (9/20 checks
      in range, as at C7), the golden unchanged (`3f7c2f1f…` — this unit moves validation
      data, not the model). The mutation checks stay green by construction. The
      T4.1(c) gate/flyout table is re-measured and moved to the epoch numbers per its own
      note (the F-16's AIM-120D disagreement 76.8% → 64.3%). Chronicle:
      `docs/validation-history.md`'s Phase 4 epoch entry; measured snapshot:
      `docs/validation.md`.

- [x] **H1 — air-to-air radar horizon: the curvature LOS gate on the air sensors**
      (2026-12-12, code `0734f98`). The first Phase 4 sensing unit: air-to-air LOS now
      respects Earth curvature, the same `GroundSensorSystem.RadarHorizon` geometry the
      ground radars have always used (same formula, same MSL-altitude convention, same
      horizontal-distance semantics — X4: compare against the X-Y range, not the 3-D
      slant). The gate sits beside the terrain march in `SensorSystem.UpdateContacts`
      (kept separate: the horizon is the global curvature limit, the ray-march is local
      obstruction), on the shared LOS path — so every line-of-sight sensor rides it:
      radar, visual, IR lock, IRST. (At the IR/IRST ranges — a few km — the horizon can
      never bind, but they are LOS sensors too, so they share the honest gate.)
      **Acceptance met:** the drop-out and re-appearance are pinned by three new sensor
      tests (a 100 m/100 km low pair drops out — it *would* have been detected before H1,
      the clutter-shrunk ~115 km effective range exceeding the 100 km slant; the same pair
      re-appears when the target climbs to 5 km, horizon 333 km; an 8 km cruise pair at
      100 km is unchanged, horizon 738 km — the gate binds only where it binds). And in
      the current canonical battles it never binds: the AI's 500 m minimum safe altitude
      keeps the mutual horizon ≥ 184 km (4124·(√500+√500)), above every radar range in the
      fleet except the Su-35 (200 km) and the Typhoon (185 km) — which never held a
      low-altitude geometry in the golden battle. So the golden is **unchanged**
      (`3f7c2f1f…` stands — no re-pin needed), all four canonical scenarios run
      byte-identical pre/post (Skirmish/WWII confirmed by stash-compare at HEAD;
      ModernBattle/ColdWar match the G3 chronicle's post-G3 numbers), the F22vSu35
      found-set — the one matchup carrying a 200 km radar — is byte-identical to G3's, and
      the fast suite is 1179 green. Scope note: the air→ground-emitter (SEAD) path keeps
      its pre-H1 behavior — air-to-ground is outside H1's declared air-to-air scope
      (recorded as a candidate follow-up).
- [x] **G3 — mass as state: TSFC burn, fuel-fall mass, stores weight and drag** (2026-12-12,
      code `7f72d16`). The first Phase 4 fidelity unit: fuel stops being a timer.
      `Aircraft.Mass` is now derived — baseline mass (full fuel + default loadout) minus
      burnt fuel minus spent stores — and every turn limit reads the live mass, so a jet
      grows lighter, and turns better, as its sortie burns down. The flat `fuelBurn` is gone
      (model, loader, all 34 data files); `AircraftModel.Tsfc` is required. Calibration is
      **pacing-preserving by derivation**: each airframe's `tsfc` comes from the established
      `fuelBurn` figure (jets `fuelBurn·9.81·3600/militaryThrust` kg per kgf·h, props
      `fuelBurn·3600/propPower` kg per kW·h), so the reference condition — full throttle at
      military power, sea level; props: full shaft power — burns exactly the old rate for all
      34 airframes (verified per-file, pinned by `Reference_Condition_Burn_Matches_The_
      Established_Rate`). The provenance is documented as derived/game-pacing, not published
      engine data (the jet figures sit below the published dry TSFC ~0.75–1.2 1/h, the prop
      figures above piston bsfc) — re-calibration against published data is a separate future
      unit. The burn shape follows the engine: jets ride the live `EffectiveThrust` (throttle,
      √ρ falloff, damage, AB) times the new `FlightModel.AfterburnerTsfcFactor` (1.3 — the AB
      total burn stays close to the old flat 2.2× at the typical thrust ratio, so the AB
      dashes do not silently re-time); props burn shaft power × throttle with no altitude
      factor (a supercharged engine holds rated power — the documented divergence from the
      old blanket 0.55+0.45ρ factor). Stores join the ledger: `Loadout.Consume` tracks
      `SpentStoreMass` (the 5 C5 missiles gain sourced `launchMass` — AGM-88C/E 360, CBU-87
      430, Mk-82 227, Kh-31P 600) and `Loadout.StoreDragArea` adds the carried stores' drag
      area (declared `cd0 × referenceArea`, else a 0.06 m² fallback) to the live integration
      and the sustained-turn limit; gun ammo stays in the baseline (rounds are a few kg).
      **Acceptance met:** the bingo-fuel jet turns measurably better
      (`Bingo_Fuel_Jet_Turns_Measurably_Better_Than_The_Full_Fuel_One` — a half-tank Fencer:
      sustained rate +~19% at 200 m/s, instantaneous +~20% below corner speed, deeper
      sustained bank); the EM sanity check holds (`EmEnvelopeTests` 3/3 green — the t=0
      identity, full tank ⇒ `Mass == Model.Mass` exactly, keeps the battle-start physics the
      envelopes were calibrated against); the matrix re-derives at the epoch boundary per the
      cadence decision (the 20-seed found-sets — 3 drifting legs — are captured in the
      validation-history G3 chronicle for that re-derivation). `MassAsStateTests` (new, 7
      tests) pins the identity, the pacing anchors, the burn shape, and the store ledger; the
      G5 `tsfc` invariant un-skips green. Golden re-pinned (`8a3a9120…` → `3f7c2f1f…`) —
      every jet grows lighter as it burns, moving the launch timing, the merge geometry, and
      the end state; intended and deterministic. `DefenderPolicyCrossCheck` re-pinned from
      measurement (all 12 verdicts and the 8/12 agreement intact; one row's maneuver count
      7 → 6, the rest ≤ ~1%). Pacing measured pre → post across the four canonical scenarios:
      Skirmish 75.2 → 59.9 min (8 → 2 engine-offs), ModernBattle 58.7 → 14.4 (11 → 0), WWII
      12.0 → 12.5 (4 → 2), ColdWar 26.6 → 31.2 (5 → 5) — the rates are preserved by
      construction; the battle-length spread is the deterministic-battle chaos any physics
      re-model moves, recorded as measurement, not chased as a regression. Merge signal: fast
      suite green (1179), the 10 non-matrix canaries green, the Fox-2 canary stays on seed 1.
- [x] **G4 — EM-diagram validation** (2026-12-12, test `e60230d`; test-only, no behavior
      change). The review's data-calibration ask (item 2) closes with the turn check:
      `EmEnvelopeTests` puts each of the 33 real airframes' sustained and instantaneous turn
      at 5 km and 10 km against a plausible envelope for its era, so a bad thrust/drag/mass/
      wing-area number is caught at the airframe level instead of surfacing as a strange kill
      ratio 100 seeds later — and G3's acceptance ("no airframe violates its EM sanity check")
      now has the check it points at. Sustained is the peak of `SustainedTurnRate` over a
      military-power sweep (the strict "sustained" reading — afterburner off); instantaneous is
      `InstantaneousTurnRate` **at corner speed**, where the wing's lift capacity equals the
      structural G-limit, so the evasion card's 1.8× transient factor (`HardGFactor`) is nulled
      by the lift cap and the property returns the airframe's *physical* max-G turn — the
      published-EM-comparable number, not the policy-inflated F-pole peak. A third test applies
      the T4.2c invariant to the whole roster: turn rate falls with altitude. A true per-type
      EM diagram is published for only a handful of types, so — refusing the fabricated
      precision G1 and G2 did — the envelope is a physics-anchored plausibility band per era
      (bounds argued from thrust-limited sustained turn, G-limit/wing-loading-limited
      instantaneous turn, and the known extremes; the Zero's ~35°/s corner-speed peak sets the
      prop ceiling), with the margins as the documented tolerance. Acceptance met: every
      airframe is inside its era envelope at both altitudes; the dated exception list is empty.
      Test-only — golden byte-identical (`8a3a9120…`, no re-pin, no matrix drift), fast suite
      922 passed / 1 skipped (the G3 gap). Carried forward, not fixed: the Bf 110's wing area
      (52.3 m²) gives a wing loading (111 kg/m²) below the Zero's (128) — anomalous for a heavy
      twin, but the published figure is ambiguous (its declared stall speed is only consistent
      with the larger area), so it is not asserted as an error; a sourced data review is the
      place to settle it.
- [x] **G2 — IRST completeness** (2026-12-12, verification; no code change). The plan's
      "`irstRange` for every airframe that carries one historically" turns out to be already
      satisfied — G5's pre-written completeness test found the data historically correct when
      it pinned the invariant — so this unit is the verification + record, landed with no
      data/code change (nothing moved: no golden re-pin, no matrix drift). Measured: **17/34**
      airframes carry `irstRange` — exactly the seventeen modern jets, pinned per-value by
      `AircraftDataTests.IrstData` (10–18 km, the plausible band) — and the other **17/34**
      (8 WWII props, 8 early cold-war jets, the fictional Fencer) correctly omit it: none of
      those eras fitted an IRST, and the Fencer's absence is an explicit design choice (it
      fields IR missiles but no search set; IR employment still works via the seeker/radar
      cue). The `PreIrstEra` roster (`DataCompletenessTests`) is what turns "no IRST" from a
      forgotten field into an explicit decision — a modern jet that omits `irstRange` fails
      instead of silently defaulting to 0, and a pre-IRST airframe that grows one fails the
      other half; both halves green (26 tests). The sensor model consumes the data
      (`SensorSystem` scales `IrstRange` by weather × aspect × altitude). The per-value
      sourcing is bounded (no public aspect-resolved IRST numbers for most of these types),
      so the honest band + explicit roster is the outcome — the same principle G1 applied to
      aspect RCS. Fast suite green (919 passed, 1 skipped = the G3 gap).
- [x] **G1 — aspect RCS across all 34 airframes** (2026-12-12, code `23e8678`). The first
      Phase 3 fidelity unit and the first behavior-changing unit since C7: every airframe
      now declares a complete front/side/rear anchor set or an explicit `generic:true`
      rationale — the G5 invariant, un-skipped and green. The 7 sourced stealth/semi-stealth
      anchor sets are untouched; the 18 conventional jets (cold-war + modern) carry the
      documented aspect model — front 0.5×, side 1.5×, rear 0.8× the scalar `rcs` (standard
      planform ratios, engineering estimates: no published aspect-resolved RCS exists for
      conventional fighters, so the model adds the aspect structure honestly rather than
      inventing per-airframe numbers — the plan's G1 sourcing risk note, exercised as
      written); the 8 WWII props + the fictional Fencer are `generic:true` (loader-inert —
      the loader's default JSON options ignore unknown properties; the field is the
      explicit rationale the invariant requires). Golden re-pinned (`50f5a2f1…` →
      `8a3a9120…`): nine of the canonical ModernBattle's twelve types now declare anchors,
      so detection is a function of the target's attitude — the launch timing, merge
      geometry, and end state all shift; intended and deterministic (the same-seed
      canary passes). The 20-seed matrix drift is measured and the pins left **stale by
      design** until the Phase 4 epoch boundary (`MatrixPins`' doctrine): the AIM-120D Pk
      anchor **closes** on both BVR legs (the known gap narrowing — C7 had 0.0879/0.09381
      against the 0.1 floor), F16vMig29's R-27 dead-weapon guard goes quiet (its first
      damaging hits; still 0 kills, the anchor keeps failing), and F16vMig29 gains a new
      TTFK floor miss — median 396.9 s vs the 400 s floor, 0.8% under (the first kill
      arrives marginally earlier); SpitfirevBf109 + F15ExvSamNetwork stay byte-identical.
      The F22vSu35 ratio anchor (≥ 1.5) **passes** — the acceptance's asymmetry band holds,
      now from aspect-aware physics (2.45–3.66× range advantage by aspect). The Fox-2
      canary moves to seed 1: the canonical seed's trajectory now fights through to a guns
      merge without an IR shot (G1 strengthened the BVR picture; the pilot fires the
      longest-range weapon in envelope) — a valid trajectory outcome, not a regression
      (measured: IR still fires in ColdWar ×10, Skirmish ×10, and 4 of 5 modern seeds).
      `AircraftDataTests` pins the 7 + 18 + 9 = 34 partition and the exact 0.5/1.5/0.8
      ratios; `DefenderPolicyCrossCheckTests` re-pins its two beam-25 km divergence maxima
      from measurement (~0.5%; all 12 verdicts and the 8/12 agreement intact). Measured
      snapshot + drift found-sets: the G1 chronicle in `docs/validation-history.md`.
- [x] **G5 — data-completeness tests pin the G1–G3 invariants** (2026-12-12, code
      `a2d0c76`). The plan's "do first so the work is pinned": the data-completeness
      contract is written before the fidelity units fill the gaps, so each unit lands
      against a pre-written invariant instead of redefining "complete" as it goes.
      `tests/AirCombat.Core.Tests/DataCompletenessTests.cs` reads the **raw**
      `data/aircraft/*.json` — not the loaded `AircraftModel` — so it sees fields the
      loader does not parse yet (G1's `generic`, G3's `tsfc`); that is deliberate, the
      contract precedes the schema. Per-invariant status at landing:
  - **G1 (aspect RCS) — red, `Skip`-ped.** 27/34 airframes declare neither a complete
    front/side/rear anchor set nor a `generic:true` rationale (the 7 with anchors: F-22,
    F-35A/C, Gripen, J-10C, J-20, Rafale). Un-skips when G1 gives each airframe an anchor
    set or an explicit rationale.
  - **G2 (IRST) — green `[Fact]`.** The data is already historically correct: all 17
    modern jets carry `irstRange > 0`, and the pre-IRST-era roster (8 WWII props + 9 early
    cold-war jets) carries none — all 17 **omit** the key rather than writing `0`, which is
    exactly the ambiguity the unit resolves. The test pins the roster (keyed by file stem)
    so "no IRST" becomes an explicit decision: a modern jet that forgets the field fails
    here instead of silently defaulting to 0.
  - **G3 (mass as state) — red, `Skip`-ped.** No airframe declares `tsfc` (the
    thrust-specific fuel consumption that replaces flat `fuelBurn`); the field name is
    provisional — G3 owns the data-model design. Un-skips when G3 lands it.
  - Fast suite green (917 passed, 2 skipped); build warning-free. The two reds are the
    "current gaps" the G5 acceptance requires — they fail the test, and the `Skip` keeps
    the suite green until the units land.

- [x] **J4 — CI: Windows golden leg + the Playwright job** (2026-12-12, code `dbaf533`;
      follow-ups `5673a60`, `2fba61f`, `e3b9a03`). The two CI legs decision 3 recommended: the
      cross-platform determinism check now runs on the platform that produced the golden —
      on **both hosts**, once the origin got its own Windows runner — and the published WASM
      finally executes in a browser (E5, C8's residual), mirror-only. **No C# changed**; the
      golden and the fast suite are untouched (1,163/0, build warning-free).
  - **Windows golden leg** (`ci.yml` → `golden-windows`): the golden constant was computed
    on Windows; the Linux `canaries` leg proves Linux still matches it, and this job proves
    the platform that produced it still does. Only the golden facts run (Core + test
    project — the WASM toolchain is not part of the check). The matrix is split across
    workflow jobs on purpose (running every canary on Windows would quadruple the gate for
    one test). It runs on **both hosts**: the origin's self-hosted runner registers with the
    `windows-latest` label, so no host guard is needed — and the first real Windows run went
    green in **49 s** (`2fba61f`). Getting there took two fixes the runner itself proved:
    the runner user cannot write to setup-dotnet's default install root
    (`C:\Program Files\dotnet` — two 9 s failures), and `dotnet-root` is *not* a
    setup-dotnet input (the warning listed the valid ones); `dotnet-install` honors the
    `DOTNET_INSTALL_DIR` environment variable, so the SDK now installs into the workspace.
    A third change removed the download entirely (`e3b9a03`): both hosts ship a .NET 10
    SDK, so the job now picks the newest pre-installed 10.x and writes a **job-local**
    `global.json` pinning it — the pin matters because with no `global.json` the CLI
    resolves to the *newest* SDK on the machine (a preview 11.x on the origin), and
    `Directory.Build.props` runs `AnalysisLevel=latest` + `TreatWarningsAsErrors`, where
    a newer analyzer set could fail the build for reasons unrelated to the check. The repo
    stays unpinned; every other job keeps its `setup-dotnet` 10.0.x. `setup-dotnet` remains
    a conditional fallback (with `DOTNET_INSTALL_DIR`). The leg went **49 s → 20 s**.
  - **In-browser smoke** (E5 — `.github/workflows/browser.yml` + `tests/browser/`): publishes
    the same bundle E2 deploys, serves it with a MIME-correct static host (`serve.mjs` —
    `application/wasm`, 404 on missing files, and deliberately **no SPA route fallback**:
    Pages is static and `StaticWebAssetSpaFallbackEnabled` is false, so the job exercises
    what the deploy actually serves), and boots it in headless Chromium. The test asserts the
    shell comes from the WASM (title + E4's version chip), a live frame (HUD clock advancing,
    the five stat rows, the squadron list, the ground diamond, a projected aircraft dart),
    and a clean console — a runtime break (missing .wasm, JS-host regression, interop
    failure) turns the page red. Failure artifacts (screenshot + trace) upload on red.
  - **Opt-in locally, dependency-free for the .NET loop:** the Node project is not part of
    `AirCombat.slnx`; `dotnet build`/`dotnet test` never touch it. The toolchain and the
    "prove it catches a broken bundle" recipe live in `tests/browser/README.md`.
  - **Acceptance measured:** the browser test passes on main's published bundle (**3.0 s**)
    and fails on a copy with the runtime wasm removed (**30.4 s** — the app never boots and
    the 404 is logged); the golden facts run 2/2 (3 s); the fast job stays ~1 min (untouched);
    `npm ci` from the committed lockfile works (Playwright 1.66.0 pinned). The Windows leg
    is proven on the origin's own runner (green, 49 s); the browser leg stays mirror-only
    and first executes on the next mirror sync (it correctly skips at Gitea).

- [x] **J5 — Suite runtime: PR subset + nightly full** (2026-12-12, code `69401bd`). The
      every-push suite ran the full 100-seed validation matrix plus both mutation checks
      (~10 min in CI). The PR gate is now a fixed 20-seed slice of the same baseline plus
      every canary; the full matrix and the mutation checks run nightly, on dispatch, and
      before a release. **The 100-seed pins are unchanged** — the nightly run asserts
      exactly the same failing guard/anchor sets as before the split.
  - **One test, two cadences.** `MatrixPins` holds the pinned failing sets keyed by seed
    count (20 = the PR subset, seeds 1000–1019; 100 = the nightly baseline);
    `OutcomeDistributionTests` reads `AIRCOMBAT_MATRIX_SEEDS` (default 100), so the same
    four tests serve both jobs with no second copy and no second code path. Both
    mismatches are reported in one failure, which is also the re-derivation measurement.
  - **The subset is coarser, and pinned as such.** At 20 seeds the F-16vMig29 guard shows
    three 20-battle sampling trips (the R-27 dead weapon and the AIM-9X/R-73 Pk bands) and
    F22vSu35 one (the AIM-9X ceiling); the anchor gaps are the full baseline's. The pin
    comments say so — the 100-seed cadence is the authority for model gaps, and both tables
    are re-derived together at the epoch boundary.
  - **The mutation checks are `Category=Nightly`.** They keep the 100-seed baseline because
    the test's own rationale (a smaller sample makes the *unmutated* matrix trip sampling
    guards, so "the matrix fails" stops being discriminating) is exactly why they cannot be
    subsetted. `release.yml` now runs the full suite before cutting artifacts, so a release
    still passes the plan's pre-release gate.
  - **CI is three tiers** (`.github/workflows/ci.yml`): `fast` (`Category!=Slow`) and
    `canaries` (`Category=Slow&Category!=Nightly` + `AIRCOMBAT_MATRIX_SEEDS=20`, **1m 02s**
    locally) on every push/PR; `full` (no filter) nightly at 03:17 UTC and on
    `workflow_dispatch` — which is also the epoch boundary's close-out run. The event name
    joined the concurrency group, so a push cannot cancel the nightly.
  - **Tests and acceptance measured:** +14 `MatrixPinsTests` (parse/default/reject +
    coverage of every canonical engagement at both cadences). The 20-seed matrix is 40 s;
    the 100-seed baseline 3m 22s (18/18); the mutation checks 1m 51s / 1m 45s;
    full suite 1182/0; fast 1,163/0; build warning-free; golden untouched.

- [x] **J2 — Split `MissileKinematics.cs`** (2026-12-12, code `c03faa3`). The last
      1,048-line weapon file becomes a stable facade plus three collaborators, in three
      behavior-preserving commits. **The public surface is unchanged**; the golden and the
      gate-vs-live cross-check's PIN lines are byte-identical.
  - **Aero first** (`d6b3e09`): `MissileAero` takes the pure energy/drag model — mass flow,
    thrust, the shared atmosphere and wave-drag shapes, drag (with the T4.1a current-mass
    induced term), the aero-g limit, the speed integration, and the exhaustion end
    condition. No RNG, no state.
  - **Gate + intercept model** (`c705241`): `MissileEnvelope` takes the launch gate — the
    integrated max range, the memoized no-escape range, the geometry-class key, the
    canonical inputs, and the FNV type hash (the memo remains a pure function of the key,
    so determinism never depends on which caller computed a class first).
    `MissileIntercept` takes the gate's two-body check — the representative defender (the
    live `DefenderProfile` card instantiated with the gate's airframe and reflex) against
    the coarse lead-point predictor, the shared energy model, and the swept fuze. B1's
    single source holds: the defender *policy* is still `AI/DefenderProfile`.
  - **Two dedups fall out:** both gate classes use the J1 `WeaponsGeometry.PointToSegment`
    instead of their own copies, and its new `AngleBetween` replaces the gate's private one.
  - **Tests follow the seam** (`c03faa3`): `MissileKinematicsTests` (736 lines, 57 tests)
    becomes `MissileAeroTests` (41) + `MissileEnvelopeTests` (16), with the shared fixture
    missiles in `MissileTestTypes`. Count unchanged; the cross-check now names
    `MissileIntercept`, the class that owns `Intercept`/`DefenderSample`.
  - **Acceptance measured:** golden byte-identical; gate-vs-live PIN lines unchanged; fast
    suite 1,149/0; build warning-free. `MissileKinematics` is now an 82-line facade, and no
    file under `Weapons/` exceeds 666 lines.

- [x] **J1 — Split `WeaponsSystem.cs`** (2026-12-12, code `35748f5`). The review's
      "1 454 lines mixing missiles, bullets, bombs, ARMs, terminal Pk and damage" becomes a
      coordinator plus nine collaborators, along the B2/`PilotRadio` pattern, in four
      behavior-preserving commits. **The public surface is unchanged** — every caller and
      test still goes through `WeaponsSystem`.
  - **The leaves first** (`5927c6c`): `Lethality` (terminal-Pk, the W3(b) warhead
    consequence, attrition damage), `ShotRecorder` (T3.5 shot records + the R9 lock-loss
    diagnostic — still RNG-free), `MissileTargets` (aircraft-else-ground-unit id
    resolution), `WeaponsGeometry` (the swept-proximity point-to-segment test).
  - **Employment** (`19bb486`): `Guns` (fire gate, fire-rate accumulator, W5 aim error,
    C2 swept hits), `Bombs` (C5 release, the gravity parabola, blast area), `AntiRadiation`
    (the ARM release + the seeker's emitter logic and SAM-first re-selection).
  - **The rest of the seam** (`08a7852`): `MissileEmployment` (the honest air + SAM gate
    and the shared `BuildAndLaunch`) and `MissileGuidance` (the per-tick fly-out: seeker,
    midcourse, pitbull, loft, energy, swept fuse, the terminal-Pk roll, the PN steer);
    `StaleTrackGap`/`IlluminationGimbal` move with the code that reads them. The
    coordinator is now **128 lines**.
  - **Tests follow the seam** (`35748f5`): the 1,959-line, 62-test `WeaponsSystemTests` is
    five files — launch, guidance, terminal-Pk, guns, lethality — one per collaborator, so
    a regression points at the class that moved. Count unchanged: 62.
  - **Acceptance measured:** golden byte-identical (`DeterminismTests` incl. the 80k
    canaries), the gate-vs-flyout cross-check and SEAD/TacView canaries green, fast suite
    1,149/0, build warning-free. No assertion moved across a seam and no gate anchor was
    touched (W6).

- [x] **CI green on both hosts — and the bug the annotations exposed** (2026-12-12,
      code `94c6c96`). The mirror's full suite had never passed: its logs are
      admin-only through the API, so the pipeline was taught to explain itself, and
      then it named a real defect.
  - **Gitea was missing ICU** (`d77bdee`): both jobs now install `libicu-dev`; the
    full suite completed there for the first time. The Gitea host also reads
    `.github/workflows`, so the Pages job's repository guard keeps it skipped there.
  - **Self-diagnosing CI** (`74dd984`): `Test (full)` tees the run through a log and,
    on failure, emits the failing test names + assertion text as a public
    `::error` annotation. The first annotation paid for itself immediately.
  - **The GitHub failure was not the benchmark.** The annotation named
    `WebBundleSmokeTests.Dev_Server_Serves_The_Viewer` — `GET /` on the dev server
    returned 500. `62289bc` attaches the dev server's drained stdout/stderr to any
    failed request; the next run named the cause:
    `AmbiguousMatchException: The request matched multiple endpoints — Fallback
    {*path:nonfile}`.
  - **Cause + fix** (`94c6c96`): the csproj set `StaticWebAssetSpaFallbackEnabled=true`.
    On SDKs that honor the property the static-web-assets system adds a
    `{**fallback:nonfile}` endpoint while the Blazor dev server already registers its
    own — two fallbacks on one route, so every page of `dotnet run` 500s. The host's
    SDK pack (10.0.15) predates the property, so it was silently inert here and on
    the Gitea runner — which is why it looked runner-specific rather than like a
    broken app. Set to `false` with the reasoning in the csproj: the deployed site
    is static (Pages), where a route fallback has no meaning, and the dev server's
    own fallback still satisfies the C8 deep-link test.
  - **Verification at `94c6c96`:** GitHub CI success in 12m 32s (fast + full suite —
    the first fully green full suite on that runner); Gitea fast 1m 05s, full suite
    9m 47s; Pages redeployed with its live smoke passing; local full suite 1,168/0.
    The perf-budget hypothesis (`ScaleBenchmarkTests`) was wrong — the annotation,
    not a benchmark guess, resolved it.
  - **A side effect worth keeping:** the mirror's brief private window disabled Pages,
    and switching back to public did not restore it — the `configure-pages
    enablement: true` step re-enabled and redeployed on the next run. The "no manual
    repository setting" claim in E2 holds even after a visibility change.

- [x] **E2 — Host the WASM viewer: a public demo URL** (2026-12-11, code `f1162ef`).
      The plan's "a URL is worth more than any feature": the viewer runs the simulation in
      the browser, so the URL is the discovery surface.
  - **Live at** `https://javabits-github.github.io/aircombat-battlesim/` (GitHub Pages on
    the mirror — decision 5). The first run enabled Pages via `configure-pages`
    (`enablement: true`), so no manual repository setting was needed.
  - **Deploy:** `.github/workflows/pages.yml` — `dotnet publish src/AirCombat.Web` →
    upload `bundle/wwwroot` (the C8-verified self-contained site; the publish root's
    host-only artifacts — `dotnet.js`, `web.config`, the runtimeconfig — stay out) →
    deploy. Guarded to the mirror (`github.repository ==
    'javabits-github/aircombat-battlesim'`) because the Gitea host also reads
    `.github/workflows`; verified there: the job skips.
  - **Acceptance, measured on the live URL:** shell 200 with `<div id="app">` and the SRI
    `integrity` intact; the fingerprinted bootstrap resolves; the runtime wasm and the
    app/core assemblies resolve (`dotnet.native.*.wasm`, `AirCombat.Core.*.wasm`,
    `AirCombat.Web.*.wasm`). The same checks run as the workflow's smoke step after every
    deploy, so a broken bundle fails the deploy, not the visitor.
  - **Subpath fix:** the shell's base went `<base href="/">` → `<base href="./">` — the
    viewer is single-page (no router), so the same bundle serves from the dev server's
    root and from the Pages project subpath; an absolute base 404s every asset there.
    Pinned in `WebBundleSmokeTests`. README links the demo.
  - Behavior-preserving for the sim: the web front-end's shell only; local full suite
    1,168/0.

- [x] **E3 — The GitHub mirror: off-site copy, sync, restore drill** (2026-12-11,
      code `0f4d7a4`). Decision 5 resolved: the mirror is GitHub — the review's adoption
      finding (one host, one author, no off-site copy) is closed.
  - **Mirror live:** `github.com/javabits-github/aircombat-battlesim` carries the full
    history (236 commits, same HEAD `f9fc74f`) plus the historical Track branches
    (all merged into `main` — the pointers are preserved markers).
  - **Sync:** `scripts/mirror.sh [remote]` — the plan's named mechanism (main + tags;
    credential-helper auth, no token in the script); runnable now or from a scheduler.
  - **Restore:** `scripts/restore-drill.sh [remote]` + `docs/restore.md` — the written,
    runnable drill (the plan's acceptance): fresh clone of the mirror → history
    completeness (same HEAD + commit count + all tags; fails loudly if behind) → build +
    fast tests from the clone. **Passed 2026-12-11:** 1,149/0 from a fresh clone. The
    procedure covers all four scenarios (primary lost → promote the mirror; both lost →
    any clone; mirror lost → re-push; bad push → reset from the other host).
  - Plan: E3 ✅, decision 5 adopted, decision 3 unblocked (the mirror *is* GitHub),
    solo-bus risk mitigated; status.md + README (mirror link + doc index) + AGENTS (the
    two commands).
  - Behavior-preserving: no code change; golden untouched.

- [x] **E1 — Release binaries + a `dotnet tool`** (2026-12-10, code `17cfab0`).
      Decision 4 resolved as recommended (both forms) — "play" no longer means "install
      the .NET 10 SDK".
  - **Tool form:** the terminal csproj packs as a .NET tool (`PackAsTool`, command
    `aircombat`, version from E4's single `<Version>` source) with all simulation data
    inside the package; verified end-to-end — `dotnet tool install -g` then
    `aircombat --version` + a battle from a non-repo cwd, no checkout needed.
  - **Binary form:** `scripts/publish-release.sh [version]` produces the four
    self-contained single-file terminal builds (linux-x64, win-x64, osx-arm64, osx-x64 —
    all cross-published from one Linux host), each with `data/` beside the exe, plus the
    nupkg and `sha256sums.txt`. Its built-in acceptance step is the plan's E1 criterion:
    the linux binary runs the canonical 20000-tick battle on a stripped PATH with no
    .NET installed — passed.
  - **Release page:** `scripts/create-release.sh <tag>` cuts the page on the Gitea host
    via its REST API (description = E4's CHANGELOG-delta notes, so page and CHANGELOG
    can't disagree; uploads every artifact) — needs `GITEA_TOKEN`; `release.yml` runs it
    on `v*` tags when the secret is set, and warns + skips (cut by hand) when it isn't.
    The first cut is the `v0.1.0` act.
  - README: the no-SDK path (download + unpack + run) + the tool install + `--version`
    in the options table; AGENTS: the three new commands; `artifacts/` gitignored.
  - Behavior-preserving (E-track rule): no simulation change; golden untouched. Build
    warning-free; fast suite 1,149/0; tool install, non-repo battle, and the binary
    acceptance all verified end-to-end.

- [x] **E4 — Versioning + release notes: one version source, surfaced everywhere**
      (2026-12-10, code `31f1e9b`). The plan's Phase 0 versioning unit — binaries
      without versions are not supportable (the review's adoption finding).
  - **One source:** `Directory.Build.props` gains `<Version>0.1.0</Version>` — every
    project (core, front-ends, tools, tests) derives its assembly versions from it;
    `AirCombat.Core.BuildInfo` reads it at runtime (informational version,
    source-revision suffix stripped, "dev" fallback), so no front-end hard-codes a
    version string that can drift from the build.
  - **Surfaced:** the terminal gains `--version` (`AirCombat.Terminal 0.1.0`, exit 0,
    short-circuits any combination; usage line updated); the web HUD's top bar shows
    the version chip beside the title. Pinned: `BuildInfoTests` (shape, not value —
    the contract both front-ends and the tag workflow rely on), `CliParseTests` (flag
    + combination), `ProgramTests.PrintVersion` (console capture).
  - **Release notes:** `scripts/release-notes.sh [tag]` extracts the CHANGELOG delta
    between the previous tag and the given tag (first release: the whole body) —
    git-native, convention-free (the CHANGELOG has no version headings by design);
    verified on all three paths (no-tags error, first-release body, two-tag delta).
    `.github/workflows/release.yml` runs on `v*` tags: build → fast suite → verify
    the built binary's `--version` matches the tag → notes to the job summary. No
    third-party actions beyond the two CI already proves; the release *page* (binaries
    + checksums + the `dotnet tool`) is E1's, on top of this workflow.
  - Behavior-preserving (E-track rule): no simulation change; golden untouched. Build
    warning-free; fast suite 1,149/0; web-bundle smoke 2/2; `--version` end-to-end.

- [x] **Docs: J3 — `docs/status.md`, the current-state one-pager** (2026-12-10). The
      review's finding (10): the docs are chronology-first — the CHANGELOG is the primary
      source and there is no current-state summary. `docs/status.md` is the living
      one-pager: the missile model (catalog, PN guidance, terminal Pk, countermeasures),
      sensing/EW/weather/damage, the validation posture with the pinned failing set, the
      `Tuning.cs` knobs, the eight open decisions, and where the work is. Linked from the
      README (first in the doc index) and AGENTS.md ("Where things live"); the plan's J3
      is ✅. The update rule ships with it (the plan's definition of done): a unit that
      moves the model, an anchor, a knob, or a decision updates the page in the same
      commit. Docs-only; no code or golden change.

- [x] **Docs: the 2026-12-10 whole-project review + its implementation plan**
      (2026-12-10). The post-Track-C review, grounded in the source, the data files and the
      pinned baselines — verdict: **engineering A−, model fidelity B, content B+, adoption
      D**. `docs/review-2026-12-10.md` (findings + evidence + realism/feature
      recommendations); `docs/review-2026-12-10-plan.md` (the live work plan — Tracks E–K,
      decision points, execution order, measurement epochs). The plan absorbs the three
      units still open from the 2026-12-09 plan: **C3 → F1–F5** (the endgame program:
      seeker gimbal, guidance completion, warhead/fuze lethality, countermeasure
      discrimination, and a close-or-re-anchor decision), **D2 → E1** (release binaries +
      a `dotnet tool`), **D1 → E3** (the mirror). Headline findings: the gate is
      permanently red by design (eight Pk anchors below the floor), IR remains
      near-non-lethal (R-73 ~1.3%, R-27 0/584), the airframe data is coarse (19/34 generic
      RCS, 7/34 aspect anchors, 17/34 IRST, static mass), no air-to-air radar horizon, no
      weather volumes, ships invincible, damage is one scalar, and adoption is the weak
      point (no binaries, no hosted viewer, one host). None of it is a research problem;
      Phase 0 is behavior-preserving.

- [x] **C8 — WASM bundle smoke test: the published artifact is exercised**
      (2026-12-10, code `6e22601`). The last substantive Track-C unit — the web
      front-end's tests pinned its C# *logic*; these pin the *deployed artifact* itself.
  - **Publish integrity** (`Publish_Produces_A_Complete_Web_Bundle`, Slow): `dotnet
    publish` must produce the complete .NET 10 WASM bundle — the fingerprinted `.wasm`
    assemblies (app + Core + CoreLib + the full framework set + `dotnet.native.*.wasm`,
    the Mono runtime), the JS host (`blazor.webassembly`, `dotnet.runtime/native`),
    `.gz` + `.br` siblings for every served asset, the ICU data, a valid `runtimeconfig`
    (net10.0), and index.html with the wiring resolved (no fingerprint placeholders, SRI
    on the host script). The embedded data is byte-scanned inside the published app
    assembly — the published assemblies are true wasm binaries (not loadable PEs), and
    the resource names are plain UTF-8 (the lowercase data/ file names, per the csproj's
    LogicalName convention).
  - **Dev-server serving** (`Dev_Server_Serves_The_Viewer`, Slow): the real `dotnet run`
    (no launch profile — launchSettings pins 5164, which a developer's own dev server may
    hold; the test takes the random port WasmAppHost announces) must serve the app shell
    (`<div id="app">`), the fingerprinted bootstrap script, the app's own assets, the
    runtime wasm (HEAD), and the **SPA deep-link fallback**
    (`StaticWebAssetSpaFallbackEnabled` — an unknown route serves the shell, not a 404),
    then the process tree is torn down.
  - **Zero new dependencies** — Process + HttpClient + a byte scan; both tests are Slow
    (~10 s together). **Residual gap (documented):** nothing *executes* the WASM in a
    browser — no browser tooling in this environment or CI, and the plan sized C8
    low-risk; a Playwright headless-browser test is the follow-up if in-browser execution
    ever needs pinning.

- [x] **Security: the WebAssembly package bump — CVE-2026-136568**
      (2026-12-10, code `7462311`). The NuGet audit database gained a high-severity
      advisory the same day (GHSA-rqwp-67g9-2w53 / CVE-2026-136568 — ASP.NET Core
      validation DoS, CVSS 7.5, patched in 10.0.16) covering
      `Microsoft.Extensions.Validation 10.0.0`, a transitive of
      `Microsoft.AspNetCore.Components.WebAssembly 10.0.0` (via Components.Forms) — the
      Web project's only package reference. Under the repo's warnings-are-errors policy
      the audit's `NU1903` is a build error: from the advisory landing, the whole
      solution — and CI — could no longer build or restore. The fix is the advisory's
      own: bump the single PackageReference to 10.0.16 (patch-level, no API or behaviour
      change; Core is zero-dep and untouched). Found while sizing C8 — `dotnet publish`
      of the web bundle failed at restore. Debug + Release builds clean, fast suite
      1 144/0, no other project's packages flagged by the refreshed audit.

- [x] **C7 — radar sweeps/flicker + track quality over time: the last open sensor TODO**
      (2026-12-10, code `5374f14`). The plan's final sensor unit — and the first behavior-
      changing unit since C5: a radar track now has time-varying quality, so the moments the
      launch gate fires move.
  - **The mechanism (two quality-only terms, `RadarPhysics`):** the **scan ripple** — the
    search beam rotates once per 4 s; a held track's quality oscillates with the beam's
    azimuth relative to the target (1.0 on dwell, 0.75 opposite, cosine-smooth; each
    observer's phase is offset by a golden-ratio fraction of its id, so no two radars sweep
    in lockstep) — and the **track confirmation** — quality rises toward a +30% maximum as
    the track is held (6 s time constant; a fix gap over 0.5 s resets it: a re-acquired
    track is re-confirmed from scratch). Both are pure functions of geometry, the scan clock,
    and the track's history — no new RNG draws, the determinism contract holds.
  - **Where it lands (and where it doesn't):** the terms ride the *reported* fire-control
    quality of the per-target winner, on both the air and the ground radar paths — the
    freshness the launch gate, the data-link merge, and the target selection read. Sensor
    *selection* still reads the base quality (which sensor sees the target best is a stable
    physical fact — range and precision — not something the beam's phase should flip tick to
    tick); detection *membership* (range / LOS / clutter / notch) is untouched — a radar
    holds its track file across scans; coasted tracks (the pure staleness estimate) skip the
    fold — the launch gate already refuses them; the SEAD ground-emitter picture (which
    emitters are radiating) is untouched.
  - **The measured baseline (100 seeds):** both BVR legs reshape — the F-16's edge grows
    (318/102 → 338/80, ratio 3.12 → 4.23, decisive ends 85 → 92; the AIM-120D Pk 0.06485 →
    0.0879) and the F-22's too (379/94 → 394/84, ratio 4.03 → 4.69; the AIM-9X
    0.05779 → 0.07156, the R-73 0.0064 → 0.01364). The F-16's R-27 lands its one damaging
    hit of 584 shots — the dead-weapon guard goes quiet (the C1/C2 dynamics-dependence
    again). The WWII dogfight and the SEAD leg stand byte-identical (the props carry no
    radar; the SEAD decisions are membership-driven). The TTFK is near-unchanged (F-16
    428.0 → 428.4 s — the first kill is still closure-limited, not sensor-limited).
  - **Bands (the fourteenth ±20% re-derivation):** both BVR legs' bands re-pinned on the new
    baselines (the 0-floor Red kill bands keep their floor; the 0-kill R-27 keeps its fixed
    ceiling). The anchor sets are unchanged (the four modern Pk anchors on each BVR leg still
    fail in kind — the terminal Pk roll, decision point 4); the guard set moves once (the
    F-16 leg's dead-weapon R-27 guard → clean).
  - **Golden + GateVsLive:** the golden re-pinned (`dd67b55d…` → `50f5a2f1…`) — the launch
    timing moved. The GateVsLive card re-pins its two beam-25 km lines (~5%: AIM-120D
    51 231 → 48 203 m, AIM-9X 18 681 → 17 887 m) with the measured rationale: the scan
    ripple rides the existing data-link coasting merge — under jamming, the relayed
    (rippled-history) self-copy and the own coasted estimate flip which contact the pilot
    reads — and every gate verdict, live outcome, reached flag, and maneuver count is
    unchanged (the 8/12 agreement holds). Bisection: `ScanDepth=0` restores the old pin
    exactly — the ripple is the sole mover.
  - **Tests:** new `RadarTrackQualityTests` (the held-time accumulator's semantics, the air +
    ground flicker/confirmation); `RadarPhysicsTests` extended (the ripple's band/periodicity/
    decorrelation, the confirmation's growth/saturation/clamps); the EW + sensor tests
    divide/multiply the sweep factor out of their exact values; the validation canary
    re-pinned (the F-16 guard set → clean, the new bands); `ValidationMatrixTests`' fixture
    moved to the C7 baseline. Fast suite 1 144/0; the full suite green.

- [x] **C6 — replay files: seed + input log → byte-identical playback**
      (2026-12-10, code `9aa055b`). The plan's replay unit — and the cheapest one the
      determinism contract buys: a battle is fully determined by its inputs, so a replay
      file records *how to rebuild* the session, not the session itself.
  - **The file:** `ReplayFile` (Core) — versioned camelCase JSON (the data-file family):
    the inputs (scenario, seed, map, weather, scale, launch-pct, sensor-pct) + the recorded
    outcome (ticks, sim seconds, event count, result, and the `BattleFingerprint` — the
    repo's canonical byte-identity hash, the same one the golden canary pins). The loader
    validates every field against the same ranges the CLI enforces: a hand-edited file
    outside them is rejected at load, not replayed into a bogus battle.
  - **The CLI:** `--record <file>` (headless only — an interactive session's keyboard input
    is not replayable) writes the file after the run; `--replay <file>` rebuilds from the
    file's inputs through the same `CreateSim` path a normal run uses, re-runs, and
    verifies: exit 0 when the recomputed fingerprint equals the recorded one ("the battle
    reproduced byte-for-byte"), 1 on mismatch. Conflict guards: record needs
    `--non-interactive`; record and replay are exclusive; neither combines with
    `--validate`.
  - **The check:** a replay that reproduces the recorded hash *is* the recorded battle (the
    hash covers the event-type sequence, the durable final state, and the result); any
    drift — edited inputs, changed data files, a behaviour-changing code edit — flips it
    and the replay fails.
  - **Tests:** Core — the capture/save/load round trip, the loader's validation ranges, and
    the byte-identity check itself (the same inputs match; a different seed and a tampered
    hash do not). Terminal — parse, record/replay end-to-end, and the tampered-seed
    mismatch. Additive: no sim behaviour change, the golden is unmoved (`dd67b55d…`), no
    band changes.

- [x] **C5 — named ARM content + bombs: the HARM family replaces the placeholder**
      (2026-12-10, code `e71d8eb`). The plan's named-weapon unit: the generic `arm.json`
      placeholder (a 150 km range stand-in) is replaced by the named AGM-88 HARM family +
      bombs, closing the SEAD reachability gap C4 measured and pinned as a failing anchor.
      The naval-strike half stays deferred (C5's bombs are air-to-ground, not anti-ship).
  - **The data:** `arm.json` deleted; five named JSONs added — AGM-88C + AGM-88E (2× each,
    F-15EX), Kh-31P (2×, Su-30SM), CBU-87 + Mk-82 bombs (2× each, F-15EX, `IsBomb`-flagged
    with the blast radius as the lethal radius). The ARMs carry the C4 reachability fix
    (seeker range = launch range — 148 km C/E, 110 km Kh-31P — at Mach 2.5).
  - **The machinery:** a ballistic gravity-only bomb release solution
    (`WeaponsSystem.TryDropBomb`/`StepBomb`/`DetonateBomb` — trapezoidal integration,
    terrain-impact detonation, area damage reusing the lethal-radius model) + a CCIP-style
    release gate (`PilotWeaponEmployment.TryBomb`/`PredictBombImpact`) + `Loadout.GetBombs()`;
    `MissileType.IsBomb` + a loader exemption for the missile-only fields. No new tactic
    state (a side action like TrySead).
  - **Determinism fixes (ride-along):** `MissileCatalog.FindIr()` excludes bombs (the
    lockRange-0 files had hijacked the pick and blanked every aircraft's IR lock range) and
    `LoadDirectory` sorts ordinal (the catalog order was a latent determinism hazard). The
    pure-air legs are order-neutral (the IR lock range is unchanged: R-3 → AIM-9B, both 3000).
  - **The dead-weapon guard's TargetLost exemption:** the AGM-88E fires 1600× with 0 damaging
    hits — salvo overkill (the battery died to an AGM-88C first), not a dead weapon. Each
    `Shot`/`Missile` gains a `LaunchTargetId` (the launch designation, never overwritten);
    `EngagementOutcome.FromSimulation` counts a shot's `TargetLost` when the missile no longer
    pursues its designation and a different shot destroyed it. `ValidationMatrix.Check` exempts
    a weapon only when every shot was overkill — ARM-only by construction, so a genuinely dead
    weapon (the zeroed-motor case) stays detectable.
  - **The baseline (100 seeds, all identical):** stand-off suppression — the salvo goes out at
    110–148 km, the first AGM-88C kills the fixed battery at t≈514 s while the package is still
    ~40 km away, the battery never fires (0 of 8 missiles), 100/100 decisive loss-free
    stand-downs, 8/8 jets land, loss exchange 0.0 per site (the C4 0.14 gap closed). AGM-88C
    Pk 0.0625 (the same effectiveness under its real name); AGM-88E 0/1600 (overkill); SAM 0
    shots; bombs 0 released (the battle-level geometry is binding — the unit canaries pin the
    mechanism).
  - **Bands (the thirteenth ±20% re-derivation, the first to rewrite an engagement's
    character):** the Red kill-rate band drops to the [0, 0] pin, the TTFK + SAM Pk bands drop,
    the AGM-88C band ([0.05, 0.075]) survives the re-key, the AGM-88E is pinned by the
    TargetLost exemption instead of a Pk band, the ground-kill rate ([0.8, 1.2]) is unchanged.
  - **Anchors:** the loss exchange [0, 0.1] **closes** at 0.0; the AGM-88C Pk [0.2, 0.4]
    (re-keyed from "ARM") still fails at 0.0625 (flyout attrition on re-targeted follow-ons,
    not reachability); the SAM Pk [0.009, 0.057] is unmeasurable (the SAM never fires). The
    SEAD leg's failing-anchor set changes identity, not count (2 → 2).
  - **Golden + pure-air legs:** the golden re-pinned (`f7090955…` → `dd67b55d…`) — ModernBattle
    fields both airframes over ground, so the SEAD/bomb employment moves the fingerprint. The
    three pure-air legs are untouched (no leg fields an F-15EX/Su-30SM; the sorted catalog is
    order-neutral). Full suite 1,122 tests, 0 failed.
- [x] **C4 — combined-arms validation: the F-15EX strike package vs SAM network (SEAD)**
      (2026-12-10, code `1d68af6`). The plan's combined-arms unit: a canonical SEAD
      engagement with external anchors (published loss-exchange ratios where they exist).
      The naval-strike half is **deferred** (user-confirmed): ships are invincible by
      design (TODO M9) and no anti-ship weapons exist until C5+ — a naval leg would
      measure all zeros.
  - **The leg:** `F15ExvSamNetwork` — the fourth canonical engagement, one-sided (Red
    fields ground units only): 8× F-15EX (the SEAD load: 2×ARM each) against the standard
    Red ground footprint scaled ×10 (EW radar + fixed SAM battery + mobile SAM truck),
    engaging the deployment's centroid across a ~390 km route; cap 25k → 45k ticks (the
    fuel-bingo RTB home leg needs the extra time; 25k left the package loitering at
    battle end). The harness gains an optional `RedModel` + `GroundUnits` (the pure-air
    legs are byte-identical), optional ground-kill fields on the outcome/aggregate
    (+`LossPerGroundKill`, +∞ when no site was destroyed), a ground-kill-rate band check,
    and a loss-exchange anchor check.
  - **The baseline (100 seeds):** the air-side exchange is structurally lopsided — Blue
    kills 0 aircraft (Red fields none), Red kills 14 (SAM attrition on the package) — but
    the mission metric is exactly 1.0 sites/battle (the fixed battery every time — the
    only emitter inside the placeholder ARM's 40 km seeker acquisition along the route),
    for a loss exchange of 0.14 aircraft per site. 71/100 decisive under the one-sided
    end semantics (60 loss-free stand-downs, 11 "Red wins"); 29 time out at the cap.
    ARM Pk 0.0625 (1600 shots, 87% terrain-impact), SAM Pk 0.0127 (1102 shots).
  - **Bands (the twelfth ±20% re-derivation):** the one structural deviation — the Blue
    kill-rate band is the [0, 0] pin of the one-sidedness (a 0 baseline pins, it does not
    widen); the ground-kill rate is the first *ground* quantity banded ([0.8, 1.2]); the
    TTFK band carries the small-n caveat (n=13 — the first *SAM shootdown*).
  - **Anchors:** three published references — the SAM Pk [0.009, 0.057] (Momyer's Vietnam
    SA-2 effectiveness table) **passes** at 0.0127; the ARM Pk [0.2, 0.4] (the Desert
    Storm HARM record) **fails** at 0.0625 — the reachability gap (150 km launch envelope
    vs 40 km seeker acquisition, no midcourse for ground emitters), which C5's named HARM
    content closes; the loss exchange [0, 0.1] (Desert Storm ~0.05 + Bekaa ~0.07, at-most
    bounds) **fails** at 0.14 — the IADS stays lethal for the whole engagement (no
    suppression or radar-shutdown dynamics). The kill-ratio anchor is retired on this leg
    (one-sided). The guard is clean; the two failing anchors are pinned as the documented
    gaps.
  - **Golden + scope:** byte-identical `f7090955…` — the extension is additive (the
    `ModernBattle_Hashes_To_The_Golden` pin + the three air-to-air canaries confirm; the
    full suite 1,107 tests, 0 failed). The ARM data is *not* touched: the golden
    ModernBattle contains ARM-vs-ground activity against the generic `arm.json`
    placeholder, so an ARM content change would re-pin the golden — C5 owns replacing it
    with the named HARM-family missiles.

- [x] **C2 — WWII gun lethality: the marginal-hit gun damage — the WWII gun-Pk anchor
      closes** (2026-12-10, code `eaa3b62`). The plan's WWII gun unit: bring the gun Pk
      inside 1/600 (and try for TTFK ≥ 60 s) via the documented lever — the marginal-hit
      damage semantics. The old model dealt full round damage for every path within the
      20 m sweep; the measured hit miss-distance p50 is 14.6 m, so most "hits" were
      marginal passes scoring full damage — the gun-Pk suspect documented since T4.2(d)
      (W5's range-degraded dispersion moved it only 0.00214 → 0.00200, because it fixed
      the *aim*; what it did not change was the damage on the 11–15 m passes).
  - **The mechanism:** `GunPhysics.SweepRadius` 20 m (the old `StepBullets` literal —
    moved here because the taper and the detection edge are the same number),
    `LethalRadius` 8 m (a lumped constant, like the missile's induced-drag factor: the
    airframe's own ~1–2 m plus fragment/blast reach ~5–6 m), and `MarginalHitFactor` —
    1.0 inside the lethal radius, tapering linear to 0 at the sweep edge.
    `WeaponsSystem.StepBullets` applies it at resolution. The gun-side analogue of the
    missile's T2.2 miss-distance lethality, with a weapon-appropriate shape (the missile
    `L²/(L²+d²)` form gives 0.5 at the lethal radius — wrong for gun damage, and its
    aggressive falloff was measured to break the exchange-ratio anchor). Deterministic:
    no new RNG draws. The W5 caution verified — the direction is a uniform −38…−44% Pk
    fall on all three legs, and both modern guns keep their direction inside [0, 1/200].
  - **The design-space sweep (WWII 100 seeds, measured):** R=8 linear is the best
    centering — R=5 linear (Pk 0.00106, TTFK 58.1 s) sits closer to the ratio edge; R=8
    quadratic (58.4 s) breaks the ratio anchor (2.15); R=8 hard cutoff lifts TTFK to
    75.9 s only by gutting the lethality spread (Pk 0.00033, ratio 2.85, 11/100
    kill-less battles). The first kill is pass-geometry limited, not damage limited.
  - **Result (100 seeds):** gun Pk fell a consistent −38…−44% on all three legs — WWII
    **0.00201 → 0.00125 (the 1/600 anchor closes**; ~800 rounds/kill, inside the
    published spread), F-16 **0.00518 → 0.00317 (the 1/200 anchor closes)**, F-22
    0.00409 → 0.0023 (stays inside). The re-shaped dynamics move the rest: WWII kills
    436/295 → 349/207 (ratio 1.48 → 1.69, decisive ends 100/100); F-16 edge 2.46 →
    3.12, decisive ends 88 → 85, gun shots 80 426 → 92 071 (the merges run longer),
    TTFK 408.6 → 428.0 s; F-22 kills 499/125 → 379/94, decisive ends 46 → 27, TTFK
    483.6 → 511.4 s. The **WWII TTFK anchor stays open as a documented residual**
    (56.2 → 57.7 s, still < 60 s — the leg's failing set shrinks 2 → 1).
  - **Two anchor-state changes:** the F-22's AIM-120D **re-opens** 0.10009 → 0.09109
    (the ≥0.1 anchor was closed by the Tier-4 exit work; the taper reshapes every merge
    and the missile Pks move with them — a documented dynamics coupling, not an anchor
    edit), and the F-16's R-27 is a **dead weapon again** (641 shots, 0 damaging hits —
    the C1 "live" state was dynamics-dependent; the first guard-state change since
    T4.2(b), pinned). Anchor-gap set: F16 5 → 4, WWII 2 → 1, F22 3 → 4 (total 10 → 9).
  - **Bands re-derived an eleventh time** (±20%, character-preserving — the WWII
    dogfight's baseline moves for the first time since T4.3(c); the zero-kill R-27 keeps
    its 0 floor and fixed ceiling). The golden re-pinned (`f7090955…` — the 5k modern
    window contains merge-phase gun fights, the W5 precedent). Pins updated:
    `OutcomeDistributionTests` (the three legs' failing-anchor sets + the dead-R-27
    guard), `ValidationMatrixTests` (the `Aggregate` fixture is the C2 baseline; the
    retired `The_Baseline_Aggregate_Does_Not_Trip_The_Guard` — its guard-clean premise
    is exactly what C2 overturns — is replaced by the `The_Measured_Baseline_Is_In_Band`
    pin), `MutationCheckTests` doc. Three new marginal-hit unit tests
    (`WeaponsSystemTests`).
  - **Verification:** build 0 warnings; full suite (both categories) green: 1,104 tests,
    0 failed (Core 868 incl. the golden + every Slow canary, 31m49s; Terminal 126;
    Web 73; MapGen 37).

- [x] **C1 — the decisive-end gap: the weapons-expended RTB + the extended modern cap**
      (2026-12-09, `9ef881b`). The plan's biggest battle-arc hole (decision point 5,
      resolved with option D). The committed docs carried the assumption that 0/100 BVR
      battles ended decisively; the C1 investigation re-measured the Tier-4 exit baseline
      and found the truth — **4/100 (F16vMig29) and 2/100 (F22vSu35)** true wipeouts
      (evidence: F16 seed 1003, a Red wipeout at 661.8 s; the investigation's kills
      368/159 and 401/87 match the committed baseline exactly ⇒ identical dynamics). The
      gap's binding constraint was timing: the 400 km box puts the home leg at ~226 km,
      which the 1000 s cap never allowed, and a dry jet kept ghosting in Engage (no
      weapons-expended exit).
  - **The weapons-expended RTB:** `Loadout.HasAirToAirWeapons` excludes ARMs (SEAD ground
    weapons — the same filter the weapon-envelope check applies); `Pilot` gains the RTB
    trigger — a jet with no missiles and no gun rounds flies home, deferring while its
    last outgoing missile is still in the air (the T2.1c post-launch-crank doctrine is
    preserved). Gun-armed jets keep merging while they have rounds.
  - **The extended modern cap:** `CanonicalEngagements` — the two modern legs 10k → 25k
    ticks (2500 s) so the ~226 km home leg completes; WWII keeps 10k (its props already
    land on fuel exhaustion).
  - **The one-sided-end label:** `BattleSimulation.LabelOneSidedEnd` / `AircraftKillTally`
    — the winner of a one-sided end is labelled by the kill tally (the d2 convention, the
    same source of truth as the W/L/T bands; display-only). A stand-down is no longer
    mislabelled the other side's win.
  - **Result (100 seeds):** decisive ends **4 → 88/100** (F16vMig29) and **2 → 46/100**
    (F22vSu35); WWII stays 100/100. The extended cap is the dominant driver (the pre-C1
    cap-alone samples: 17/20 and 9/20 decisive); the dry→RTB policy's role is realism —
    it eliminates the dry ghosts loitering in Engage — plus a residual reduction. The
    kills move with the lengthened unresolved fights (F16 368/159 → 383/156, ratio
    2.31 → 2.46; F22 401/87 → 499/125, ratio 4.61 → 3.99 — the Su-35's kills rise 44%;
    WWII 420/314 → 436/295, ratio 1.34 → 1.48); the median TTFK is unchanged on all
    three legs (the opening exchanges are identical).
  - **Bands re-derived a tenth time** (±20%, character-preserving — the first re-derivation
    that changes *how the battle ends*); the anchor-gap set is unchanged (F16 5, F22 3,
    WWII 2 — C1 moves baseline values, not anchor status). The golden is unchanged (the
    5k window is unaffected — no re-pin). `DefenderPolicyCrossCheckTests` re-pinned (the
    weapons-dry defender now evades while bound for home; verdict agreement 8/12
    unchanged). Six fixtures armed with explicit gun loadouts; the `AttritionTests` label
    assertion updated.
  - **Docs corrected transparently:** the "0/100 decisive" and "F-16 leg fully closed"
    claims (both carried-forward assumptions the pins contradict) corrected in
    `validation.md`, `validation-history.md`, the plan, and the test doc comments; the
    Tier-4 exit count row re-measured to 4 | 2 with the evidence.
  - **Documented residuals (out of C1 scope):** the armed stand-off (healthy armed jets
    loitering near base) and the dry jet 200+ km from base that cannot land inside the cap.
  - **Superseded claims:** the historical entries above keep their original text (the log
    is not rewritten) — the W6 backfill's "the F-16 leg fully closed / all five anchors
    pass" and the T4.3(c) entry's "decisive ends fell to 0/100" are the carried-forward
    assumptions this entry corrects (the pins never supported them); the corrections live
    in `validation-history.md`, `realism-roadmap.md`, and this entry.
  - **Verification:** build 0 warnings; full suite (both categories) green: 1,102 tests,
    0 failed (Core 866 incl. the golden + every Slow canary, 32m33s; Terminal 126;
    Web 73; MapGen 37).

- [x] **B3 — central tuning registry: the scattered magic constants, same-valued**
      (2026-12-09, `a9605f3`). The review's finding: magic constants documented in prose but
      scattered. They move into a central, documented registry (`src/AirCombat.Core/Tuning.cs`,
      the `DefenderProfile` precedent — a `public static class`, a *move* never a *change*, the
      golden untouched) and are referenced from the code:
  - **`Tuning.Ew.MawDetectionRange` (7 km):** the MAW detection band in `IncomingMissileOn` —
    the literal that was the last truly magic constant (TODO N4). N4's *constant* half is
    resolved (documented, central, tunable); its *realism* half (varying by missile type,
    weather, or the airframe's own sensors) is a *model change* — explicitly deferred to
    Track-C, documented in the registry's own doc.
  - **`Tuning.Gate.*`:** the no-escape gate's approximation constants — the seven
    geometry-class quantization bands + `CanonicalRange` (the memo key and the canonical inputs
    share them, the single source of truth for both), the two-body integration steps
    (`InterceptDt` 0.25 s, `CoastDt` 0.5 s), and the boundary search's resolution (`ScanPoints`
    8). The private consts are gone; every site references the registry.
  - **`Tuning.Pilot.PostLaunchCrankDuration` (15 s, T2.1c):** the post-launch afterburner
    window, held by `PilotWeaponEmployment`.
  - The plan's `reactionTime + 6.0` notch cap is **already centralized** — B1 moved it into
    `DefenderProfile`'s policy card after the plan was written — so the registry documents that
    rather than duplicating it. Constants that live with one mechanism and are documented in
    place (the flight model's, the B2-era collaborators') stay there — the registry holds the
    review-named scattered set, not every constant in the sim.
  - **`TuningRegistryTests`** pins the pre-B3 values — the same-valued contract directly (the
    golden is the end-to-end net); changing a value is a deliberate model change per the
    registry's own doc (validation matrix + golden re-pin).
  - **Verification:** build 0 warnings; fast suite 1,086 green (Core 851 incl. the 3 new pins);
    golden byte-identical (`f66ff545…`, no re-pin); B1's 12 cross-check PIN lines unchanged;
    full suite (both categories) green: 1,102 tests, 0 failed (Core 866 incl. the golden +
    every Slow canary; Terminal 126; Web 73; MapGen 37).

- [x] **B2 — split `Pilot.cs` into collaborators** (2026-12-09, `9e3e4a4` + `553cf50` +
      `5f4d3cc` + the test split). The 2,242-line god file splits along the three seams the
      review named, each collaborator following the pre-existing `PilotRadio` pattern
      (internal sealed class, back-reference to the pilot, created in the ctor, reading the
      pilot's live state at call time). The tactics state machine stays the orchestrator and
      keeps the exact public surface. **Pure extraction at every step:** same predicates,
      same constants, same call order, no RNG draw moved (the shot's Pk rolls live in the
      weapons system) — verified by the golden staying byte-identical after each commit
      (no re-pin) and B1's 12 cross-check PIN lines unchanged.
  - **Physiology** (`9e3e4a4` → `AI/PilotPhysiology.cs`, 357 lines): the G-LOC model (the
    exposure clock, the skill-scaled threshold, the recovery), the situational awareness
    under workload, and the reaction gate (the per-kind reflex delays, the armed-decision
    window, its re-validation). `Pilot.cs` 2,242 → 2,016.
  - **Weapon employment** (`553cf50` → `AI/PilotWeaponEmployment.cs`, 314 lines): the launch
    envelope — the no-escape zone plus the aspect / track-quality / sensor-range / data-link
    gates — the missile choice, the launch cooldown + the post-launch crank window (T2.1c),
    and the SEAD side action (T3.2(c)). The weather inputs to the envelope estimate move with
    it. `DoAttack` stays in the pilot (the lost-target transition, the post-launch spread,
    the radio calls, the disengage decision, the guns) and asks the layer for the shot;
    `InWeaponEnvelope` is a thin read-through. `Pilot.cs` 2,016 → 1,808.
  - **Evasion** (`5f4d3cc` → `AI/PilotEvasion.cs`, 222 lines): `DoEvade` (the selection table
    for the situation, the F-pole turn-capability estimate from the MAW's picture, the pitbull
    break, the coordinated defensive split, the hard-break fallback), `SelectEvadeManeuver`
    (with the F-pole override), and the head-on defense (`HeadOnAircraft` + `DoThachWeave`).
    The tactics stay in the pilot: the missile-inbound branch, the gated SAM break-away (a
    discrete EW side action, not a maneuver selection), and the evade exit. `Pilot.cs`
    1,808 → 1,637.
  - **The test split** (by behaviour-under-test; all 88 test names byte-identical before/after,
    verified by diff; every test still drives the pilot through its public surface):
    `PilotTests.cs` (2,774) → `PilotTests.cs` 718 (the tactics) + `PilotEvasionTests.cs` 376 +
    `PilotWeaponEmploymentTests.cs` 505 + `PilotRadioTests.cs` 433 + `PilotPhysiologyTests.cs`
    776. The shared `RadioCalls` helper moves to `SimFixture` (the one-source rule its own doc
    states); the identical private copy in `AttritionTests` goes with it.
  - **Honest deviation from the plan's target sizes:** the orchestrator landed at ~1,637 lines,
    not ~600, and the collaborators below the 400–600 band. The residual orchestrator is the
    genuine tactics core — the state machine's order handling, `UpdateBody`'s per-tick
    orchestration, maneuver *execution* (the BFM joins), navigation, altitude safety, and the
    RTB landing. Cutting those further would mean inventing seams the spec did not name (a
    fourth "maneuver execution / navigation" collaborator is the obvious candidate) to hit a
    number; left as an optional follow-up, documented in the plan's B2 section. The acceptance
    criteria that matter — same public surface, golden unchanged, each collaborator individually
    testable — are met.
  - **Verification:** build 0 warnings after every step; fast suite 1,083 green after every step;
    golden byte-identical after every step; full suite (both categories) green at the end.
- [x] **B1 — gate↔flyout defender-policy extraction (the keystone)** (2026-12-09,
      `34dee49` + this). The no-escape gate's two-body defender model and the live
      `BfmController` each carried their own copy of the same evasion policy (the
      break/notch phase caps, the climb rules, the altitude floor, the hard-bank turn
      skeleton) and the sync was enforced by comments only — T4.3(d) had to update both
      sides by hand. Drift is silent and invalidates the gate, and with it the whole
      validation harness. Done measurement-first, per the plan's B1 spec.
  - **Measurement baseline** (`34dee49`). `MissileKinematics.Intercept` gains an inert
    trace hook (an optional `DefenderSample` list — the gate records its defender's
    age/pos/speed/climb per step only when traced; the simulation never traces, so the
    golden is untouched). New `DefenderPolicyCrossCheckTests`: a 12-geometry sweep
    (AIM-120D/AIM-9X × head-on/tail/beam × 10/25 km) runs both sides on the same launch
    state — the live battle (launcher pinned straight, defender free to fly its own
    evasion policy, no countermeasures) against the traced two-body model — and pins the
    measured agreement (verdict, first live maneuver, divergence maxima; the 360 s cap is
    the gate's own `MaxTimeOfFlight` budget). Measured: verdict agreement **8/12** — the
    gate is conservative on three head-on shots it would refuse that the fly-out reaches
    (AIM-120D head-on 25 km, AIM-9X head-on 10/25 km; the AIM-9X head-on 10 km `Miss` is
    a *reached* shot whose Pk roll failed) and optimistic on one (AIM-120D beam 10 km —
    the PN law cannot convert a 90° aspect, the missile spirals and ends `OutOfEnergy` at
    ~305 s: a guidance-law divergence, not defender policy). The policy subset is
    measured too: the gate models notch/break/extension; the live pilot flies a much
    larger set (lag rolls, yo-yos, spirals, splits, scissors, the F-pole override).
    Timing: the gate evades from launch + 0.5 s; the live MAW only warns inside 7 km.
    Trajectory divergence up to 50.6 km pos / 149 m/s / 1185 m alt — the gate's value is
    verdict-level, not trajectory-level. Harness finding: a launcher on the battle-area
    corner (0,0) has its missile killed by the `X < 0 || Y < 0` left-area check on a
    -0.0 guidance transient (both beam shots died at 1.4 s); the sweep origin sits 50 km
    inside the corner.
  - **The extraction** (this). New `AI.DefenderProfile` — the shared policy card: the
    phase timing (`Maneuvers.Duration` of Break/Notch — single source, no private copy),
    the climb rules (±80 m/s around 3 km, the 150 m/s extension), the combat-altitude
    floor (`Squadron.DefaultCombatAltitude`), and the hard-bank skeleton (`HardBank` /
    `HardLoadFactor` / `HardBankTurnRate` — the `acos(1/n)` formula). Both consumers
    read it: the gate drops its six private constants (`BreakClimb`,
    `BreakClimbAltitude`, `ExtensionClimb`, `CombatAltitudeFloor`, `BreakDuration`,
    `NotchDuration`) and `DefenderTurnRate` routes through the skeleton at the
    representative G; the live side reads the card in `BfmController` (`MaxClimb`, the
    Break law's threshold/magnitude) and in `Aircraft` (both hard-bank turn properties —
    bit-identical operation order). `FlightModel`'s own bank resolution stays: it is the
    *realization* side of the skeleton (the physics both sides sit on), not a policy
    consumer. The integration-fidelity split is deliberate and stays (live: the full
    flight model, the real airframe, a skill-scaled 1–3 s reaction; gate: a
    representative airframe in the two-body model, the fixed 0.5 s reflex — it reacts
    *faster* than any live pilot, the safe direction for a launch filter).
  - **Pure-extraction confirmed.** The plan's escalation clause ("if a pure extraction
    proves impossible without a behavior change, that is a finding") did *not* fire: all
    12 pinned cross-check lines and the golden (`f66ff54…`) came out byte-identical, the
    build is warning-free, and the fast suite is green (1083 = 1077 + the 6 new profile
    tests). The drift the cross-check measures is *within* the policy (the maneuver
    subset, the MAW timing), not in the constants — the card de-duplicates faithfully.
  - **New tests.** `DefenderProfileTests` (6): the card carries the historical values
    (the drift canary), the phase durations are the maneuver caps, the altitude floor is
    the squadron default, the Break law reads the card, the hard-bank formula is
    preserved (profile vs the literal pre-B1 closed form), and the gate's defender rate
    is the skeleton at the representative G.
  - **Docs + decision points.** `validation.md`'s gate section gains the card + a
    cross-check subsection with the measured findings and three decision points (each a
    deliberate model change — re-pin the cross-check, re-run the validation matrix): the
    lift-cap gap (the gate's turn rate has no AoA lift cap, the live one does), the
    policy subset (extending the gate's defender to the live maneuver set would change
    its verdicts), and the MAW band (respecting the 7 km warning band would make the gate
    *less* conservative on distant shots — the from-launch assumption is the safe one).
    `architecture.md` + the plan's status line updated; `TODO.md` marks B1 done.
  - **A corrected count.** The baseline commit's prose (and the test's baseline comment)
    initially called the split "conservative on two, optimistic on two" — the AIM-9X
    head-on 10 km `Miss` is a *reached* shot (the fuze fired, the Pk roll failed), so it
    is the third conservative case, not an optimistic one: 3/1. Fixed by amending the
    unpushed baseline commit before the extraction landed; the pinned lines were always
    correct.

- [x] **Post-review A5 — doc taming** (2026-12-09). The last quick win, in two commits.
  - **A5 (1/2) — validation.md's chronicles move out** (`7979116`). The 994-line
    validation.md splits into the live reference (639 lines) + the new
    `docs/validation-history.md` (529): the per-unit "what T4.x changed" chronicles,
    the band re-derivation narrative, the AIM-120D Pk trajectory, and the dated
    measured snapshots (the T4.1(b) gate attribution, the T4.1(c) gate/flyout table,
    the T4.1(f) mutation measurements) move **verbatim** — move, don't delete — with
    new framing: the Tier-4 exit chronicle (W2.0–W6, from the commit log + the
    `ValidationBands.cs` baseline comments — since backfilled into the CHANGELOG) and the
    decisive-end count history. En route, fixed a **real drift**: the bands table
    still showed the T4.3(d) bands after W6 had re-derived `ValidationBands.cs`
    (verified programmatically against the code — all 20 guard bands, none missing);
    three **pre-existing broken anchors** (`#gate-flyout-agreement-t41c` — GitHub
    strips the `/` from the heading); and a stale "until the Tier 4 exit" tense
    (verified against `Program.cs`'s exit-code logic). The < 400-line target is
    missed honestly (639): scannable, chronicles gone, but the live-reference facts
    stay. The README's docs list + tree gain the new doc (and one more "Tier 4
    active" stale — A4 fixed the tree, missed the list).
  - **A5 (2/2) — TODO/CHANGELOG wrapped** (`5d57086`). The review's "~440
    chars/line" complaint: 360 CHANGELOG lines over 400 chars (max 2740) + 90 in
    TODO, wrapped at 100 columns (the width the recent entries already used) —
    CHANGELOG 784 → 4078 lines, TODO 262 → 1177, zero lines over 100.
    Content-preserving by construction (a space may only become a newline + the
    list item's content-column indent — repeating a marker would start a new item)
    and by check (whitespace-strip equality before/after; the 115 `- [x]` entry
    count unchanged).
  - **Docs-only:** no sim behavior changed, golden untouched, build warning-free,
    fast suite green (1076).

- [x] **Post-review quick wins + the follow-up plan** (2026-12-09). The 2026-12-09 whole-project
      review's findings are tracked in `docs/review-followup-plan.md` — tracks A (hygiene), B
      (structural refactors), C (realism/coverage), D (resilience), each with the repo's done
      criteria and the golden discipline (behavior-preserving units leave the golden byte-identical;
      behavior-changing ones re-pin it per the W6 convention). The quick wins that need no decision
      landed first. *(The eight Tier-4 exit commits `bb98279`–`5119c3a` predate this entry —
      their record is the commit log + `docs/validation.md`; the backfilled CHANGELOG entry is
      below.)*
  - **A4 — doc drift + a consistency test** (`cc4b801`). The missile count was stale everywhere (24
    documented vs 25 on disk — `arm.json`, the generic ARM, makes five generics + twenty named);
    fixed in `AGENTS.md`/`README.md`; the roadmap's status markers caught up (T4.2/T4.3 ✅ DONE with
    merge dates, the Tier-4 exit status written — it still said "after T4.1", sequencing rows 17–19
    + the new exit row). New `ContentCountTests` parses the numeric content claims ("N aircraft
    model JSON files" etc.) out of the current-state docs and asserts them against `data/` —
    verified both ways: passes on the fixed docs, fails with a named doc/claim/count on an injected
    24-vs-25 drift. Historical docs (reviews, this file) record their time and are not scanned.
  - **A2 — warnings are errors** (`98c8084`). `Directory.Build.props` sets `TreatWarningsAsErrors`
    repo-wide + `AnalysisLevel=latest` (the SDK's newest built-in analyzer set — no packages; the
    zero-dependency convention extends to the build tooling; both verified warning-free on the full
    solution). `.editorconfig` matches the existing style (file-scoped namespaces, 4-space C#, LF,
    no trailing whitespace) — IDE-level only; the mechanical bar is the build. `AGENTS.md` gains the
    convention line. Landed **before** the Track-B refactors so they are held to the same bar.
  - **A3 — CI reshape** (`aef953e`). The single all-or-nothing job splits into **fast** (build +
    `Category!=Slow`, ~2 min — the "did I break the model" signal) and **slow** (the full suite: the
    golden fingerprint, the battle smoke tests, the 100-seed matrix, the mutation checks), in
    parallel on every push/PR. No caching actions: the core has zero NuGet dependencies (restore is
    already trivial) and `actions/cache` needs GitHub's cache backend, which this Gitea host does
    not have. The Windows-matrix leg of the bidirectional golden check stays a documented TODO
    pending a Gitea `matrix:`-support check (plan decision 2).
  - **A1 — Apache-2.0 license + community files.** `LICENSE` (Apache-2.0, the copyright
    line filled), `CONTRIBUTING.md` (the definition of done, the golden discipline, the
    core rules), issue templates (bug/feature) + a PR template carrying the
    definition-of-done checklist; `README.md` links the license and the new files.
    Decision 1 resolved 2026-12-09.
  - **No sim behavior changed:** the golden fingerprint is untouched, the fast suite is green (1076
    tests — +1 `ContentCountTests`), the build is warning-free with the new gate. Decisions resolved
    2026-12-09: the license (A1 — Apache-2.0) and the mirror (D1 — skip for now, deferred; revisit
    before Track B lands). Still open: the CI matrix fallback (A3 — stays a documented TODO while
    single-host) and the Track-B/C appetite (plan decisions 3–5).

- [x] **Tier-4 exit — W2.0–W6 + the IR re-data** (2026-12-09; backfilled from the commit log
      the same day). The eight exit commits (`bb98279`–`5119c3a`) between the T4.3 merge
      (`29a1092`) and the post-review work: the missile fly-out repairs, the cited IR kill
      radius, the Vietnam-era gun re-anchor, and the W6 band re-derivation on the new 100-seed
      baseline. The exit closed the entire F-16 leg and the F-22's AIM-120D + gun anchors; the
      residual is the F-22's three missile Pk anchors (the documented model gap, plan decision
      4). The per-unit chronicle also lives in `docs/validation-history.md`.
  - **W2.0 (`bb98279`) — the missile load factor resets every tick.** `LoadFactor` is the
    guidance turn command, defined only for the tick that steers; `StepMissiles` now resets it
    to 1.0 at the top of each missile tick, so a non-steering tick (decoy coast, dead target,
    midcourse coast, post-burnout Coast) stops carrying the previous turn's load into the drag
    model — a missile that stops commanding a turn relaxes to straight flight instead of paying
    induced drag (K·cl²) for a turn it is not making. Aligns the fly-out with the gate's
    `Intercept`, which recomputes its load factor every step and never freezes one.
    Mechanism-verified (a decoy window that carried g=40 now reads g=1.0; the 10-seed aggregate
    is too noisy to validate alone). Golden re-pinned per the convention — every coasting
    missile's energy changes the canonical battle.
  - **W2.2a (`ed1fec0`) — floor the PN closing clamp.** `GuidanceLaw.PnAcceleration` clamps the
    closing speed at zero on non-closing aspects (textbook PN would reverse the command; the
    clamp keeps it honest) — but a hard zero is an idealisation: a real seeker's authority
    degrades on a beam aspect, it does not vanish. The clamp now floors at
    `BeamAuthorityFloor` (0.05) × |missile speed| — a non-closing aspect gets a reduced command
    in the LOS-drift direction (overshoot recovery), never a reversed one, and a stationary
    missile keeps zero authority. The mechanism it fixes: an overshooting missile — at launch
    speed the AIM-120D's 40 g turn radius is v²/g ≈ 4.8 km, larger than the 3–6 km engagement
    range the scenario fights in — flew past a breaking target, its aspect went non-closing,
    the command starved to zero, and it expired 20–70 km away instead of dying in the
    engagement area. The notch weakness stays honest (the residual is ~5% of the closing-scaled
    command; a held perfect break still defeats the missile — pinned). 10-seed attribution: the
    floor is the sole driver of the R-77 kill (Pk 0 → 0.037) and the main driver of the
    AIM-120D gains; net missile kills across the matchups 7 → 6 → 11. Three new
    `GuidanceLawTests` pins; golden re-pinned.
  - **W2.1b (`d5442c2`) — fire-and-forget ARH exemption on the launch quality bar.** The
    measured BVR deadlock (the W2.1 probe): inside the jammer's 30 km envelope the radar track
    quality collapses (0.91 → 0.45) under the skill-scaled launch bar (0.46), so the pilot
    holds fire — every launch in a canonical matchup is a ≤6 km visual-range shot and the BVR
    phase is never exercised. An ARH missile homes on its own seeker after launch — the
    launcher's track only cues it and feeds midcourse updates — so a jamming-degraded but fresh
    (non-coasted) radar fix is enough to launch one: `Contact.IsLaunchWorthy` gains a
    `fireAndForget` flag (default false — every existing caller unchanged), data-driven off the
    type's Fox convention (`MissileType.IsFireAndForget => IsRadarGuided && FoxNumber == 3`). A
    SARH (Fox 2) keeps the full bar — its terminal homing rides the launcher's illumination;
    IR, IRST, coasted tracks, and the command SAM are unaffected. Both production call sites
    (the pilot's `InEnvelope` and the gate's `TryLaunchMissile`) pass the same flag —
    decision/gate agreement stays structural (the T4.3(c) rule). Golden re-pinned (which
    missiles fire against a jamming defender changed).
  - **W3(b) (`66953c3`) — a warhead inside its lethal radius is a kill, not a wound.** Every
    successful fuze roll applied 0.5–0.9 integrity damage, so a single missile hit could never
    kill a pristine jet (1.0 − 0.9 = 0.1) — kills came only from second hits on wounded
    targets, and guns did ~85% of the killing. That is not what a fragmentation warhead does:
    inside (or at) the lethal radius, a successful roll now destroys the target; outside it,
    the wound semantics apply unchanged (the T4.3(c) attrition model — a hit that survives
    wounds and degrades the jet; second hits still finish it). The Pk probability itself is
    untouched — only the consequence of a successful roll changes. Aircraft and ground units
    share the semantics (a SAM site hit inside the radius is destroyed, its emitter goes dark);
    the kill path skips the wound-damage RNG draw, so the stream shifts — golden re-pinned, the
    canary seed 1003 held. Six new `WeaponsSystemTests` pins.
  - **W5 (`3435f54`) — gun aim error degrades with range (the lead-error term).** The aim error
    was a fixed sight cone — a fraction of range that never degraded the way real gunnery does.
    A round is aimed at a lead solution tGo = dist/v seconds ahead, but a target that maneuvers
    during that flight displaces the impact point by ~½·a·tGo² (a doubly integrated
    acceleration): the error must grow with the square of the flight time — super-linearly with
    range, inversely with muzzle velocity. `GunPhysics.AimError` now carries both terms (the
    sight cone + the lead error, the latter a lumped 2.5 g defensive-maneuver acceleration — a
    constant standing in for a varying effort, like the missile's induced-drag factor); the
    per-gun sight cone (`AircraftModel.DispersionFactor`) is untouched, so the T4.2b pins hold.
    Measured (10 seeds, same-seed): the modern guns respond exactly as the physics predicts (the
    F-16's gun Pk 0.00646 → 0.00562, the F-22's 0.00373 → 0.00325, −13% each — which helps them
    against the re-anchored 1/200 ceiling); the WWII dogfight does NOT respond (0.00194 →
    0.00206, within 10-seed variance, TTFK unchanged ~56 s) — it is arc-crossing dominated: in
    a sustained turning fight the target sweeps a long arc during the round's flight time, so
    even a widely scattered chord still crosses the arc, and the range-degradation term (which
    bites hardest at 600–1200 m) is swamped by the battle's own dynamics. The WWII residual is
    therefore not a range-dispersion problem; the next lever (the marginal-hit damage semantics
    — every path within the 20 m sweep deals full round damage, hit miss-distance p50 is
    14.8 m) is measured and documented, not guessed here. Three new pins; golden re-pinned with
    its rationale in `DeterminismTests`.
  - **IR re-data (`88ec059`) — AIM-9X/AIM-9B lethal radius 9 m (the cited kill radius).** The
    Sidewinder warhead lineage's published effective kill radius is 9 m (30 ft) — the 4.5 kg
    blast-fragmentation warhead of the AIM-9A/B, per Friedman's *US Naval Weapons* (Conway
    1983); the AIM-9X's WDU-17/B annular blast-fragmentation warhead is 9.4 kg, so 9 m is
    conservative for it. The AIM-9X had shipped with a 3.0 m lethal radius — less than a third
    of the radius of the lighter warhead it derives from. At the fuze-median miss distance
    (10–13 m) the corrected radius lands the rear-aspect Pk at 0.39–0.53, straddling the
    published ~0.5 non-maneuvering figure (a 9 g defensive break: 0.15–0.20). The R-73's
    3.3 m is corroborated by missilery.info's ~3.5 m figure and is kept as-is. The
    `PkModelTests` band re-pinned (the old [0.6, 0.8] was calibrated against the uncited 3.0 m
    radius; the new pin reflects the corrected physics). The golden is byte-identical — the
    5000-tick window reaches no IR fuze event, so the data change doesn't perturb the
    fingerprint.
  - **W4 (`821c44a`) — modern gun anchor re-cited to 1/200 (the Vietnam 20 mm kills).** The
    modern gun anchor was [0, 1/600] — borrowing the best WWII per-round figure (608 rounds
    per kill, the Japanese 7.7 mm) to bound a 20/30 mm round; the docs' own note flagged the
    premise ("bound a modern gun by the best WWII figure") as predating the per-aircraft gun
    spec. The published Vietnam-era references: 202 rounds per kill (Priester/Pankhurst, 1967,
    F-4C + SUU-16 pod, ~45 s engagement) and 300 rounds (Maj. Handley, 2 Jun 1972, F-4E M61A1
    against a MiG-19 at Mach 1.2). The re-anchor is [0, 1/200] — the more generous of the two,
    as the at-most bound, cited to both engagements; the WWII [1/4500, 1/600] band is
    untouched. Against the post-W5/post-IR 10-seed measurements: F22vSu35's gun (0.00368) now
    sits inside the anchor; F16vMig29's (0.00583) is still 1.2× over — the 100-seed W6 matrix
    settles it. The model's own per-round physics (energy-scaled damage: 20 mm ≈ 0.33/hit vs
    .303 = 0.02/hit) independently produces the 2–3× ratio the citation says. The
    `OutcomeDistributionTests` pin drops "Anchor Pk (gun)" from F22vSu35's expected failing
    set; the anchor table + sources in validation.md carry the new citation.
  - **W6 (`5119c3a`) — re-derive the validation bands on the new 100-seed baseline.** The full
    100-seed matrix (~12 min) completed: the exit work reshaped the battle dynamics and closed
    the entire F-16 leg plus the F-22's AIM-120D and gun anchors. The new baselines:
    **F16vMig29 368/159 (ratio 2.31) — all five anchors pass, the F-16 leg fully closed** (the
    AIM-9X up 10× on the cited 9 m radius, the AIM-120D up 4× on the beam-authority floor +
    lethal-radius kill semantics, the gun up 7% on W5's dispersion); **F22vSu35 401/87 (ratio
    4.61)** — the AIM-120D (0.10491 ≥ 0.1) and gun (0.00382 ≤ 1/200) anchors now pass, three
    missile anchors still fail (AIM-9X 0.061, R-73 0.00951, R-77 0.0264 — the residual Tier-4
    gap; the terminal Pk roll against a defending target is the limiter); **SpitfirevBf109
    420/314 (ratio 1.34)** unchanged (W5 moved the gun Pk 0.00214 → 0.00200, −6.5%; the TTFK
    stays 56.2 s, below the 1-minute floor — the WWII residual is arc-crossing dominated).
    `ValidationBands` re-derived on the same ±20% character-preserving rule (the ninth
    re-derivation); the `OutcomeDistributionTests` pin updated (F16vMig29 now expects an empty
    failing-anchor set), `ValidationMatrixTests`' synthetic baseline updated to the new 100-seed
    numbers, and validation.md's anchor-status table + measured-baselines section + narrative
    reflect the exit state.
  - **Golden discipline across the eight:** five re-pins with their rationale in
    `DeterminismTests` (W2.0, W2.2a, W2.1b, W3(b), W5 — each behavior-changing, each
    deterministic; the same-seed canary green at every step), one byte-identical (the IR re-data
    — no IR fuze event in the golden window), two golden-neutral (W4, W6 — anchor/band data +
    test pins only). Fast suite green at every commit (the recorded counts climb 1061 → 1075 as
    the new pins land).

- [x] **T4.3(d) — Beam/notch evasion** (2026-12-08). The fourth and last unit of T4.3 (missile
      guidance and engagement depth): a pilot evading a **radar-guided** missile now *notches* it —
      flies the missile's line of sight perpendicular and holds it — the classic counter to a
      Doppler/PN seeker. New `ManeuverKind.Notch` (defensive, solo, a 6 s safety cap between the
      break's 3 s and the defensive spiral's 8 s; the live loop re-selects it while the missile
      lives, so the total hold can exceed the cap) + the `BfmController.Notch` law: turn toward the
      away-side beam proportional to how far the aspect still is from it (saturating at max turn — a
      head-on start turns as hard as a break), then hold wings straight through the notch (never
      turning back toward the missile if the aspect overshoots), level flight, full throttle +
      afterburner; the exit is the defensive family's (the reference has swung ≥ 90° around the nose
      — the missile is behind), a transient range opening does *not* end it. Selection
      (`Pilot.SelectEvadeManeuver`): after the committed-missile branches (one behind has already
      been notched or passed — the lag roll; one within 2 km is committed — the break) and before
      the fast/slow energy bands; the F-pole override still wins (a jet that cannot out-turn the
      missile escapes with energy). The honest basis is the RWR threat library's seeker-type read —
      the same one the pitbull state and the radio call use; an IR missile gets no notch (a heat
      seeker is not a Doppler seeker). The physical mechanism needs no seeker-level blind: the PN
      closing-speed clamp (T4.3(a)) is it — at the beam the radial velocity the seeker sees
      collapses toward zero and the PN command (clamped at zero) dies with it, for any PN-guided
      missile alike (geometrically honest: a perpendicular flyer also zeroes the range rate). A
      seeker-level track-blind was deliberately *not* added (it would break the high-crossing
      acceptance pin and contradict ARH notch-resistance reality); SARH keeps its existing indirect
      path (launcher look-down notch → illumination loss → pitbull). The gate's defender mirrors the
      phase (`MissileKinematics.Intercept`): a radar-guided type holds the beam level for
      `NotchDuration = 6.0` s (`notchEnd = reactionTime + NotchDuration`) before the same escape
      phase, an IR type keeps the plain 3 s break — otherwise the gate would bless shots the fly-out
      defeats; the memo's type hash now includes `IsRadarGuided` (the defender profile reads it; a
      collision would let the first caller's profile win — regression-pinned), and the stale "guided
      exactly as the live Steer" remark (left over from T4.3(a)) is corrected. Known simplification:
      no seeker-level notch resistance for ARH — documented, the PN clamp defeats them anyway.
  - **Measured (100 seeds):** F16vMig29 327/167 → **256/125** (ratio 1.96 → **2.05 — crosses the
    documented ≥2× anchor floor for the first time since T4.2(c) opened the gap**; battles
    70W/14L/16T → 68W/12L/20T; decisive ends 0; TTFK 403.6 → 439.6 s; survivors 675/544). The notch
    is the driver: the radar-missile Pk fell on both sides (the AIM-120D 0.01864→0.01378,
    17/912→11/798) and the battles lean on the guns (the gun Pk 0.00577→0.00493: 467→360 kills in 80
    872→73 043 shots — fewer gun duels end in kills with the radar missiles defeated, a chaotic
    downstream effect). The IR Pk is untouched by the mechanism (a defender does not notch a heat
    seeker) and moves with the re-shaped dynamics: the AIM-9X 0.00376→0.00598 (3/797→4/669), the
    R-73 0.00667→0.00672 (7/1 049→6/893), the R-27 still not dead (0 kills in 602 shots, but its
    gate-reach shots wound a target). F22vSu35 342/71 → **286/52** (ratio 4.82 → **5.5**;
    83W/4L/13T; decisive ends 0; TTFK 464.4 → 510.3 s; survivors 748/514): the notch re-shaped the
    radar-missile battle on both sides — the AIM-120D Pk fell 0.04307→0.02575 (41/952→24/932) while
    the Su-35's own R-77 barely moved (0.01098→0.01081, 12/1 093→10/925 — the SARH R-77 keeps its
    *indirect* notch path: the launcher's own look-down notch breaks the illumination → pitbull),
    and the IR shots fell with the re-shaped dynamics (the R-73 0.01086→0.00558, 11/1 013→5/896; the
    F-22's AIM-9X 0.00706→0.00343, 7/992→3/874); the gun Pk dipped (0.00401→0.00365: 342→296 kills
    in 85 302→81 202 shots). SpitfirevBf109 is **byte-identical** (guns-only era — no radar missiles
    to notch: 420/314, ratio 1.34, TTFK 56.2 s, landings 171/318, crashes 150/11). The gate/flyout
    agreement moved with the notch (the AIM-120D disagreement 77.08%→76.82% in F16vMig29,
    58.19%→51.18% in F22vSu35 — the notch phase is in the gate's defender integration too); the
    honest residual stays ~23–49% short-range arrival.
  - **Character change — the F-16's kill-ratio anchor closes:** 2.05 ≥ the documented ≥2× floor, the
    last non-Pk anchor gap of the BVR legs (the notch beat down the radar missiles on both sides,
    the battle leaned on the guns, and the F-16 never loses the aggregate). The eight modern-missile
    Pk anchors still fail (0–0.026 against the 0.1 floor — T4.3 delivered in full, (a)–(d): each
    unit moved the values, not the shape; the terminal Pk roll against a defending target is the
    limiter, and the Tier-4 exit work owns the gap), and the decisive ends stay 0 on both jet legs
    (the Tier-4 decisive-end gap, documented).
  - **Bands re-derived an eighth time** (±20%, character-preserving, from the exact kills/shots
    ratios): F16vMig29 BlueKillRate [2.048, 3.072], RedKillRate [0, 1.5], TTFK [351.68, 527.52] s,
    AIM-120D [0.01103, 0.01654], R-27 [0, 0.02], R-73 [0.00538, 0.00806], AIM-9X [0.00478, 0.00717],
    gun [0.00394, 0.00591]; F22vSu35 [2.288, 3.432] / [0, 0.624] / [408.24, 612.36] s / AIM-120D
    [0.0206, 0.0309] / R-77 [0.00865, 0.01297] / R-73 [0.00446, 0.0067] / AIM-9X [0.00275, 0.00412]
    / gun [0.00292, 0.00437]; SpitfirevBf109 unchanged (byte-identical). The F-16's MinKillRatio
    stays 1.5 (the measured 2.05 cannot fail its own guard; ≥2× is now an anchor that *passes*).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor runs end
    197/145 (F16vMig29; baseline 256/125) and 187/32 (F22vSu35; baseline 286/52) and each fails **10
    checks** — the Blue kill rate (1.97 < 2.048 / 1.87 < 2.288), the kill ratio (1.36 < 1.5 on the
    F-16 leg — still failing since the PN baseline; 5.84 passes on the F-22 leg), the missile Pk
    floors (F16: AIM-120D 0/2, R-73 0/29, AIM-9X 0/17; F22: all four — 0/4, 0/3, 0/9, 0/79), the gun
    Pk (0.00392 < 0.00394 / 0.00254 < 0.00292: the gun does all the killing — 342 / 219), and all
    four dead-weapon guards on both legs (2/3/17/29 shots on F16vMig29, 4/3/9/79 on F22vSu35 — every
    one fired, none ever damaged a target; the R-73's single reaching shot on the F-22 leg is a
    Miss, not a Hit, so the guard fires there too). The Red kill rates (1.45 / 0.32), the
    directions, the TTFKs (480 / 581.8 s — the F-22's inside its [408.24, 612.36] band: the (d)
    baseline's later first kill pulled the ceiling up; under the (c) bands it failed), and the R-27
    Pk stay in band. The halved motor fails **3** checks in F16vMig29 — one Pk *ceiling* and two
    *floors* (the AIM-120D 0.03058 > 0.01654, 20/654 — the selection effect amplified by the
    re-shaped baselines; the R-73 0.00325 < 0.00538, 1/308; the AIM-9X 0 < 0.00478, 0/244 — flipped
    from a ceiling failure on the T4.3(c) re-derivation: the (d) baseline's IR Pk rose
    0.00376→0.00598, dragging its floor to 0.00478; the Blue rate 2.51 and the gun 0.00447 pass
    where the (c) bands failed them — a character change) — and **3** in F22vSu35 (the AIM-120D
    0.04988 > 0.0309, 43/862; the AIM-9X 0.0056 > 0.00412, 2/357 — the (d) baseline's radar/IR Pks
    fell, dragging the ceilings down; the R-73 0.00422 < 0.00446, 1/237); the dead-weapon guard
    stays silent on both halved legs (the halved missiles still wound targets); both Slow tests pass
    (their assertions are the robust kind — "the matrix fails" + the guard / a Pk-or-kill-rate
    failure, not an exact set).
  - **Golden re-pinned:** `ModernBattleGolden` `b4701e46…43beb` → `a437e2fc…ab2c0` (the notch
    changes the canonical battle's event sequence — defenders notch the radar missiles — so the
    jets' end positions move; the re-pin follows the T4.3(a)–(c) precedent — a combat change moves
    the golden — and the same-seed determinism canary still passes).
  - **SEAD canary re-pinned (seed 1002):** the (d) notch reshapes the canonical default-seed battle
    and the SEAD canary's stochastic kill stack no longer closes on that stream: the Su-30SMs (Red's
    SEAD aircraft) die in the merged fight still carrying their ARMs (under T4.3(c) they fired at
    ~452–493 s and survived), and the F-15EXs' ARM hits on the default seed fall 2→1 — the Red SAM
    Battery is left at integrity 0.116 (it still launches and hits; destroying an emitter takes two
    hits on it — the fuze damage 0.5–0.9 against integrity 1.0 — a draw the default seed does not
    complete). The mechanism itself is unchanged (the (d) diff touches nothing in
    `TrySead`/`TryLaunchArm`/ground-contact detection, and `TryLaunchArm` has no no-escape gate; the
    seeker is pinned in isolation by `AntiRadiationTests`): a 20-seed sweep (seeds 1000–1019)
    destroys an emitter on **20/20 seeds** — three of them destroy both batteries — so the failure
    was a one-stream canary, not a regression. `SeadBattleTests` re-pinned to seed 1002 (a battle
    where the full chain resolves on both sides: all 8 ARMs launch, 4 hit, both SAM batteries
    destroyed), following the repo's re-pin precedent (`WeaponCanaryTests`, the determinism golden);
    the assertions are unchanged.
  - **Files:** `AI/Maneuvers.cs` (the Notch metadata), `AI/BfmController.cs` (the Notch law),
    `AI/Pilot.cs` (the evade selection), `Weapons/MissileKinematics.cs` (the gate's notch mirror +
    the memo type hash), `Validation/ValidationBands.cs` (re-derived),
    `Validation/ExternalAnchors.cs` (comment), `docs/architecture.md` (the PN/notch + gate
    paragraphs), `docs/validation.md` (re-anchored tables + "What T4.3(d) changed"),
    `docs/realism-roadmap.md` (T4.3 done), `TODO.md`.
  - **Tests:** `BfmControllerTests` (the Notch law flies perpendicular and holds the beam),
    `PilotTests` (the evade selection: 7 geometry cases — radar-guided missiles get the notch, the
    committed-missile branches and the F-pole override win where they should), `ManeuverTests` (the
    Notch metadata case), `MissileKinematicsTests` (the gate mirror notches a radar missile but not
    an IR one; the memo key carries the guidance flag), `OutcomeDistributionTests` (re-pinned: the
    F-16's kill-ratio anchor drops from the expected failing set), `MutationCheckTests` (doc
    comments re-measured), `ValidationMatrixTests`, `DeterminismTests` (the golden),
    `SeadBattleTests` (seed re-pinned 20261116 → 1002 — the notch reshapes the default-seed battle's
    ARM kill stack; assertions unchanged), `WeaponCanaryTests` (canary seed 1003), `ProgramTests`
    (comment).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (1058, +11); full suite green
    (1074, +11 — the Slow golden passes on the re-pinned constant, the two Slow mutation tests on
    the re-measured numbers, the outcome canary on the re-derived bands, the SEAD canary on the
    re-pinned seed 1002).
  - **Next:** T4.3 complete (a–d) — one PR. The Tier-4 exit's remaining half: the Pk-anchor
    calibration (the eight modern-missile Pk anchors; the terminal Pk roll is the limiter) and the
    decisive-end gap.

- [x] **T4.3(c) — Wipeout/attrition** (2026-12-08). The third unit of T4.3 (missile guidance and
      engagement depth): damage now degrades the whole jet, not just its g. `Aircraft` gains two
      integrity ramps on the `EffectiveMaxG` doctrine — `EffectiveSensorFactor` (0.5 +
      0.5·Integrity) and `EffectiveGunRate` (the same ramp on the gun's cyclic rate) — and one
      binary gate, `MissilesServiceable` (Integrity ≥ 0.5). The sensor ramp shrinks the radar,
      IR-seeker-lock, and IRST reach in `SensorSystem` (the suite's SEAD reach too) and the pilot's
      sensor-range fire-control term alike (the decision/gate agreement rule); **visual range is the
      pilot's eyes and is not damageable**. The gun ramp slows a jammed gun mount in
      `WeaponsSystem.FireGuns`. The serviceability gate is binary because a missile hit's fuze
      damage is 0.5–0.9: a jet hit by a missile that survives takes its launch/arming systems with
      it, so `TryLaunchMissile`/`TryLaunchArm` refuse every missile and `Pilot.InEnvelope` agrees
      (its missile check mirrors the same 0.5 line). The thresholds are representative doctrine, not
      published anchors (the `minLaunchRange` convention): fuze damage 0.5 + rng·0.4 leaves a
      surviving missile hit at integrity ≤ 0.5 (missiles dead); below 0.35 a pilot aborts; the
      0.35–0.5 regime keeps fighting with the gun only. And the mission-level end condition: below
      `Pilot.AbortIntegrity` (0.35, new internal constant) a pilot aborts the sortie exactly like a
      fuel emergency — the same discrete decision, the same reaction gate, the cause named in the
      Apply event (`Revalidate`'s damage clause + the cause-differentiated event) — flies home, and
      lands; the battle-end check reads a landed jet as out of the fight, so a wing that bleeds
      damage runs out of fighters without a total wipeout. **No new RNG draws**: every ramp is a
      pure function of integrity, so an undamaged battle is bit-identical and only the damage path
      and the golden move. Known gaps, documented: a damaged jammer is not yet modelled (the EW side
      reads the pristine `JammerPower`), and ground units/ships keep their own simpler damage rules.
  - **Acceptance — the mission-level end condition.** The roadmap asks for a mission-level end
    condition and damage that degrades sensors and weapons as well as g. Delivered and pinned: the
    end condition exists (`AttritionTests.Attrition_Decides_The_Battle_With_Zero_Kills` — a battle
    ends with one wing landed and zero kills), and every factor is integrity-scaled (sensors, gun,
    missiles, g). Measured: the attrition did **not** raise the canonical BVR legs' decisive ends —
    they fell to **0/100** on both F16vMig29 and F22vSu35 (each was 1 after T4.3(b)): the wounded
    jets bleed speed and altitude and the battle times out instead of resolving; attrition made the
    jets less lethal, not the battles more decisive. Documented as the Tier-4 gap ("a canonical BVR
    battle can reach a decisive end within the tick cap"), not hand-tuned (the tier rule). The
    attrition shows where battles *do* end: the WWII dogfight's 171 Blue / 318 Red landings (the
    damage aborts fly them home) where the T4.3(b) baseline had 79 / 329 on fuel alone.
  - **Measured (100 seeds, the seventh band re-derivation).** All three baselines moved — the WWII
    dogfight for the first time since T4.2(d), because its gun rate now degrades. F16vMig29 359/193
    → **327/167** (ratio 1.86 → **1.96 — the edge grew**; TTFK 407.3 → 403.6 s; 70W/14L/16T; 0
    decisive ends): the close-range weapons fire less (the aborts pull wounded jets out of the
    merge: the AIM-9X 893 → 797, the R-73 1 169 → 1 049, the gun 93 718 → 80 872 shots) and the
    total kills fell on both sides; the radar-missile Pk rose (the AIM-120D 0.00999 → **0.01864**,
    10/1 001 → 17/912 — the wounded defenders are harder to shake), the IR Pk fell (the AIM-9X
    0.00784 → **0.00376**, 7/893 → 3/797 — the wounded launchers lose lock aspect and the
    serviceability gate grounds the worst-wounded; the R-73 0.00684 → **0.00667**), and the gun Pk
    rose slightly (0.00562 → **0.00577**: 467 kills in fewer shots). F22vSu35 390/119 → **342/71**
    (ratio 3.28 → **4.82 — the F-22's edge grew more**: the attrition cut the Su-35's kills nearly
    in half while the F-22's fell less — the first-look advantage keeps shooting into a degrading
    fight; TTFK 482.9 → 464.4 s; 0 decisive ends): the radar Pk rose on both sides (the AIM-120D
    0.02146 → **0.04307**, 23/1 072 → 41/952; the R-77 0.01055 → **0.01098**), the IR Pk fell on the
    F-22's side (the AIM-9X 0.02092 → **0.00706**, 25/1 195 → 7/992) and rose on the Su-35's (the
    R-73 0.00873 → **0.01086**, 12/1 375 → 11/1 013), and the gun Pk dipped (0.00444 → **0.00401**:
    342 kills in 85 302 shots). SpitfirevBf109 430/353 → **420/314** (ratio 1.22 → **1.34**; TTFK
    56.1 → 56.2 s; gun Pk 0.00218 → **0.00214** — the degraded gun rate fires slower, 734 kills in
    342 830 shots); 171/318 jets land (the damage aborts) and 150/11 crash. The eight modern-missile
    Pk anchors **still fail in kind** (0–0.043 vs the 0.1 floor) — the attrition moved the values,
    not the shape; unit (d) (beam/notch evasion) closes the rest. The `OutcomeDistributionTests`
    anchor pins are unchanged (the same 6/2/5 failing set); the guard bands are re-derived (±20%,
    character-preserving) and the guard is clean on the unmutated model (the R-27 still wounds a
    target: 0 kills, 0/707).
  - **Golden re-pinned:** `ModernBattleGolden` `5a66…12cb4` → `b4701e46…43beb` (the attrition moves
    the event sequence — wounded jets leave the fight instead of fighting on at full effectiveness —
    so the jets' end positions move; the re-pin follows the T4.1(a)/T4.3(a)/(b) precedent — a combat
    change moves the golden — and the same-seed determinism canary still passes).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor runs end
    201/146 (F16vMig29; baseline 327/167) and 204/40 (F22vSu35; baseline 342/71) and each fails **10
    checks** — the Blue kill rate (2.01 < 2.616 / 2.04 < 2.736), the kill ratio (1.38 < 1.5 on the
    F-16 leg — still failing since the PN baseline; 5.1 passes on the F-22 leg), the missile Pk
    floors (F16: AIM-120D 0/5, R-73 0/27, AIM-9X 0/15; F22: all four — 0/1, 0/3, 0/9, 0/77), the gun
    Pk (0.00403 < 0.00462 / 0.00272 < 0.00321: the gun does all the killing), and all four
    dead-weapon guards on both legs (5/4/15/27 shots on F16vMig29, 1/3/9/77 on F22vSu35 — every one
    fired, none ever damaged a target; the R-73's single reaching shot on the F-16 leg is a Miss,
    not a Hit, so the guard still fires); the Red kill rates (1.46 / 0.4), the directions, the TTFKs
    (480 / 537.2 s), and the R-27 Pk stay in band. The halved motor fails **3** checks in F16vMig29
    — all Pk *ceilings* (the AIM-120D 0.02314 > 0.02237, 18/778; the R-73 0.00937 > 0.00801, 4/427;
    the AIM-9X 0.00573 > 0.00452, 2/349 — flipped from *inside* its band on the T4.3(b)
    re-derivation: the T4.3(c) baseline's IR Pk fell 0.00784→0.00376, dragging the ceiling to
    0.00452) — and **2** in F22vSu35 (the R-77 0.00257 < 0.00878 floor, 2/777; the R-73 0.00701 <
    0.00869 floor, 3/428 — the F-22's AIM-120D 0.04385 and AIM-9X 0.00771 flipped back *inside*
    their bands as the baseline moved their Pk up 0.02146→0.04307 and down 0.02092→0.00706); the
    dead-weapon guard stays silent on both halved legs (the halved missiles still wound targets);
    both Slow tests pass (their assertions are the robust kind — "the matrix fails" + the guard / a
    Pk-or-kill-rate failure, not an exact set).
  - **Tests.** `AttritionTests` (new, 9: the two damage ramps hold a half floor; a damaged radar
    loses reach but the eyes do not; a damaged gun fires slower; a wounded jet cannot launch
    missiles; a wounded pilot does not plan the shot the gate would refuse — the decision/gate
    agreement; a badly damaged pilot aborts the mission; a glancing hit keeps the pilot fighting —
    the 0.35–0.5 gun-only regime; the damage abort survives the reaction gate — the T1.4 discipline;
    the attrition decides the battle with zero kills — the acceptance pin), `DeterminismTests` (the
    golden re-pinned), `ValidationMatrixTests` (the synthetic aggregate re-anchored to the T4.3(c)
    baseline), `ExternalAnchorTests` + `ProgramTests` (the re-anchored pins/comments),
    `OutcomeDistributionTests` (the doc comment re-anchored; the anchor pins unchanged),
    `MutationCheckTests` (doc comments re-measured — pending the four legs).
  - **Docs.** `docs/realism-roadmap.md` (T4.3(c) marked done + the acceptance progress notes),
    `docs/architecture.md` (the attrition paragraph), `docs/validation.md` (the re-anchored tables +
    "what T4.3(c) changed" + the gate/flyout table + the mutation section re-measured),
    `CHANGELOG.md` (this entry).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (1047, +9); full suite green
    (1063 — the Slow golden passes on the re-pinned constant, the two Slow mutation tests on the
    re-measured numbers, the outcome canary on the re-derived bands).
  - **Next:** T4.3(d) — beam/notch evasion.

- [x] **T4.3(b) — IR launch doctrine** (2026-12-08). The second unit of T4.3 (missile guidance and
      engagement depth): an IR shot is now refused when the seeker could not have locked the target
      at launch. `WeaponsSystem.TryLaunchMissile` gains an **IR lock gate** (IR types only): the
      effective IR lock is `type.LockRange × IrPhysics.AspectFactor(signatureAspect) ×
      w.MissileFactor` — the signature aspect is the angle between the target's estimated heading
      and the bearing from the estimated target to the launcher (`IrPhysics.SignatureAspect`, new: 0
      = dead ahead, the cold nose, 0.4× lock; ±π = dead astern, the exhaust plume, full lock; a
      zero-velocity estimate anchors at the side aspect, 0.7×) — and a shot beyond it is not taken:
      firing would spend the missile on a lock that never forms. No new lock-range numbers: the gate
      reuses the type's own `lockRange` through the same `AspectFactor` the IRST/RCS models already
      use. A new optional **`minLaunchRange`** field (`MissileType`, default 0 → the universal 100 m
      floor; 500 m on the eight IR data files and the built-in IR — a representative warhead-arming
      + seeker-acquisition distance, no published anchor) refuses the point-blank shots a real IR
      missile could not arm for. **Rear-aspect Pk boost needs no new mechanism**: the gate, the
      fuze's rear-hemisphere factor (`IrRearHemisphereFactor`), and the flare model's
      `DecoyProbability` already read the *same* signature geometry — pinned by a consistency test
      (a tail-aspect decoy probability is exactly 3× a head-on one). `Pilot.InEnvelope` carries the
      same IR lock check (the decision/gate agreement rule), and the gate reads only
      `EstimatedPosition`/`EstimatedVelocity` (honest sensing). Gate ordering: 100 m floor →
      `LaunchRange` cap → `MaxAspect` → **IR lock gate** → `MinLaunchRange` → `IsLaunchWorthy` →
      no-escape envelope × `launchPct` → `BuildAndLaunch`; a forced `LaunchMissile` (the canaries)
      bypasses everything but the 100 m floor.
  - **Acceptance — the geometry that binds.** The roadmap asks for IR shots inside 5 km rear-aspect
    to hit at a plausible rate and long-range IR shots to not be taken. Measured: a 5 km tail-chase
    shot against a 300 m/s fleeing target is refused by the *pre-existing* no-escape envelope (T2.1b
    — measured no-escape 1519 m at the test geometry), not by the new gate, so the rear-aspect
    "taken" acceptance test sits at 1 km (documented in the test); the refusal side proves the
    gate's aspect contribution at 4 km head-on (beyond the 3.2 km front lock — a pure aspect-gate
    refusal, since the IR gate runs before no-escape). The acceptance pair + a min-launch-range pair
    (300 m refused / 600 m taken) + a radar contrast (an ARH missile is unaffected on the same
    head-on geometry) are pinned in `WeaponsSystemTests`.
  - **Measured (100 seeds, the sixth band re-derivation).** The WWII dogfight is **byte-identical**
    (guns only; no missiles). F16vMig29 400/209 → **359/193** (ratio 1.91 → **1.86 — the edge
    held**; TTFK 409.3 → 407.3 s, one decisive end): IR launches fell (the AIM-9X 910 → 893, the
    R-73 1 287 → 1 169 — the refused shots are the long-range head-on ones the seeker could not have
    locked and the point-blank ones before the warhead arms) and the remaining IR shots are the
    better aspects — the AIM-9X Pk rose 0.00659 → **0.00784**, the R-73 0.00622 → **0.00684**; the
    radar-missile Pk moved with the re-shaped battle dynamics (the AIM-120D 0.01424 → **0.00999**,
    14/983 → 10/1001 — a chaotic downstream effect, not a direct IR one) and the gun Pk fell 0.00606
    → **0.00562** (the merge geometry shifted). F22vSu35 392/103 → **390/119** (ratio 3.81 → **3.28
    — the F-22's edge shrank**: the IR doctrine improved the IR shots on both sides — the F-22's
    AIM-9X 0.01637 → **0.02092** (20/1222 → 25/1195), the Su-35's R-73 0.00771 → **0.00873**
    (12/1557 → 12/1375, fewer but better-aspect) — while the radar-missile Pk fell with the dynamics
    (the AIM-120D 0.03598 → **0.02146**, the R-77 0.01395 → **0.01055**) and the Su-35's aggregate
    kills rose 103 → 119; TTFK 476.2 → 482.9 s, one decisive end (was 2)). The eight modern-missile
    Pk anchors **still fail in kind** (0–0.021 vs the 0.1 floor) — the doctrine improved the
    *selection* of IR shots, but the per-shot terminal Pk roll still fails on most shots that reach
    the fuze; units (c)–(d) close the rest. The `OutcomeDistributionTests` anchor pins are unchanged
    (the failing set is the same); the guard bands are re-derived (±20%, character-preserving) and
    the guard is clean on the unmutated model (the R-27 still wounds a target: 0 kills, 0/766).
  - **Golden re-pinned:** `ModernBattleGolden` `1255…60d40` → `5a66…12cb4` (the IR gate changes
    which shots the canonical battle takes, so the event sequence and the jets' end positions move;
    the re-pin follows the T4.1(a)/T4.3(a) precedent — a weapons change moves the golden — and the
    same-seed determinism canary still passes).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor run ends
    224/150 (baseline 359/193) and fails **10 checks** — the Blue kill rate (2.24 < 2.872), the kill
    ratio (1.49 < 1.5 — still failing since the PN baseline), the three missile Pk floors (AIM-120D
    0/3, R-73 0/21, AIM-9X 0/20), the gun Pk (0.00404 < 0.0045: 374/92 567), and all four
    dead-weapon guards (3/6/20/21 shots, zero damaging hits); the Red kill rate (1.5), the
    direction, the TTFK (477.8 s), and the R-27 Pk stay in band. The F-22vSu-35 leg fails 10 too
    (the Blue rate 2.36 < 3.12, the four missile Pk floors — AIM-120D 0/1, R-77 0/3, AIM-9X 0/8,
    R-73 0/92 — the four dead-weapon guards, the gun Pk 0.00292 < 0.00355; the Red rate 0.7, the
    ratio 3.37, the TTFK 534.5 s in band). The halved motor fails **2** checks in F16vMig29 — both
    Pk *ceilings* (the AIM-120D 0.02275 > 0.01199, 19/835; the R-73 0.01104 > 0.00821, 5/453: the
    gate's shrunken envelope admits fewer launches and the shorter terminal flights lose less energy
    to seeker noise, so the Pk rises out of the band) — with the AIM-9X's 0.00935 (4/428) landing
    back *inside* its re-derived band [0.00627, 0.00941] — and **4** in F22vSu35 (the AIM-120D
    0.03413 > 0.02575 ceiling — flipped from the T4.3(a) floor failure, the R-77 0.0063 < 0.00844
    floor, the R-73 0.00364 < 0.00698 floor — flipped from ceiling, the AIM-9X 0.00755 < 0.01674
    floor), the dead-weapon guard silent on both legs; both Slow tests pass (their assertions are
    the robust kind — "the matrix fails" + the guard / a Pk-or-kill-rate failure, not an exact set).
  - **Tests.** `IrPhysicsTests` (the signature-aspect geometry: dead-ahead/abeam/dead-astern + the
    heading flip; `SeekerLockRange` front 1600 / side 2800 / rear 4000 at lock 4000, weather linear,
    the monotonic front→rear sweep), `WeaponsSystemTests` (the acceptance pair + the
    min-launch-range pair + the radar contrast, with a `ContactFlying` fixture helper — a contact
    with an estimated velocity, which the gate reads), `PilotTests` (the decision/gate agreement: an
    IR shot beyond the aspect-scaled lock is not taken, the pilot stays `Engage`, no Fox 1),
    `ElectronicWarfareTests` (the gate ↔ flare coherence: the tail/head-on lock ratio and the
    decoy-probability ratio are the same geometry, `pTail == 3 × pHeadOn` exactly),
    `LoaderFuzzTests` (`minLaunchRange` in the schema fuzz: absent → 0, negative rejected, explicit
    500 read back), the 18 pre-T4.3(b) IR-geometry re-geometries in the quick suite (the side-anchor
    0.7× lock moved the built-in IR's side lock to 2.8 km — the tests were re-geometried inside the
    new lock, no anchor edits), `DeterminismTests` (the golden re-pinned), `ValidationMatrixTests`
    (the synthetic aggregate re-anchored to the T4.3(b) baseline), `OutcomeDistributionTests` (the
    doc comment re-anchored; the anchor pins unchanged), `MutationCheckTests` +
    `MissileKinematicsTests` (the hand-clones carry the new `MinLaunchRange` — the mutated catalogs
    stay faithful to the schema), `ProgramTests` (the band comment).
  - **Docs.** `docs/realism-roadmap.md` (T4.3(b) marked done + the acceptance progress note),
    `docs/architecture.md` (the IR launch-doctrine paragraph), `docs/adding-content.md` (the
    `minLaunchRange` schema row + the `lockRange` aspect-scaling note + the Terminal-Pk IR
    cross-reference), `docs/validation.md` (the re-anchored tables + "what T4.3(b) changed" + the
    gate/flyout table + the mutation section re-measured), `CHANGELOG.md` (this entry).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (1038, +13); full suite green
    (1054 — the Slow golden passes on the re-pinned constant, the two Slow mutation tests on the
    re-measured numbers, the outcome canary on the re-derived bands).
  - **Next:** T4.3(c) — wipeout/attrition + damage degrading sensors/weapons.

- [x] **T4.3(a) — Proportional navigation** (2026-12-08). The first unit of T4.3 (missile guidance
      and engagement depth): the live missile's `Steer` now flies **proportional navigation** — the
      real terminal-seeker law — instead of the lead-point extrapolation it replaced.
      `GuidanceLaw.PnAcceleration` (new, `src/AirCombat.Core/Weapons/`) is a pure static function:
      the commanded acceleration is `N·V_c·λ̇` (N = 4, the classic mid-range gain) — the LOS rate
      taken *directly* from the guidance estimate's relative motion (`v⊥/|r|`, the rate the LOS unit
      vector rotates), scaled by the closing speed `V_c = −(v·r̂)` — so the missile **nulls the line
      of sight** (a collision-course fly-out) instead of chasing a predicted intercept point. The
      **closing-speed clamp** is the honest part: textbook PN flips the gain's sign when the aspect
      stops closing (`V_c < 0` — a target that has crossed behind and is pulling away), turning the
      missile the wrong way; the law clamps `V_c` at zero, so a non-closing aspect gets **no
      command** (the missile flies straight on its current course) — the PN beam weakness that
      notch/beam evasion (T4.3(d)) exploits, modelled honestly rather than papered over. The CA
      acceleration estimate stays part of the seeker model (recorded for the pitbull's fixed-point
      extrapolation) but is no longer extrapolated into a lead point.
  - **The three `Steer` call sites** (terminal seeker — the Kalman track; midcourse datalink — the
    launcher's radar contact; pitbull — the fixed intercept point) all route through the one law;
    the dead `AccLeadTime` constant is deleted from `WeaponsSystem`. The **launch gate's two-body
    mirror keeps its coarser lead-point predictor** — a deliberate T4.3(a) boundary: the gate is a
    launch filter, not the fly-out, and leaving it on the old law keeps the AI's fire decisions (and
    the whole validation baseline's *launch* behaviour) untouched while the live missile's fly-out
    gets the real law. (Porting PN into the gate was tried and reverted: it broke three gate tests —
    the canonical-geometry launches are perpendicular to the LOS, where PN correctly commands
    nothing — and would have changed the AI's fire decisions, a combat-power regression out of scope
    for this unit.)
  - **The acceptance pin — the high-crossing miss distance falls.** A 20-seed sweep (seeds
    1000–1019, AIM-120D, 12 km initial range, both jets level at 9 km, Blue north / Red crossing
    east) measures the miss distance under PN vs the old lead-point steer: **PN 9.3–15.6 m (mean
    ~12.4) vs the old steer's 17.9–24.9 m (mean ~21.5)** — a clean separation. The new
    `WeaponCanaryTests.HighCrossing_Aim120d_MissDistance_Falls_With_Pn` canary asserts every seed's
    shot fuze-resolves with `ClosestApproach < 17 m` (margin on both sides). The assertion is the
    **miss distance, not a hit**: the terminal Pk roll is a stochastic draw that ramps almost
    linearly across consecutive seeds at the fuze's stream position (a .NET `Random` property), so a
    hit-based crossing canary would pin an RNG artifact rather than the guidance — documented in the
    test. The head-on canary's seed re-pinned 1004 → 1002 (PN re-aimed the fly-out and moved the Pk
    roll's draw).
  - **Measured (100 seeds, the fifth band re-derivation).** The WWII dogfight is **byte-identical**
    (guns only; no missiles). F16vMig29 314/164 → **400/209** (ratio **1.91 — the edge held**; the
    kills rose on both sides as PN's gentler fly-out reaches the fuze more often, and the first kill
    came sooner, TTFK 437.2 → 409.3 s, with one decisive end appearing (was 0)); the AIM-120D Pk
    fell 0.02277 → **0.01424** (the shot count fell 1 054 → 983 and the kills 24 → 14 — PN burns
    less energy, so more shots reach the fuze, but the terminal Pk roll still fails on most), the
    gun Pk rose 0.00572 → **0.00606** (the battles are longer, so more rounds fly). F22vSu35 350/110
    → **392/103** (ratio 3.18 → **3.81 — the F-22's edge grew**: its fire-and-forget active closes
    on a maneuvering target better under PN, the AIM-120D Pk 0.02955 → **0.03598**, 32 → 38 kills;
    the Su-35's R-77 rose 0.00781 → 0.01395, its R-73 fell 0.01206 → 0.00771; TTFK 481.2 → 476.2 s).
    The eight modern-missile Pk anchors **still fail in kind** (0–0.036 vs the 0.1 floor) — PN
    improved the fly-out, but the per-shot Pk is still an order of magnitude below the published
    floor, the dominant limiter being the terminal turn budget against a defending target, not the
    guidance law alone; units (b)–(d) close the rest. The `OutcomeDistributionTests` anchor pins are
    unchanged (the failing set is the same); the guard bands are re-derived (±20%,
    character-preserving) and the guard is clean on the unmutated model (the R-27 still wounds a
    target).
  - **Golden re-pinned:** `ModernBattleGolden` `7b92…ba013` → `1255…60d40` (PN re-aims every missile
    fly-out in the canonical battle, so the event sequence and the jets' end positions move; the
    re-pin follows the T4.1(a) precedent — a guidance change moves the golden — and the same-seed
    determinism canary still passes).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor run ends
    224/151 (baseline 400/209) and fails **10 checks** — the Blue kill rate (2.24 < 3.2), the kill
    ratio (1.48 < 1.5 — new on the PN baseline: the T4.2(c) mutation kept 1.52 ≥ 1.5), the three
    missile Pk floors (AIM-120D 0/3, R-73 0/29, AIM-9X 0/20), the gun Pk (0.00407 < 0.00485: 375/92
    168), and all four dead-weapon guards (3/5/20/29 shots, zero damaging hits); the Red kill rate
    (1.51), the direction, the TTFK (477.8 s), and the R-27 Pk stay in band. The F-22vSu-35 leg
    fails 10 too (the Blue rate 2.4, the five Pk floors, the four dead-weapon guards; the Red rate
    0.60, the ratio 4.00, the TTFK 530.5 s in band). The halved motor fails **3** checks in
    F16vMig29 — all Pk *ceilings* (the AIM-120D 0.02312 > 0.01709, the R-73 0.01027 > 0.00746, the
    AIM-9X 0.0167 > 0.00791: the gate's shrunken envelope admits fewer launches — 865 vs 983, 479 vs
    910 — and the shorter terminal flights lose less energy to seeker noise, so the Pk rises out of
    the band; the T4.2(c) mutation fell below floors instead) — and **3** in F22vSu35 (the AIM-120D
    0.02708 < 0.02879 floor, the R-77 0.0043 < 0.01116 floor, the R-73 0.0122 > 0.00925 ceiling),
    the dead-weapon guard silent on both legs; both Slow tests pass (their assertions are the robust
    kind — "the matrix fails" + the guard / a Pk-or-kill-rate failure, not an exact set).
  - **Tests.** `GuidanceLawTests` (new, 7: the collision-course fixed point, the stationary-target
    fixed point, the closing-speed clamp — no command, never reversed, the off-axis `N·V_c·λ̇`
    magnitude/direction, linearity in `V_c` and in `λ̇`, the N = 4 gain), `WeaponCanaryTests` (the
    crossing canary + the `seed` parameter on `BuildCanary` + the seed re-pin + the class-doc note),
    `ShotRecordTests` / `WeaponsSystemTests` (the two beam tests redesigned around the
    teleport-vs-PN rule — pre-placed off-axis closing geometry instead of mid-window teleports,
    which kick the Kalman track's velocity estimate into a non-closing aspect),
    `ValidationMatrixTests` (the synthetic aggregate re-anchored to the T4.3(a) baseline),
    `OutcomeDistributionTests` (the doc comment re-anchored; the anchor pins unchanged),
    `DeterminismTests` (the golden re-pinned), `MutationCheckTests` (doc comments re-measured),
    `ProgramTests` (the band comment).
  - **Docs.** `docs/realism-roadmap.md` (T4.3(a) marked done + the Tier-4 exit progress note),
    `docs/architecture.md` (the guidance-law paragraph + the gate paragraph's lead-point boundary +
    the "where things live" row), `docs/validation.md` (the re-anchored tables + "what T4.3(a)
    changed" + the canary section + the gate/flyout table + the mutation section re-measured),
    `CHANGELOG.md` (this entry).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (1025); full suite green (1041,
    +8: the 7 `GuidanceLawTests` and the crossing canary — the Slow golden passes on the re-pinned
    constant, the two Slow mutation tests on the re-measured numbers).
  - **Next:** T4.3(b) — IR launch doctrine.

- [x] **T4.2(d) — WWII re-calibration** (2026-12-07/08). The fourth and final unit of T4.2: the
      eight WWII prop files are re-derived from the physical model under one convention, and the
      bands are re-derived from the new baseline. No flight-model or weapons code changes — the unit
      is data + bands + tests + docs (the re-calibration is data under the existing model).
  - **Flight — the sea-level-equilibrium convention.** Unit (a)'s prop data was a patchwork of
    published figures whose sea-level full-throttle equilibria were arbitrary (each airframe matched
    its field max at a different altitude, or never: the F4U-4's equilibrium sat 42% below its
    published max at sea level — 96.9 vs 230 m/s — and still only 66% of it at 7.6 km; the A6M5 ran
    94% at sea level and 128% at 7.6 km, the Zero faster than the Mustang). The convention: the
    sea-level full-throttle thrust = drag equilibrium equals the published max speed — `maxThrust =
    P·η/v*` (η = 0.85, the power curve's kink at the published speed) and `cd0 = P·η/(v*·qS) −
    k·cl²` (qS = ½ρ₀v*²S, cl = mg/qS), over published mass/wing area/power/speed (combat weights:
    P-51D 3900 kg / 21.65 m², F4U-4 31.8 m², A6M5 2733 kg / 21.34 m², Bf 110 5800 kg). `maxSpeed` is
    the published maximum speed, consistently sourced (the unit-a values were a patchwork — some at
    sea level, some at altitude, some off the record entirely: Bf 109 210→177.8, F4U-4 230→199.2, Fw
    190 210→181.1, Yak-9 194→182.5, A6M5 148→156.9, Bf 110 183→156.4, P-51D 195→195.3, Spitfire
    182→182.5 m/s). Resulting `maxThrust`/`cd0`: Spitfire 5440 N / 0.0112, Bf 109 5187 / 0.0157,
    P-51D 4801 / 0.0092, F4U-4 6686 / 0.0081, Yak-9 3647 / 0.0098, Fw 190 5951 / 0.0159, A6M5 4572 /
    0.0139, Bf 110 9337 / 0.0115 — all eight verify at eqSL/v* = 1.000 (the `FlightModelTests`
    equilibrium tests assert it: ±5% at sea level from two starting speeds). The accepted
    consequence (documented in `adding-content.md`): the supercharged engine holds power with
    altitude while drag falls, so the equilibrium climbs *above* the published figure with altitude
    (+12–17% at 3–4 km, +22–34% at 7.6 km) — a documented model gap (no engine density falloff), not
    a data error.
  - **Guns — the rate-weighted representative round.** A mixed gun/cannon fit's representative round
    now carries the fit's *rate-weighted* average energy per round (per-pass energy ÷
    rounds-per-pass — a gun that fires faster contributes more), flies at the largest-caliber
    barrel's muzzle velocity, and the fit's total cyclic rate is the sum over all barrels; `gunAmmo`
    is the sum of all barrels' magazines. (Unit (b)'s draft was count-weighted — it let a slow
    cannon dominate the fit's energy.) All eight re-derived from per-gun data: Spitfire (C wing: 2×
    Hispano Mk V + 4× .303 — rep. round the 20 mm Hispano: 5900 rpm, 870 m/s, 0.0378 kg, 1640
    rounds), Bf 109 G-6 (2× MG 131 13 mm + 1× MG 151/20: 2020 rpm, 820 m/s, 0.0631 kg, 750), P-51D
    (6× .50: 4200 rpm, 890 m/s, 0.0419 kg, 1880), F4U-4 (6× .50: 4200 rpm, 890 m/s, 0.0419 kg,
    2400), Yak-9 (1× Ns-23 + 1× UBS 12.7: 1250 rpm, 820 m/s, 0.0605 kg, 320), Fw 190 A-8 (2× MG
    151/20 + 2× MG 131 13 mm: 2740 rpm, 820 m/s, 0.0733 kg, 1100), A6M5 (2× 7.7 + 2× 20 mm: 3200
    rpm, 780 m/s, 0.0462 kg, 1650), Bf 110 C-4 (3× MG 17 + 2× MG FF/M — the file had inherited the
    Bf 109's MG 151/20 + MG 131 mix, which a C-4 did not carry: 4680 rpm, 700 m/s, 0.0343 kg, 1020).
  - **Measured (100 seeds):** SpitfirevBf109 334/288 → **430/353** (ratio 1.16 → **1.22 — a slight
    Spitfire edge, inside the historical near-parity band** [0.8, 2]; battles 50W/30L/20T; decisive
    ends 100; TTFK 51.1 → 56.1 s — still below the 1-minute anchor floor; gun Pk 0.00113 →
    **0.00218** (783/359 890 — the battles shorten, so fewer rounds fly); landings 131/382 → 79/329
    — the Bf 109's shorter fuel endurance (680 s vs 850 s usable) still lands its wing earlier;
    crashes 244/44 → 143/8). F16vMig29 and F22vSu35 are **byte-identical** to the T4.2(c) baseline
    (314/164 and 350/110 — jet-only engagements; the re-measured `--validate` run confirms it).
  - **Character change — the WWII gun Pk anchor now fails:** 0.00218 is above the 1/600 ceiling of
    the published rounds-per-kill spread (the rate-weighted rep. round is ~1.3× more lethal per
    round than the best published WWII figure, the 7.7 mm at ~608 rounds/kill; the model: ~460) — a
    new documented model gap (the crude dispersion model is the suspect; T4.3 territory), not an
    anchor edit. The `OutcomeDistributionTests` canary pins the new exact failing set (6 anchors / 0
    guards on F16vMig29, **2** / 0 on SpitfirevBf109 — gun Pk + TTFK, 5 / 0 on F22vSu35); the guard
    is clean on the re-derived bands.
  - **Anchors after the re-derivation:** F16vMig29 fails 6 of 7 (unchanged). SpitfirevBf109 fails
    **2 of 3** — the gun Pk (0.00218 > 1/600 — new in T4.2(d)) and the TTFK (56.1 s < 60 s); passes
    the ratio (1.22 in [0.8, 2]). F22vSu35 fails 5 of 7 (unchanged). The tier rule holds (no `pk`
    edits, no anchor edits — the gun Pk failure is a documented model gap).
  - **Files:** `data/aircraft/{spitfire,bf109,p51d,f4u4,yak9,fw190,a6m5,bf110}.json` (the eight
    props: `maxSpeed` → the consistently-sourced published maximum, derived `maxThrust`/`cd0`, the
    rate-weighted gun spec over each airframe's real guns, real magazine capacities),
    `Validation/ValidationBands.cs` (the SpitfirevBf109 bands re-derived: kill rates [3.44,
    5.16]/[2.824, 4.236], TTFK [44.88, 67.32] s, gun Pk [0.00174, 0.00262]), `docs/architecture.md`
    (the representative-round paragraph), `docs/adding-content.md` (the `cd0`/`maxSpeed` derivation,
    the magazine-capacity rule, the rate-weighted rep. round), `docs/validation.md` (re-anchored
    tables + "what T4.2(d) changed"), `docs/realism-roadmap.md` (T4.2 done).
  - **Tests:** `AircraftDataTests` (the References table → the consistently-sourced published
    maximums; the eight gun pins; the modern-vs-WWII lethality factor 5×→4× — the F-16's M61 round
    is now 4.7× the Spitfire's Hispano; the Spitfire/Bf 109 differ-by-~1.5× comment),
    `JsonLoadingTests` (the cd0 plausibility floor 0.01→0.005 — the F4U-4's 0.0081 is the minimum),
    `FlightModelTests` (the two equilibrium tests re-anchored: sea level settles *at* the published
    max (±5%, from 150 and from 1.5×max); rated altitude settles *above* it (>1.0×, ≤1.5× — the
    accepted consequence)), `CanonicalEngagementTests` (the gunAmmo pins 2400/410 → 1640/750),
    `ExternalAnchorTests` (the synthetic aggregate → the T4.2(d) baseline; the test renames to
    "passes only the ratio anchor"), `OutcomeDistributionTests` (the Spitfire pin gains the gun Pk
    anchor).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (1017); full suite green (1033).
  - **Next:** T4.2 complete (a–d) — one PR. Then T4.3 (missile guidance and engagement depth).

- [x] **T4.2(c) — Turn model** (2026-12-07). The third unit of T4.2. Turning is era-appropriate: the
      requested yaw rate resolves against two physical limits instead of one hard G cap.
      `FlightModel` gains the lift ceiling — `ClMax(m)` (ClAlpha·StallAoA, default 2.1),
      `LiftLimit(m, q)` (ClMax·qS/(mg) — the load factor the wing can actually produce at dynamic
      pressure q), and `SustainedLoadFactor(a, q, thrust, drag0)` (min(EffectiveMaxG, max(1, min(n,
      lift))), n = √(max(0, T−D0)·qS/(k·(mg)²)) — the thrust-sustained load factor,
      altitude-dependent through q). `Step` computes the shared q/Mach/thrust once: the sustained
      maxBank comes from nSust (so the sustained turn rate falls with altitude — thin air raises the
      induced cost while thrust falls off; a prop loses it fast, a thrust-rich jet keeps it) and the
      instantaneous bank is min(hard G limit, LiftLimit) (below the corner speed for that load the
      wing cannot hold it and the turn stalls out — AoA-limited). Where neither new limit binds (low
      AoA: dense air, speed above corner) the bank law is exactly the pre-T4.2(c) one — the
      acceptance: sustained turn rate falls with altitude, instantaneous turn is AoA-limited.
      `Aircraft` mirrors the four turn properties via a private `TurnInputs()`; `CornerSpeed` is
      refactored onto the shared `ClMax`. `MissileKinematics.DefenderTurnRate` (the lumped 7 g gate
      model) is intentionally unchanged.
  - **Measured (100 seeds, re-anchored):** the red jets' (MiG-29, Su-35) turn authority weakens at
    altitude, which narrowed the gun's turn-dependent opening (gun kills 638→439 in F16vMig29,
    518→386 in F22vSu35) and weakened the defenders' evasive authority against the missiles'
    terminal (the AIM-120D Pk rose in both engagements, 0.01949→0.02277 and 0.02318→0.02955).
    F16vMig29 467/209 → **314/164** (ratio 2.23 → **1.91 — just under the documented 2× anchor
    floor, now a known gap**; TTFK 419.8 → 437.2 s; decisive ends 11 → 0 — the wings no longer get
    wiped out). F22vSu35 440/141 → **350/110** (ratio 3.12 → 3.18 — the edge held: the F-22's
    afterburning thrust sustains its turn; TTFK 459.1 → 481.2 s; decisive ends 5 → 2).
    SpitfirevBf109 356/388 → **334/288** (ratio 0.92 → **1.16 — the edge flipped back to a slight
    Spitfire edge**, inside the near-parity band: in denser low air the better-turning prop
    outweighs the Bf 109's speed/altitude advantage; gun Pk 0.0015→0.00113, still inside the WWII
    rounds-per-kill anchor; TTFK 51.8 → 51.1 s).
  - **Character change — the R-27 is live again:** on the T4.2(c) baseline its gate-reach shots
    wound a target (0 kills, ≥1 damaging hit — the MiG-29's turn is weaker at altitude, so the R-27
    actually catches up), so the dead-weapon guard is clean on the unmutated model;
    `ValidationBands` re-derived (±20%, character-preserving; the F16vMig29 MinKillRatio 2.0→1.5 —
    the measured 1.91 cannot fail its own guard, and ≥2× becomes a documented anchor gap), the
    `OutcomeDistributionTests` canary pins the new exact failing set (6 anchors / 0 guards on
    F16vMig29, 1 / 0 on SpitfirevBf109, 5 / 0 on F22vSu35), and `ValidationMatrixTests`' synthetic
    aggregate is the true T4.2(c) baseline (TTFK 437.2; AIM-120D 1054/24, R-27 780/0 + 1 damaging,
    R-73 1133/8, AIM-9X 828/7, gun 76802/439); the dead-weapon test flips to "does not trip".
  - **Anchors after the re-derivation:** F16vMig29 fails 6 of 7 — the five Pk anchors (AIM-120D
    0.0228, AIM-9X 0.0085, R-27 0, R-73 0.0071 below the 0.1 floor; gun 0.00572 above the 1/600
    ceiling) **plus the kill ratio (1.91 < 2.0 — new in T4.2(c))**; passes the TTFK (437.2 s).
    SpitfirevBf109 fails 1 of 3 — the TTFK (51.1 s < 60 s); passes the gun (0.00113) and the ratio
    (1.16). F22vSu35 fails 5 of 7 — the five Pk anchors (AIM-120D 0.0296, AIM-9X 0.0135, R-77
    0.0078, R-73 0.0121 below floor; gun 0.00422 above ceiling); passes the ratio (3.18 ≥ 1.5) and
    the TTFK (481.2 s). The tier rule holds (no `pk` edits, no anchor edits — the ratio failure is a
    documented model gap).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor run ends
    221/145 (baseline 314/164) and fails **9 checks** — the Blue kill rate (2.21 < 2.512: the F-16's
    kills fall 314→221, 31 of them missile kills), the three missile Pk floors (AIM-120D 0/4, R-73
    0/28, AIM-9X 0/17), the gun Pk (0.00397 < 0.00457: with no missiles removing targets the gun
    keeps firing at a larger surviving population, 92 288 shots), and all four dead-weapon guards
    (4/5/17/28 shots, zero damaging hits); the Red kill rate (1.45), the ratio (1.52 ≥ 1.5), the
    direction, the TTFK (477 s), and the R-27 Pk stay in band. The F-22vSu-35 leg fails 10 (the Blue
    kill rate, the gun Pk, all four missile Pk floors, all four dead-weapon guards). The halved
    motor fails **2** checks in F16vMig29 (the R-73 Pk 0.0042 < 0.00565, the AIM-9X Pk 0.00276 <
    0.00676) and **3** in F22vSu35 (the R-77 0.00331, the R-73 0.00405, and the AIM-9X 0.00881 below
    their floors), the dead-weapon guard silent on both legs (the halved missiles still wound
    targets: 113/5/2/4 in F16vMig29, 115/14/5/24 in F22vSu35); the F-16's own AIM-120D Pk rises
    0.02277→0.02679 on the same 24 kills (the gate's shrunken envelope admits fewer launches, 896 vs
    1 054) — both Slow tests pass.
  - **Golden re-pinned:** `ModernBattleGolden` `920b…9512` → `7b92…ba013`.
  - **Files:** `FlightModel.cs` (ClMax/LiftLimit/SustainedLoadFactor/ParasiticDrag, the Step
    restructure, the class doc), `Aircraft/Aircraft.cs` (`TurnInputs` + the four turn properties,
    `CornerSpeed`), `Validation/ValidationBands.cs` (re-derived), `docs/architecture.md` (the
    turn-model paragraph), `docs/validation.md` (re-anchored tables + the mutation section
    re-measured), `docs/realism-roadmap.md` (T4.2(c) done).
  - **Tests:** `FlightModelTests` (3 new: the lift ceiling falls with altitude, the sustained load
    factor is altitude-dependent and floored at 1 g, the instantaneous bank is AoA-limited below
    corner speed), `BfmRegressionTests` (the 10 km knife-edge start → 8 km / 400 m/s — re-engages
    under both old and new physics; the sawDive gate 7000→5000), `OutcomeDistributionTests`
    (re-pinned: the F16 gains the kill-ratio anchor), `ValidationMatrixTests` (the true-baseline
    synthetic; the dead-weapon test flips to "does not trip"), `DeterminismTests` (the golden),
    `MutationCheckTests` (doc comments re-measured), `ProgramTests` (comment).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (1017); full suite green (1033).
  - **Next:** T4.2(d) — re-calibrate the WWII data + re-derive the bands from the physical model.

- [x] **T4.2(b) — Per-aircraft guns** (2026-12-07). The second unit of T4.2. Guns are no longer one
      hard-coded 1200 rpm / 0.02-damage bullet for every aircraft: each airframe declares its own
      gun, and the round's lethality comes from its kinetic energy.
  - **Model:** `AircraftModel` gains a five-field gun spec — `gunCaliber` (mm, the largest caliber
    in the installation: a descriptor), `roundsPerMinute` (all barrels combined), `muzzleVelocity`
    (m/s, of the representative round), `burstMass` (kg, of the representative round), `gunMounting`
    (new `GunMounting` enum: nose / wing). Derived: `GunRatePerSecond`, `EffectiveMuzzleVelocity`,
    `RoundDamage` (½·mass·v² scaled against the 7.7 mm reference round — a spec-less gun deals
    exactly the legacy 0.02), and `DispersionFactor` (from muzzle velocity; a wing mount scatters
    25% wider). All four fields zero = no spec = the generic gun (every derived value exactly the
    legacy constant — byte-identical behaviour for spec-less airframes). New `GunPhysics` static
    class holds the constants (generic 20 rounds/s, 1000 m/s, 0.02 damage, the 4038.7 J
    .303-equivalent reference round, base dispersion 0.15, wing factor 1.25).
    `WeaponsSystem.FireGuns` / `SpawnBullet` are spec-driven: rate, damage, and dispersion from the
    model.
  - **Loader:** all-or-nothing with plausibility ranges (a partial spec is rejected — the fields
    must agree or they silently reshape every gun fight); a mixed installation (cannon + machine
    guns) uses a single representative round — the largest caliber.
  - **Data:** 31 of 34 `data/aircraft/*.json` gain the five fields (the F-4C, J-20, and Fencer keep
    the generic gun). The WWII pair: Spitfire .50 Brownings (12.7 mm, 7200 rpm, 823 m/s, 0.0195 kg)
    vs Bf 109 G-6 (20 mm MK 108, 4400 rpm, 830 m/s, 0.076 kg) — the Bf 109's representative round
    does ~4× the Spitfire's damage per hit (6.48× vs 1.63× the reference energy) and ~2.4× its
    per-second energy, while the Spitfire still leads the total damage budget ~1.5× (2400 vs 410
    rounds).
  - **Measured (100 seeds, re-anchored):** the gun Pk rose ~7–9× in both BVR engagements
    (0.00068→0.00633 in F16vMig29, 0.00069→0.00488 in F22vSu35 — the modelled 20/30 mm rounds carry
    ~17–23× the old generic .303 round's energy), and the gun now does most of the killing (94% /
    89% of kills). F16vMig29 62/5 → **467/209** (ratio 12.4 → 2.23 — still over the ≥2× threshold;
    TTFK 607.7 → 419.8 s; 11 decisive ends for the first time — a wing wiped out by guns). F22vSu35
    125/7 → **440/141** (ratio 17.86 → 3.12 — still over ≥1.5×; TTFK 560.3 → 459.1 s; 5 decisive
    ends). SpitfirevBf109 181/106 → **356/388** (ratio 1.71 → **0.92 — flipped to a slight Bf 109
    edge**, inside the near-parity band [0.8, 2.0]: the Bf 109's per-pass energy (~2.4×) outweighs
    the Spitfire's 5.9× ammo count — the ratio is near-even for the *right* reasons,
    firepower/energy, not ammo; gun Pk 0.00122→0.0015, still inside the WWII rounds-per-kill anchor;
    TTFK 72.4 → 51.8 s).
  - **Anchors after the re-derivation (6 of 17 in range):** F16vMig29 fails its five Pk anchors (the
    four modern missiles below the 0.1 floor, and the gun 0.00633 above the 1/600 ceiling) but
    passes the ratio (2.23 ≥ 2.0) and the TTFK; SpitfirevBf109 passes the gun (0.0015, just under
    the 1/600 ceiling) and the ratio (0.92) but fails the TTFK (51.8 < 60 s); F22vSu35 fails its
    five Pk anchors and passes the ratio (3.12 ≥ 1.5) and the TTFK. The modern gun failures are
    documented model gaps — the anchor's "at most as lethal per round as the best published WWII
    figure" premise predates the per-aircraft gun spec (a 20 mm round is, historically, far more
    lethal per round than a 7.7 mm one); the tier rule holds (no `pk` edits, no anchor edits).
  - **Character change — the R-27 is a dead weapon on the new baseline:** its 828 shots never
    damaged a target (the gun kills first), so the dead-weapon guard now fires on the *unmutated*
    model; `ValidationBands` re-derived (±20%, character-preserving), the `OutcomeDistributionTests`
    canary pins the exact failing set (5 + 1 guard / 1 / 5 per engagement), and
    `ValidationMatrixTests`' synthetic aggregate is the true T4.2(b) baseline (TTFK 419.8; AIM-120D
    1180/23, R-27 828/0, R-73 1170/8, AIM-9X 972/7, gun 100716/638).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor run ends
    295/207 (baseline 467/209) and fails **10 checks** — the Blue kill rate (2.95 < 3.736), the
    ratio (1.43 < 2.0), the three missile Pk floors, the gun Pk (0.00488 < 0.00507), and all four
    dead-weapon guards (1/4/7/15 shots, zero damaging hits); the Red kill rate (2.07), the
    direction, the TTFK (436.6 s), and the R-27 Pk stay in band. The halved motor fails **2** checks
    in F16vMig29 (the AIM-120D Pk 0.02768 above ceiling, the R-73 Pk 0 below floor) and **3** in
    F22vSu35 (the R-77 Pk 0.00811, the R-73 Pk 0, and the AIM-9X Pk 0.00212 below their floors), the
    dead-weapon guard silent on both legs — both Slow tests pass.
  - **Golden re-pinned:** `ModernBattleGolden` `5796…80` → `920b…69512`.
  - **Files:** `AircraftModel.cs` (the five gun fields + derived props), `AircraftModelLoader.cs`
    (all-or-nothing + ranges + `ParseGunMounting`), `Weapons/GunPhysics.cs` +
    `Weapons/GunMounting.cs` (new), `Weapons/WeaponsSystem.cs` (spec-driven `FireGuns` /
    `SpawnBullet`), `data/aircraft/*.json` (31 files), `Validation/ValidationBands.cs` (re-derived),
    `Validation/ExternalAnchors.cs` (the WWII summary no longer claims "inside every anchor"),
    `docs/architecture.md` + `docs/adding-content.md` (the gun schema), `docs/validation.md`
    (re-anchored tables + the mutation section re-measured), `docs/realism-roadmap.md` (T4.2(b)
    done).
  - **Tests:** `AircraftDataTests` (the 31-row gun pin table + the loader rules + the firepower
    acceptance), `JsonLoadingTests` (8 tests / 17 cases), `WeaponsSystemTests` (3),
    `OutcomeDistributionTests` (re-pinned), `ValidationMatrixTests` (the true-baseline synthetic),
    `ExternalAnchorTests` (the WWII status), `DeterminismTests` (the golden), `MutationCheckTests`
    (doc comments re-measured).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (986 → 1014, +28 Core); full
    suite green.
  - **Next:** T4.2(c) — ClMax/AoA-limited instantaneous turn + altitude-dependent sustained turn.

- [x] **T4.2(a) — Propeller branch + wave drag** (2026-12-06). The first unit of T4.2,
      era-appropriate flight. `FlightModel` gains a propulsion branch: jets keep the constant-N
      thrust with the √(ρ/ρ₀) turbine falloff, while propeller aircraft (`propeller: true`) get the
      **constant-power branch** — T = throttle·damage·min(peak, P·η/v) from the new `propPower`
      (rated shaft power, kW; η = 0.85, `FlightModel.PropellerEfficiency`, the peak of a
      constant-speed metal prop). A supercharged piston engine holds its shaft power with altitude,
      so the prop branch has **no density falloff** (a turbine loses √(ρ/ρ₀) and the jet branch
      keeps it). `maxThrust` is reinterpreted for props as the **peak** (static) thrust, P·η/design
      speed — the cap on the 1/v curve. Drag carries a **wave-drag rise** past the airframe's new
      `criticalMach` (default 0.8; the shared `FlightModel.WaveDragFraction(mach, criticalMach)`
      shape — 0 at and below the critical Mach, a linear rise to +1.0·Cd0 at +0.3, decaying to a
      0.5·Cd0 plateau by +1.4 — which `MissileKinematics` delegates with 0.8, byte-identical to the
      old missile shape). The `MaxSpeed` **upper clamp is deleted** from `FlightModel.Step` (the
      lower floor `min(40, MaxSpeed)` stays): a full-throttle airframe now settles at its thrust =
      drag equilibrium, so a prop's and a jet's top speeds are physical, not plateaus. `maxSpeed`
      remains the published figure — the pilots' "fast" reference and the plausibility gate's
      anchor.
  - **Data:** all 34 `data/aircraft/*.json`. The 8 WWII props gain `propPower` (Spitfire 970 kW, Bf
    109 1040, P-51D 1270, F4U-4 1790, Yak-9 780, Fw 190 1270, Zero 840, Bf 110 2090) and their
    `maxThrust` becomes the derived peak (P·1000·0.85/maxSpeed:
    4500/4200/5500/6600/3400/5100/4800/9700 N), with `criticalMach` 0.68–0.74. The 26 jets gain
    `criticalMach` (modern 0.85; F-86F/MiG-15 0.72, F-5E 0.75, F-4C/F-104S/MiG-21/Su-15/MiG-23 0.8,
    Fencer 0.85). Two published-figure fixes the new physics exposed: the Zero (mass 2400→3000 kg,
    wing area 18→19.5 m²) and the Bf 110 (mass 5000→7400, wing area 38→52.3, cd0 0.028→0.015, k
    0.09→0.086, maxSpeed 210→183, stall 85→35 m/s — the published ~126 km/h).
  - **Loader:** a propeller without `propPower` is rejected (the constant-power branch would be zero
    thrust — an airframe that can never fly), and a `criticalMach` outside [0.3, 1.2] is rejected
    (the wave-drag rise would sit in nonsense territory); a `propPower` on a jet and a prop whose
    `maxThrust` disagrees with P·η/design speed by more than 25% warn (the cap and the power figure
    must agree or they silently reshape the whole speed envelope).
  - **Gate:** the plausibility gate's `Ref` gains a power-to-weight figure; props are compared on
    P/W (W/kg) against the published shaft-power ratings (P-51D 245, Spitfire 226, F4U-4 315, Yak-9
    212, Bf 109 257, Fw 190 243, Zero 272, Bf 110 283 W/kg) with the same ±20% band; jets keep
    thrust-to-weight. The Bf 110's and the Zero's reference top speed / wing loading move with the
    data fixes.
  - **Measured (100 seeds, re-anchored):** F16vMig29 13/1 → **62/5** (ratio 12.4; TTFK 606.1 → 607.7
    s — the gate's NEZ-bound opening is unchanged): the MiG-29 now flies its thrust = drag
    equilibrium (wave drag past its 0.8 critical Mach, no clamp), which is *slower* than the old
    clamped plateau — a slower defender is easier to intercept and easier to gun, so the F-16's
    kills rose 13→62 (the gun did 3→61 of them) and the gun Pk rose 0.00007→0.00068; the F-16's
    AIM-120D Pk moved the other way, 0.01108→0.00691 (the F-16 itself flies its slower wave-drag
    equilibrium, which changes its launch geometry). F22vSu35 31/6 → **125/7** (ratio 5.17 → 17.86;
    TTFK 477.3 → 560.3 s — the slower Su-35 takes longer to close into a killable state): the same
    slower-defender effect (the gun did 3→70 of the kills; AIM-120D Pk 0.02328→0.03311, AIM-9X
    0.00996→0.01625). SpitfirevBf109 170/92 → **181/106** (ratio 1.85 → 1.71 — toward the historical
    near-parity; gun Pk 0.00094→0.00122; TTFK 117.8 → 72.4 s — the props now close at their physical
    speeds). The external-anchor failing set is unchanged in shape (all eight modern-missile Pk
    anchors still fail against the published 0.3–0.8; guns, ratios, and TTFKs still pass) — the
    known gap to T4.3 is the same gap, only the baselines around it moved. The `ValidationBands`
    guard bands were re-derived on the new baseline (the same ±20% rule, character-preserving), and
    the ModernBattle golden re-pinned (`9bc3…57a` → `5796…80`).
  - **Mutation check re-measured (100 seeds, the re-derived bands):** the zero-motor run ends 70/8
    (baseline 62/5) and fails **7 checks** — the Red kill rate (0.08 > 0.06), the AIM-120D Pk (0 <
    0.00553 floor; the dead missile earned only 12 shots through the collapsed gate envelope), and
    all four dead-weapon guards (R-27 4, AIM-120D 12, R-73 15, AIM-9X 15 shots, zero damaging hits);
    the Blue kill rate (0.7), ratio, TTFK (547.9 s), and gun Pk (0.00075) stay in band. The halved
    motor fails **4** checks in F16vMig29 (AIM-120D 0.01183, AIM-9X 0.01294, R-73 0.00245 Pk above
    their ceilings; gun Pk 0.00046 below its floor) and **5** in F22vSu35 (Blue kill rate 0.81 <
    1.0, AIM-120D 0.04092, R-73 0.00233 above ceiling, gun Pk 0.00037 below floor) — the detectors
    track the re-derivation, and both Slow tests pass.
  - **Files:** `FlightModel.cs` (the prop branch, `PropellerEfficiency`, `SpeedOfSound` moved here,
    `WaveDragFraction(mach, criticalMach)`, the wave-drag term in `Drag`, the clamp deletion),
    `Aircraft.cs` (`EffectiveThrust` branches on `Propeller`; new `PropThrust`), `AircraftModel.cs`
    (`PropPower`, `CriticalMach`), `AircraftModelLoader.cs` (validation + mapping),
    `MissileKinematics.cs` (the two delegates), `data/aircraft/*.json` (34 files),
    `Validation/ValidationBands.cs` (re-derived), `OutcomeDistributionTests` (re-pinned).
  - **Tests:** `FlightModelTests` (the prop thrust curve — capped below design speed, 1/v above;
    power holds with altitude while the jet's thrust falls; throttle/damage scaling; the sea-level
    equilibrium settles below the published max so the clamp is inert, and the rated-altitude
    equilibrium reaches it; the jet's afterburner equilibrium sits below its max; the wave-drag
    shape and critical-Mach anchoring), `AircraftDataTests` (the loader reject/warn rules; the P/W
    gate branch), `JsonLoadingTests` (the stall range widened [50, 200]→[30, 200] for the Bf 110's
    published ~35 m/s), `TestData` (the Spitfire fixture).
  - **Docs:** `docs/architecture.md` (the propulsion paragraph), `docs/adding-content.md` (the
    schema: `propPower`/`criticalMach`, the reinterpreted `maxThrust`, the loader checks, the gate),
    `docs/validation.md` (the re-derived bands + the mutation section re-measured),
    `docs/realism-roadmap.md` (T4.2(a) done).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (973 → 986, +13 Core); full suite
    green.
  - **Next:** T4.2(b) — per-aircraft guns.

- [x] **T4.1(e) — External anchors** (2026-12-06). The sixth and final sub-part of T4.1, and the
      last piece of "the harness as a validator": the validation harness now has two references with
      distinct roles — the **external anchors** (published/historical ranges, the *primary*
      reference: a measured value outside one is a model gap to close, the Tier 4 exit criterion)
      and the **regression guard bands** (measured-baseline headroom, the *secondary* reference: a
      value outside one is a regression against the current baseline). The sim's behaviour is
      unchanged (anchor/report-only): the baselines, the ModernBattle golden, and the canaries are
      untouched.
  - **The anchors** (`src/AirCombat.Core/Validation/ExternalAnchors.cs`, new):
    `ExternalAnchorCatalog` — one `ExternalAnchors` per canonical engagement, each with per-weapon
    Pk anchors, a historical exchange-ratio anchor, and an expected time-to-first-kill anchor. All
    four modern missiles are anchored at [0.1, 0.8]: the AMRAAM combat record runs ~0.6 (10 BVR
    kills from 17 shots; later production lots estimated above 0.7), the ETH *Trends in Air-to-Air
    Combat* report models the modern IR (the AIM-9L) at ~0.5, and the FAS Military Analysis Network
    estimates the Russian missiles at 30–48% against an unengaged fighter; the 0.1 floor is a
    contested-engagement discount (jamming, evasion, unfavorable aspect mix) that doubles as the
    T4.1 acceptance target, and the ceiling is the published high end. The modern gun is anchored at
    [0, 1/600] — *at most* as lethal per round as the best published WWII figure (the 7.7mm's ~608
    rounds/kill, Japanese Army data; the US survey of the same gun gives 800), no floor (a fallback
    weapon; the dead-weapon guard covers the zero-damage side). The WWII dogfight's gun is anchored
    at the documented rounds-per-kill spread [1/4500, 1/600] (7.7mm ~608 best case to 30 cal
    ~4,500). Exchange ratios: F16vMig29 ≥ 2.0, no ceiling (F-16: 73–81 confirmed kills for 1–2
    losses; MiG-29: 0 for 15 — migflug; Kosovo 1999: nine MiG-29s killed, none returned — AF
    Historical Studies), F22vSu35 ≥ 1.5 (no published combat data — the F-22 has no air-to-air
    combat history; the anchor derives from the documented RCS physics, 0.01 vs 0.9 m² ⇒ ~3.1×
    detection range, and the design intent), SpitfirevBf109 [0.8, 2.0] (Battle of Britain claimed
    ~1.8:1; postwar analysis near-parity ~1:1–1.2:1). TTFK: BVR [400, 1200] s (convergence-bound —
    the sides start ~280 km apart and close at ~600 m/s combined, so the first kill cannot come
    before ~7 minutes; a BVR engagement resolves within ~20 minutes), dogfight [60, 300] s (1–5
    minutes).
  - **The check** (`ValidationMatrix.CheckAnchors` / `AllPassAnchors`): one check per anchored
    quantity — each anchored weapon's Pk (a weapon that never fired fails a positive-floor anchor
    and passes a 0-floor one), the historical ratio, the expected TTFK. `--validate` prints both
    groups per engagement (anchors first, each with its source) plus a summary line (`External
    anchors: N/M checks in range`); the exit code is **guard-only** (0 iff every engagement is
    inside the guard bands) — the anchors are informational until the Tier 4 exit.
  - **The measured status (100 seeds):** F16vMig29 fails 4 of 7 anchors — all four modern missiles
    (AIM-120D 0.011, AIM-9X 0.0024, R-27 0, R-73 0.0015: below the 0.1 floor); the gun (0.00007 ≤
    1/600), the ratio (13 ≥ 2.0), and the TTFK (606 s) pass. F22vSu35 fails 4 of 7 (AIM-120D 0.023,
    AIM-9X 0.010, R-77 0.0049, R-73 0.0013); the gun, the ratio (5.17 ≥ 1.5), and the TTFK (477 s)
    pass. SpitfirevBf109 fails **none** — the one engagement inside every published reference (gun
    0.00094 in [1/4500, 1/600], ratio 1.85 in [0.8, 2.0], TTFK 117.8 s in [60, 300]). The failing
    set is the **known gap**: the model's per-shot Pk (0.0013–0.023) sits an order of magnitude or
    more below the published single-shot Pk (0.3–0.8), and the R-27 has zero kills. This is an
    honest signal, not a defect of the harness: the Slow canary (`OutcomeDistributionTests`) asserts
    the guard passes and pins this exact failing set, so the moment T4.3 (missile guidance and
    engagement depth) closes the gap the pin fails on purpose and the docs get updated.
  - **The ±20% headroom narrowing** (`ValidationBands`): the pre-e bands carried ~2–3× headroom each
    way, and the 50% missile-motor cut (the T4.1f sensitivity reference) was absorbed by it — every
    check in band. The narrowed rule is uniform and character-preserving: a 1.2× ceiling on every
    band, and a 0.8× floor where the band already had one; 0-floor bands keep their floor (the
    zero-damage side of a missile is the dead-weapon guard's duty, and a more lopsided win for the
    banded side is not a regression), and the 0-baseline R-27 keeps its fixed ceiling. New bands —
    F16vMig29: BlueKillRate [0.104, 0.156], RedKillRate [0, 0.012], TTFK [485, 727], AIM-120D
    [0.0088, 0.0133], R-27 [0, 0.02] (unchanged), R-73 [0, 0.0018], AIM-9X [0, 0.0028], gun
    [0.000056, 0.000084]; SpitfirevBf109: [1.36, 2.04] / [0.73, 1.10], TTFK [94, 141], gun [0.00075,
    0.00113]; F22vSu35: [0.248, 0.372] / [0, 0.072], TTFK [382, 573], AIM-120D [0.0186, 0.0279],
    R-77 [0, 0.0059], R-73 [0, 0.0016], AIM-9X [0, 0.012], gun [0.000048, 0.000072]. Measured over
    the 100-seed baseline: the unmutated model stays in band, and the halved motor now fails
    **four** checks in F16vMig29 (the Blue kill rate 0.2 > 0.156, the AIM-120D Pk 0.014 > 0.0133,
    the AIM-9X Pk 0.00296 > 0.0028, and the gun Pk 0.00019 > 0.000084) and **three** in F22vSu35
    (the AIM-120D 0.0314 > 0.0279, the R-73 0.00413 > 0.0016, and the gun Pk 0.00009 > 0.000072),
    while the dead-weapon guard stays silent in both (the halved missiles still wound targets); the
    zero-motor run fails seven (both kill rates, the AIM-120D, the AIM-9X, the gun Pk, and both
    dead-weapon guards).
  - **Files:** `src/AirCombat.Core/Validation/ExternalAnchors.cs` (new: `Anchor`, `ExternalAnchors`,
    `ExternalAnchorCatalog`), `Validation/ValidationMatrix.cs` (`CheckAnchors` / `AllPassAnchors`),
    `Validation/ValidationBands.cs` (relabelled the secondary guard + the ±20% narrowing),
    `src/AirCombat.Terminal/Program.cs` (the two-group report + the anchor summary line + the
    guard-only exit code).
  - **Tests:** `ExternalAnchorTests.cs` (new, 7: catalog coverage, well-formedness, synthetic
    `CheckAnchors` behaviour — Pk in/out/never-fired, ratio, TTFK — and the WWII baseline inside the
    anchors), `OutcomeDistributionTests` (reworked: the canary now asserts the guard passes and pins
    the exact failing-anchor set per engagement), `MutationCheckTests` (new
    `Halved_Missile_Motor_Fails_The_Matrix` Slow test — the halved motor must fail at least one Pk
    or kill-rate band; a shared `CloneWith` helper backs `ZeroThrust` / `HalveThrust`; the doc
    comment updated from "absorbed" to "detected"), `ValidationMatrixTests` (the synthetic fixture
    re-anchored to the measured 100-seed baseline; `The_D2_Baseline_Is_In_Band` →
    `The_Measured_Baseline_Is_In_Band`; `A_Flipped_Matchup` and `A_One_Sided_Win` reworked for the
    narrowed bands), `ProgramTests` (comment).
  - **Docs:** `docs/validation.md` (a new "External anchors" section — the primary/secondary
    distinction, the anchor table + sources, the measured status, the Tier-4-exit relation; "The
    bands" relabelled the secondary guard with the new table + the ±20% rule; "Running the matrix" —
    two groups, guard-only exit, the anchor summary; the mutation section — the halved motor no
    longer absorbed); `docs/realism-roadmap.md` (T4.1 marked done; the (e) entry; the (f) handoff
    updated; the Tier-4-exit status note; the sequencing table); `AGENTS.md` (the slow-set note: two
    degraded catalogs).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (973, +7 Core); full suite green
    (989, incl. the new halved-motor Slow test — the guard and the canaries are untouched: the
    anchors and the narrowing add no behaviour).
  - **Next:** T4.2 — era-appropriate flight and guns.

- [x] **T4.1(c) — Gate/flyout agreement diagnostic** (2026-12-06). The fifth sub-part of T4.1, and
      the only one that changes no behaviour: it makes the gate's prediction *measurable* against
      the live flyout, which is what the calibration (T4.3) needs to drive on. Each shot's `Shot`
      record now carries `GatePredictedHit` — true when the shot was launched through the no-escape
      fire gate (`TryLaunchMissile`, whose two-body `NoEscapeRange` predicted the missile would
      reach the target), false for the force-launched canary path (`LaunchMissile`), and false for
      SAMs (their gate is the simple launch envelope, not the no-escape model), ARMs, and gun
      rounds. `WeaponOutcome` gains `GatePredicted` / `GateReached` (reached = the shot closed to
      the proximity fuze gate: `Hit` / `Kill` / `Miss` — a `Miss` is a reached shot whose terminal
      Pk roll failed; the gate predicts an intercept, not a Pk) plus computed `GateExpiredShort` and
      `GateDisagreement` (null when the weapon made no gate prediction), and `--validate` prints one
      line per weapon that predicted: `Gate <name>: N predicted, M reached, K expired short (X%
      disagreement)`.
  - **Measured (100 seeds, the post-T4.1(b) model):** the disagreement is large — the gate is an
    *upper bound* on reachability, not a calibrated predictor. F16vMig29: AIM-120D 812 predicted /
    205 reached (74.8%), AIM-9X 423 / 64 (84.9%), R-27 578 / 3 (**99.5%**), R-73 661 / 80 (87.9%).
    F22vSu35: AIM-120D 902 / 340 (62.3%), AIM-9X 803 / 210 (73.9%), R-73 764 / 70 (90.8%), R-77 819
    / 308 (62.4%).
  - **Attribution (the raw outcome breakdown):** two factors, in that order. **Energy dominates**
    (~75–100% of the expired-short shots in every case): the gate integrates the *same* `StepSpeed`
    energy model the live missile flies, but steers it on the target's *true* state — a perfect
    estimator; the live missile steers on the noisy seeker / midcourse picture, and the wasted
    corrections bleed the margin, so a flight the gate predicts as "just enough" burns out short
    (`OutOfEnergy`). **Decoys are secondary** (the gate models no countermeasures): a decoyed shot
    coasts off and burns out. Older seekers lock onto the decoy permanently — 16% of the R-27's and
    52% of the R-73's F16vMig29 expired-short shots, 39% for the R-73 in F22vSu35 — while the modern
    seekers (AIM-120D, AIM-9X, R-77) re-acquire once the decoy burns out, so their disagreement is
    pure energy. Decoyed shots count as expired-short in the headline figure (they *did* expire
    short); the `Decoyed` flag on the raw `Shot` records lets an analyst split them out.
  - **Diagnostic only — nothing re-anchored.** No band, no behaviour change: the baselines are
    byte-identical (F16vMig29 13/1, F22vSu35 31/6, SpitfirevBf109 170/92), the ModernBattle golden
    is untouched (the fingerprint hashes event types + durable entities + result; shot and missile
    records are excluded), and `ValidationMatrix.Check` / `ValidationBands` are unchanged. The
    diagnostic is a report, not a check — it exits 0/1 on the bands, exactly as before.
  - **Files:** `Shot.cs` (the flag), `Weapons/Missile.cs` (the launch→resolution carrier),
    `Weapons/WeaponsSystem.cs` (`BuildAndLaunch` wiring; `TryLaunchMissile` passes true,
    `LaunchMissile` false; both `RecordShot` sites), `Validation/EngagementOutcome.cs` (the tallies
    + computed props), `Validation/ValidationMatrix.cs` (seed aggregation), `Terminal/Program.cs`
    (the report line + the `GateAgreementLine` seam).
  - **Tests (6 new):** `ShotRecordTests` (every missile shot in a normal battle is gate-flagged and
    every gun round is not, with the outcome's tallies agreeing with the records; a force-launched
    tail-chase AIM-9X — the canary geometry, empty-loadout launcher — is *not* gate-predicted),
    `ValidationMatrixTests` (the computed props: 80/76 → 4 expired, 5% disagreement; zero
    predictions → null; the seed aggregation carries the gate tallies), `ProgramTests` (the seam:
    exact line format, fractional percents, null for a no-prediction weapon).
  - **Docs:** `docs/validation.md` (a new "Gate/flyout agreement" section: the definitions, the
    measured table, the attribution, and what it drives); `docs/realism-roadmap.md` marks T4.1(c)
    done; the "Running the matrix" report description lists the new line.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (966); full suite green (981,
    incl. the Slow set — the golden and the canaries are untouched: the diagnostic adds no
    behaviour).
  - **Next:** T4.1(e) — the external anchors.

- [x] **T4.1(b) — Beam/notch-aware no-escape gate + SARH illumination** (2026-12-05). The fourth
      sub-part of T4.1. The fire gate now integrates a full two-body intercept instead of a radial
      flee term, and the semi-active missile's illumination dependency is modeled. **The gate:**
      `MissileKinematics.NoEscapeRange(type, launchPos, launchVel, targetPos, targetVel,
      reactionTime, weather)` flies the defender through the T1.4 evade reflex (straight), then the
      live `DoEvade` profile — a break to the beam with a shallow dive when it can out-turn the
      missile, or (the F-pole check) a turn **cold directly away from the missile** (the live
      fallback), a full-rate dive and the afterburner. The missile flies the *same* `Steer` +
      `StepSpeed` model it will fly live, from the live missile's initial state (`BuildAndLaunch`),
      with the live swept proximity fuze and a terrain kill. The estimate is memoized per (type,
      geometry class) on the canonical inputs (a level engagement on a flat line of sight, a 1 km
      reference range), so the cache is a pure function of the key and determinism never depends on
      which caller computed a class first. The search is an 8-point scan + 3 bisections; the step is
      0.25 s (0.5 s while coasting >1 km out), with an early exit when a slower missile can no
      longer close.
  - **The escape-direction fix.** The first draft flew the no-out-turn branch straight on the
    target's current heading. For a head-on target that flew *into* the missile and produced 76–86
    km no-escape ranges — the gate blessed shots the fly-out could never make. The defender now
    turns cold directly away (`away = HeadingOf(a.Pos − threatPos)`), matching the live `DoEvade`
    fallback; measured NEZ at 300 m/s: AIM-120D 23.5 km head-on / 22.3 crossing / 21.1 tail, against
    76.7 km stationary (the legacy stationary semantics are unchanged). A `Track.Reset`
    sensor-handover change was tried and reverted: it created zero-velocity windows the gate read as
    a stationary target; zero velocity now occurs only on a track's first fix (one 0.1 s tick), a
    small bounded residual.
  - **The SARH illumination gate.** The corrected gate exposed a second asymmetry: the R-27 is
    semi-active, but the sim only checked that the launcher still had a *contact* (which includes
    the data link), so a MiG-29 that cranked or turned cold to defend kept guiding a missile it was
    no longer illuminating — erasing the AIM-120D's fire-and-forget advantage.
    `WeaponsSystem.MidcourseContact` now requires a semi-active (`Fox 2`) shot's launcher to keep
    its radar on and the target inside a ±60° gimbal (read from the launcher's own `OwnContacts`);
    an active (`Fox 3`) shot keeps the data-linked `Contacts`. The R-27 motor data was corrected
    from 60/15 kN to 100/25 kN (325 kN·s, ~1120 m/s Δv) so it reaches its declared 1400 m/s — a data
    fix, no `pk` edit.
  - **Measured attribution (100 seeds, F16vMig29, no `pk` edit):** pre-T4.1(b) radial gate + stock
    R-27 motor → 15/6 (2.50, AIM-120D Pk 0.0126, R-27 0.0035); two-body gate + stock R-27 → 15/11
    (1.36, 0.0096, 0.0130); two-body gate + corrected R-27 → 12/17 (0.71, 0.0072, 0.0201); two-body
    gate + corrected R-27 + SARH illumination (radar return) → 13/1 (13.0, AIM-120D Pk 0.01108, R-27
    Pk 0). The other two baselines were re-measured with the same model: SpitfirevBf109 is unchanged
    (170/92, 1.85 — guns only), and F22vSu35 moved to 31/6 (5.17, was 2.17) — the honest NEZ retires
    the Su-35's long shots more than the stealthy F-22's, and the SARH R-77 pays the radar-return
    cost, so the gun Pk band was re-anchored (0.00023→0.00006). The first three rows show the old
    edge was sustained by *both* the permissive gate and the underpowered R-27; the last is the
    physical restoration (fire-and-forget + a live radar return), not a knob. The gate is not the
    shot-count lever: 82% of shots are already inside any no-escape range, and short-range arrival
    is only ~23–25% — the residual is terminal guidance against a defending target, deferred to
    units (c)/(e) and T4.3.
  - **Review pass (post-baseline).** The diff was audited and three real issues fixed: the memo's
    type hash omitted `Proximity` (two otherwise-identical types shared a cache entry — now folded
    in, with a regression test); the coasting early-exit used a raw dot product that truncated
    legitimate intercepts on a crossing target (now it breaks only when the target's radial recede
    speed reaches the missile's whole speed); and the SARH gimbal accepted a passive
    (visual/IR/IRST) track as illumination (now it requires a *radar*-sourced own-contact — a
    jammed/notched radar goes blind). The key also carries an explicit `IsStationary` flag so a
    sub-100 m/s target canonicalises to 50 m/s, not a sitting duck. These tightened the R-27 (Red
    kills 5→1 in F16vMig29, 13→6 in F22vSu35) and re-widened the F-16 edge to 13; the baselines
    above are the post-review numbers.
  - **Mutation check re-measured.** Under the honest gate a zero-motor missile still *launches*
    point-blank (on the launcher's inherited speed) and can score, so the F-16vMiG-29 mutated run
    ends 17/2 and fails 4 checks (the AIM-120D Pk band, the AIM-9X Pk band, and the dead-weapon
    guards for the R-27 and R-73) rather than 8. The aggregate kill-rate bands stay in band, so the
    test's assertion was reworked from "the blue kill-rate must fail" to "the matrix fails and the
    dead-weapon guard trips" — the guard is the unambiguous detector.
  - **Dead-weapon guard.** The guard now counts **damaging hits** (`Kill` or `Hit`), not only kills:
    one hit deals 0.5–0.9 of a target's 1.0 integrity, so a weapon that wounds repeatedly but never
    lands the finishing blow is live, not dead. `AIM-9X`'s zero-kill 100-seed sample was
    kill-attribution, not a dead missile.
  - **Files:** `Weapons/MissileKinematics.cs` (the two-body gate, `SearchNoEscape`, `Intercept`,
    `CanonicalInputs`, memo), `Weapons/WeaponsSystem.cs` (the gate path's launch-velocity
    unification, the SARH gimbal in `MidcourseContact`), `AI/Pilot.cs` (`InEnvelope` on the same
    model), `Validation/EngagementOutcome.cs` + `Validation/ValidationMatrix.cs` (`DamagingHits`),
    `data/missiles/r27.json` (the motor), `Shot.cs` (unchanged semantics; the TEMP launch-range
    diagnostic was removed).
  - **Tests:** `MissileKinematicsTests` (the two-body model: tail-chase/crossing/stationary, the
    head-on cold-escape pin, reflex monotonicity, determinism, mutation sensitivity),
    `WeaponsSystemTests` (the SARH illumination tests, incl. the new cold-launcher gimbal test),
    `WeaponCanaryTests` (re-pinned to seed 1004; both shots still hit), `ValidationMatrixTests` (the
    damaging-hit guard), `ShotRecordTests` (the d2 victim-tally fix), `BfmRegressionTests` (the
    scissors re-geometry), `ScaleBenchmarkTests` (the 8 ms/tick note).
  - **Docs:** `docs/validation.md` (the gate/SARH/R-27 sections and the measured attribution table;
    the re-anchored baselines), `docs/architecture.md` (the launch-envelope and seeker sections),
    `docs/realism-roadmap.md` marks T4.1(b) done.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (958); _TBD full suite_.
  - **Next:** T4.1(c) — the gate/flyout agreement diagnostic.

- [x] **T4.1(f) — Mutation check** (2026-12-04). The third sub-part of T4.1. Proof that the
      validation harness can detect a real regression, not just a changed number.
      `MutationCheckTests` (Core, Slow) degrades the model deliberately — a **missile with no
      motor**: `BoostThrust` + `SustainThrust` zeroed on every catalog missile, via a mutated copy
      of the catalog passed to `ValidationMatrix.Run` (the same seam `--validate` uses; no
      production code, no JSON, no `pk` edit) — runs the F-16vMiG-29 engagement over the documented
      100-seed baseline against it, and asserts the matrix FAILS (the blue kill-rate band, the
      AIM-120D Pk band, the gun Pk band, and all four dead-weapon guards).
  - **The measurement found the roadmap's example mutation too weak.** A *halved* motor is absorbed
    by the current band headroom: over the same 100-seed baseline, halving every missile's thrust
    leaves **every check in band** (F16vMiG-29 kills 21→20, ratio 2.5→4.0, Pk shifts within the
    ~2–3× headroom, no weapon at zero kills). The bands are deliberately wide to absorb legitimate
    evolution, so a 50% cut reads as evolution, not regression — the test therefore uses a zero
    motor (a catastrophic, unambiguous regression), and the halved-motor numbers are documented in
    `docs/validation.md` as the baseline for unit (e)'s external-anchor headroom work.
  - **What the zero motor does (100 seeds):** the F-16vMiG-29 engagement ends 1-0 (baseline 15-6;
    the single kill is a gun round) and fails 8 checks. The missiles still launch (the gate's
    no-escape integration accepts — the decayed missile can still close on a slow target within a
    few km) but can no longer complete an intercept: 686 + 552 + 719 + 641 shots, zero kills. The
    missile-less battles merge longer (82k gun rounds vs 43k baseline) and dilute per-round
    lethality below the gun Pk floor. The guns-only WWII dogfight is byte-identical under the
    mutation and stays in band — the harness flags exactly what the regression touched, and nothing
    else. _(Superseded by T4.1(b): the honest two-body gate and the reworked assertion changed the
    measured outcome to 17/2, 4 failing checks — see the T4.1(b) entry; the numbers above are the
    unit-f measurement against the pre-b model.)_
  - **Design points:** the run is 100 seeds because at fewer seeds the *unmutated* matrix can fail
    on sampling noise (a low-kill weapon dropping to zero kills trips the dead-weapon guard), so
    "the matrix fails" would not discriminate; at 100 seeds the unmutated matrix passes every check
    (the `OutcomeDistributionTests` canary), so a failure of the mutated run is attributable to the
    mutation. The test runs only the most heavily banded engagement (the dead-motor battles run
    full-strength for the whole 10k-tick cap, ~27 min) to bound the Slow-suite cost.
  - **Files:** `tests/AirCombat.Core.Tests/MutationCheckTests.cs` (new). No production code changed.
  - **Docs:** `docs/validation.md` (a new "Mutation check" section: the mutation, the measured
    results, the halved-motor sensitivity finding, the design points); `docs/realism-roadmap.md`
    marks T4.1(f) done; `AGENTS.md`'s slow-set note lists the mutation check (~27 min).
  - **Verification:** `dotnet build` 0 warnings; quick suite green; the mutated 100-seed measurement
    (the test's input) ran ~27 min on the dev machine.
  - **Next:** T4.1(b) — the beam/notch-aware no-escape gate.

- [x] **T4.1(d) — Dead-weapon guard + scripted must-hit canaries** (2026-12-04). The second sub-part
      of T4.1. Both halves of the tier acceptance "a weapon that cannot kill fails a test".
      **Aggregate side:** `ValidationBands` now bands every weapon that fires in the baseline — the
      old "skip weapons with fewer than 3 kills" rule is retired (the F-16's AIM-9X, 1 kill in 1072
      shots in F16vMig29, gets its 0-floor band) — and `ValidationMatrix.Check` gains a dead-weapon
      guard: a catalog weapon (a missile) that fired but never killed fails the check, banded or not
      (the zero-kill side of a 0-floor band, which the Pk band alone cannot see — a new weapon added
      to a roster is caught, not skipped). `"gun"` is exempt: it is a fallback weapon, not a catalog
      entry, and a gun that fires without killing is a balance issue its Pk band catches (0 is below
      the floor), not a dead weapon. **Positive side:** `WeaponCanaryTests` (Core, quick) pins the
      two acceptance shots as fixed-seed 1v1 battles (seed 1000, the matrix's base seed): a
      tail-chase AIM-9X at 4 km and a head-on AIM-120D at 40 km, each against a non-maneuvering
      target (pinned to its straight line every tick, zero flares/chaff so the seeker is never
      decoyed) and a launcher with an empty loadout (its pilot cannot fire; the canary shot is the
      only one it makes). The shot is force-launched at t=0 via a new `WeaponsSystem.LaunchMissile`
      — the gate's own post-check construction (the L2 inherited speed, the loft decision) minus the
      gate and the loadout spend, so the canary's shot stays in lockstep with real launch
      construction. The assertion is a **hit** (`ShotOutcome.Kill` or `Hit` — one hit deals 0.5–0.9
      integrity damage, so a single shot against a full-integrity target wounds rather than
      destroys) inside the proximity fuse gate, and not decoyed. Both canaries currently end `Hit`
      at seed 1000 (closest approach ≈ 9 m and ≈ 7 m).
  - **Files:** `WeaponsSystem.cs` (`LaunchMissile` — the no-gate forced launch, keeping the 100 m
    physical floor; `TryLaunchMissile` refactored to share the post-gate construction
    `BuildAndLaunch`, which does no checks, so a gate-accepted shot always launches exactly as
    before — the gate passes its sensor-estimated-range loft decision, the no-gate path uses the
    true range), `Validation/ValidationMatrix.cs` (the dead-weapon guard in `Check`),
    `Validation/ValidationBands.cs` (the AIM-9X band for F16vMig29 + the banding-convention note).
  - **Tests (8 new; Core 730 → 736):** `WeaponCanaryTests` (the two canaries);
    `ValidationMatrixTests` (a dead banded weapon fails even when its band allows zero; a dead
    unbanded missile fails the guard; a gun that fires without killing does not trip the guard — its
    Pk band catches it instead; the baseline aggregate has no dead weapons). The synthetic
    `Aggregate` helper gains the AIM-9X (now banded, so its absence would fail the never-fired
    check).
  - **Measured:** in the current 100-seed baseline every catalog weapon kills at least once
    (F16vMig29: AIM-120D 11, R-27 3, R-73 3, AIM-9X 1; F22vSu35: 31, R-77 6, R-73 13, AIM-9X 3;
    Spitfire: gun 262), so the guard is silent today — it fires on a regression, not on the
    baseline.
  - **Docs:** `docs/validation.md` (the banding convention + dead-weapon guard in "The bands"; a new
    "Scripted must-hit canaries" section); `docs/realism-roadmap.md` marks T4.1(d) done.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (955, +8 Core); full suite green.
  - **Next:** T4.1(f) — the mutation check.

- [x] **T4.1(a) — Flyout fidelity** (2026-12-03). The first sub-part of T4.1. The missile's flight
      is now physically faithful end to end, so the launch gate and the flyout integrate the *same*
      model from the *same* initial state. `MissileKinematics` burns propellant mass through the
      flight (so `Drag`/`AeroG` use the current mass, not the launch mass) and integrates
      range/no-escape in steps that read `FlightModel.AirDensity(z)` at the current altitude instead
      of holding the launch altitude; the speed cap is `max(Type.Speed, LaunchSpeed)`. Bundled into
      the unit: the **L2 launch model** (an energy-model missile inherits the launcher's airspeed
      and boosts to its design max; a legacy constant-speed missile flies at its design max — the
      gate and the flight both start from that `LaunchSpeed`), the **real wave-drag shape**
      (`WaveDragFraction`: 0 below Mach 0.8, a 1.0×cd₀ peak at Mach 1.1, decaying to a 0.5 plateau
      by Mach 2.5), the **0.25·max-range loft threshold** (a real BVR missile lofts well inside max
      range), and the **Steer S2** guidance (closing-speed time-to-go floored at 0.5·speed,
      acceleration lead damped to a 5 s time constant).
  - **Files:** `MissileKinematics.cs` (mass burn, altitude integration, wave-drag shape — now
    `internal` for direct testing), `Missile.cs` (the `LaunchSpeed` field + L2 semantics),
    `WeaponsSystem.cs` (model-aware launch, gate/flight unification, loft, Steer S2), `Pilot.cs`
    (the `AeroG` age call-site). The probe's temporary debug scaffolding
    (`KalmanTrack._debug`/`MinEigenvalue`, the `[MS]`/`[ST]` logs) is removed.
  - **Tests (7 new in `MissileKinematicsTests`; 2 re-tuned in `WeaponsSystemTests`; 2 canaries
    re-pinned):** the new tests pin drag falling with altitude, induced-drag scaling with mass, the
    wave-drag shape (zero below 0.8 / peak at 1.1 / plateau above 2.5 / peak > plateau), and
    available-g scaling with mass. The two T1.2 launch-model tests are re-tuned for the new physics
    (the agile-missile CA threshold 100→200 m — the missile now starts at the launcher's 300 m/s and
    boosts, not at design + launcher airspeed; the legacy hard-turn floor 100→20 m — a
    constant-speed missile now flies its design max, raising the 15 g missile's turn rate). Two
    canaries are re-pinned for the intended behaviour change: the cross-platform determinism golden
    (`DeterminismTests.ModernBattle_Hashes_To_The_Golden` — the 500 s ModernBattle fingerprint
    moved, confirmed intended + deterministic) and the `ValidationMatrixTests` synthetic aggregate
    (its per-weapon tallies now include R-73, matching the re-anchored F16vMig29 bands, so a banded
    weapon is never "missing").
  - **Measured (100 seeds, re-anchored):** the flyout fidelity made the **IR missiles kill for the
    first time** (AIM-9X 0→1 and R-73 0→3 in F16vMig29; R-73 0→13 and AIM-9X 0→3 in F22vSu35) and
    raised the **AIM-120D Pk** (F16vMig29 0.010→0.0126, F22vSu35 0.025→0.0335). Because *both*
    sides' missiles improved, the kill-ratio **edges shrank** (F16vMig29 3.67→2.50, F22vSu35
    12.25→2.17) even as absolute lethality rose — the defenders now fight back with missiles that
    actually reach their targets. The WWII dogfight is byte-identical (guns only). The scripted
    canaries (10 seeds): the 4 km tail-chase AIM-9X hits 7/10 and the 40 km head-on AIM-120D hits
    6/10 — every miss is a pk roll at/inside the lethal radius, not a trajectory failure.
  - **Docs:** `docs/validation.md` re-anchored to the new baselines (the aggregate + per-weapon Pk
    tables, the bands, and a note on what T4.1(a) changed); `docs/realism-roadmap.md` marks T4.1(a)
    done.
  - **The AIM-120D Pk is still below the T4.1 tier target** (0.0126 vs ≥ 0.1 in F16vMig29). That is
    a *tier-level* outcome — the remaining gap is expected to come chiefly from unit (b), the
    beam/notch-aware gate, which retires the shots that expire short. It is flagged in
    `docs/validation.md`, not tuned away with a `pk` edit.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (717 Core); the 100-seed matrix
    re-measured and re-anchored in this commit.
  - **Next:** T4.1(d) — the dead-weapon guard + the scripted must-kill canaries.

- [x] **Docs: the 2026-12-03 review + the Tier 4 roadmap** (2026-12-03). Docs-only.
      `docs/review-2026-12-03.md` — the fresh whole-project review after T1–T3 merged: the method,
      the measured evidence (the 10-seed `--validate` run, the 10k-tick event trace), the findings
      in severity order (IR missiles at zero kills, BVR Pk 0.010–0.025, the validation bands being
      measured-baseline headroom rather than external anchors, the absent propeller/Mach model, the
      single-caliber gun, the flyout shortcuts that bias the gate), the strengths (honest sensing,
      determinism, closed-loop BFM, the energy model, sensors/EW/weather, pilot physiology, data +
      test breadth), and ten ranked realism recommendations. `docs/realism-roadmap.md` — the
      previous roadmap copied into `docs/` for the record (Tiers 1–3 marked complete), plus the new
      **Tier 4 — combat-model calibration** (T4.1 gate/flyout unification + a validating harness,
      T4.2 era-appropriate flight and guns, T4.3 missile guidance and engagement depth) and the
      updated sequencing table. `README.md` links both (and the previously-unlisted
      `docs/validation.md`).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (942).
  - **Next:** T4.1 — gate/flyout unification and a validating harness.

- [x] **T3.5(f) — TacView eyeball checks** (2026-12-03). The sixth and final sub-part of T3.5. The
      three canonical engagements are registered as terminal scenarios (`--scenario f16vmig29` /
      `spitfirevbf109` / `f22vsu35`, matched case-insensitively), so a single canonical battle can
      be exported (`--tacview out.acmi`) and replayed in the free TacView 3D viewer. The roster and
      missile catalog are loaded from the repo's `data/` directory (the same fallback rules as
      `--validate`), so the airframes fight with their real named weapons.
  - **Tests (4 new; Terminal 119 → 123):** `CreateSim_Builds_Each_Scenario` now covers the three
    canonical scenarios; an unknown canonical name is an error.
  - **Docs:** `docs/validation.md`'s "Eyeball checks" section — the export commands, the tick-cap
    requirement (the modern BVR battles never end on their own — a battle ends only on a wipeout —
    so `--ticks 10000`, the canonical 1000 s cap, is required; the WWII dogfight ends on its own),
    and what to look for (geometry, energy, missile behavior).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (942); the three canonical
    scenarios build and export.
  - **T3.5 complete.** All six sub-parts done: canonical engagements (a), outcome metrics (b),
    matrix + bands (c), `--validate` (d), Slow canaries (e), eyeball checks (f).

- [x] **T3.5(e) — Slow test category: the validation matrix as a canary** (2026-12-02). The fifth
      sub-part of T3.5. `OutcomeDistributionTests` (Core, Slow) becomes the matrix canary: each of
      the three canonical matchups is run over 100 seeds (base 1000 — the d2 canary's seed range)
      via `ValidationMatrix.Run`, and the aggregate is checked against the shared `ValidationBands`
      — the same bands the terminal's `--validate` uses, so the test and the CLI cannot drift apart.
      The d2 canary's inline F-16vMiG-29 bands moved into `ValidationBands` in unit (c); the test
      now asserts every banded dimension (kill rates, ratio, direction, median TTK, per-weapon Pk)
      through `Check`, and a failure message reports each violated band with its measured value, so
      a regression names itself.
  - **Tests (1 → 3 Slow; Core full 721 → 723):** the single d2 canary becomes three (one per
    matchup). The F-16vMiG-29 canary guards the same thing it always did (same matchup, seed range,
    and bands — now the shared ones); the SpitfirevBf109 and F22vSu35 canaries are new.
    `AGENTS.md`'s slow-set note now lists the matrix canaries.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (938); the three canaries (the
    full 100-seed matrix, ~18 min on a dev machine) green.
  - **Next:** T3.5(f) — the TacView eyeball checks.

- [x] **T3.5(d) — `--validate` CLI mode** (2026-12-02). The fourth sub-part of T3.5. The terminal
      now runs the validation matrix instead of a battle: `--validate` (100 seeds by default — the
      documented baseline; `--seeds <n>` to override, positive integers only) runs each canonical
      engagement over the seed count via Core's `ValidationMatrix`, prints a per-engagement report
      (the measured aggregate — kills, ratio, W/L/T, decisive ends, survivors/crashes/landed, median
      time-to-first-kill, per-weapon Pk — followed by one PASS/FAIL line per band), and exits 0 when
      every engagement is in band, 1 otherwise, so it can gate a pre-merge check or a CI job. The
      roster and missile catalog are loaded from the repo's `data/` directory (a missing missile
      directory falls back to the built-in catalog with a warning; a missing aircraft directory is a
      hard error).
  - **Tests (6 new; Terminal 113 → 119):** five `CliParseTests` (the flag, `--seeds` parsing, and
    the three failure modes — missing value, non-integer, zero) + one Slow `ProgramTests` (2 seeds:
    pins the report structure and the exit-1 fail path — with 2 seeds the F-16's blue kill-rate band
    is mathematically unachievable, so the test is balance-independent).
  - **Docs:** `docs/validation.md` gains a "Running the matrix" section (the command, the report
    format, the exit-code contract, the ~19 min dev-machine timing for the full 100-seed matrix).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (938 — the new RunValidation test
    is Slow); a manual 2-seed smoke run prints the full report.
  - **Next:** T3.5(e) — the Slow test category (the matrix as a canary).

- [x] **T3.5(c) — the validation matrix + bands, and `docs/validation.md`** (2026-12-02). The third
      sub-part of T3.5. New `Validation/ValidationMatrix` (Core): runs a canonical engagement over N
      seeds (default 100, base 1000 — the d2 canary's seed range), aggregates the per-battle
      `EngagementOutcome`s (kill rates, aggregate ratio, win/loss/tie, decisive ends, median
      time-to-first-kill, survivors/crashes/landed, per-weapon Pk), and `Check`s the aggregate
      against the engagement's bands; the roster and missile catalog are parameters (Core never
      resolves `data/`), so the same runner drives the Slow tests and the terminal's `--validate`.
      New `Validation/ValidationBands`: the per-engagement regression bands — kill rates, minimum
      kill ratio (the "decisive" threshold, no upper bound), direction pin, median TTK, per-weapon
      Pk — the single source of truth shared by both.
  - **The measurement found two bugs in unit (b)'s `EngagementOutcome`** (it had no direct tests):
    the victims were tallied as the *killer's* side (a faction swap — F-16vMiG-29 came back 3/11
    instead of the d2 baseline's 11/3, with identical survivors), and the per-weapon tuples were
    mutated as local copies and never written back to the dictionary (every Pk read zero — the same
    value-type pattern the matrix's aggregation had, and both are fixed with explicit write-backs).
    The corrected F-16vMiG-29 run reproduces the d2 baseline exactly (11 vs 3, ratio 3.67, survivors
    797/789).
  - **Measured baselines (100 seeds each):** F-16vMiG-29 11/3 (ratio 3.67) — the decisive F-16 edge,
    as expected; F-22vSu-35 49/4 (ratio 12.25) — the decisive stealth edge, as expected and stronger
    than the F-16's; SpitfirevBf109 170/92 (ratio 1.85) — *more lopsided than the historical
    near-parity expectation*: the Spitfire wins the kill count but loses the survival count (164
    crashes vs 6), driven by its 6× gun-ammo load (2400 vs 410) and longer fuel endurance (850 s vs
    740 s usable) against the single-caliber gun model. The bands pin the measured baselines (~2–3×
    headroom); the WWII divergence is documented in `docs/validation.md` as an open model question
    for a future realism pass, not tuned away.
  - **Docs:** `docs/validation.md` — the setup, the method (determinism ⇒ fixed aggregates; the
    decisive-end semantics), the historical expectations, the measured baselines (aggregate +
    per-weapon Pk tables), the bands with headroom rationale, and the WWII factor analysis.
    `docs/architecture.md`'s where-things-live row lists the matrix + bands.
  - **Tests (12 new; Core 698 → 710):** `ValidationMatrixTests` — the bands catalog covers the three
    engagements in order; the check logic on synthetic aggregates (the d2 baseline in band; an
    eroded edge fails the ratio band; a flipped matchup fails the direction pin; a sterile battle
    fails the decisiveness requirement; one-sided wins are unbounded above; the TTK band checks the
    median and an unmeasurable median fails; per-weapon Pk bands incl. a never-fired banded weapon
    failing); the aggregate's consistency with per-seed outcomes on three real WWII battles (incl.
    the per-weapon write-back). `EngagementOutcomeTests` — the loss-accounting identity per faction
    (the invariant the swap violated) and the weapon tallies coming from the shot records.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (942, +12 Core); the 100-seed
    measurement (the Slow canaries' input) ran ~19 min on the dev machine.
  - **Next:** T3.5(d) — the `--validate` CLI mode.

- [x] **T3.5(b) — outcome metrics: every weapon shot ends in a `Shot` record** (2026-12-02). The
      second sub-part of T3.5. The validation harness needs to measure Pk, exchange ratio, and
      time-to-kill — but the event stream cannot supply it: bullet hits raise **no events at all**
      (a silent `ApplyDamage`), and the missile events are display-only message strings. New `Shot`
      record (Core, the `LockLoss` diagnostic pattern) + `BattleSimulation.ShotRecords`: every
      missile's and gun round's terminal resolution is recorded by the `WeaponsSystem` — outcome
      (`Hit` / `Kill` / `Miss` / `Expired` / `OutOfEnergy` / `TerrainImpact` / `LeftArea`), the
      participants (launcher + target, both factions; a decoy's nulled target falls back to the
      launch target), the decoyed flag, and the closest approach. Diagnostic-only: no sim logic
      reads the records back and they never touch the RNG, so recording cannot change the battle
      (the contract is documented in `docs/architecture.md`'s determinism section). New
      `Validation/EngagementOutcome`: per battle, kills per faction (attributed to the victim), the
      exchange ratio (the d2 convention: 1.0 for 0-0, +∞ for one-sided), per-weapon Pk (shots →
      kills), time-to-first-kill, and the final-state tally (flying / landed / crashed — a dead jet
      no kill shot names is a crash, since `FlightModel.Destroy` records no cause on the entity).
  - **Tests (7 new; Core 691 → 698):** `ShotRecordTests` — the recording contract (every resolution
    ends in exactly one record with a valid shape; kill records match the independent kill-event
    stream; gun shots are recorded with their outcomes — a hit/kill closed within the 20 m gate;
    decoyed records ≤ decoy events, since a re-acquiring seeker clears the flag) and the outcome
    contract (the tallies account for every aircraft: kills + crashes + landed + flying = 8 per
    side; kills agree with the event stream; same seed ⇒ identical records; the ratio convention).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (921, +7); the Slow
    golden-fingerprint canary and the 100-seed d2 canary confirm no battle changes (the records are
    a pure append; the fingerprint hashes events + durable state, not `ShotRecords`).
  - **Next:** T3.5(c) — the validation matrix + bands, and `docs/validation.md`.

- [x] **T3.5(a) — the canonical engagements** (2026-12-02). The first sub-part of T3.5 (the
      validation harness). New `Validation/CanonicalEngagement` (Core): a *pure definition* of a
      repeatable matchup — era, the two airframes (named, resolved against a roster at build time),
      the symmetric deployment (two squadrons per side on the faction's corner diagonal, all
      engaging the area center — the 40×40 km placement geometry scaled to the era box), skill,
      altitudes, and the 10k-tick cap. `CreateScenario(roster, catalog, seed)` turns it into a
      runnable battle with clear weather and the real named weapons; canonical engagements field no
      ground units or ships (the matchup isolates the two airframes).
      `Validation/CanonicalEngagements` defines the three: **F-16 vs MiG-29** (BVR — the T3.4(d1)
      correction, the d2 canary matchup), **Spitfire Mk IX vs Bf 109 G-6** (WWII dogfight, guns
      only, on the 20 km era box), **F-22 vs Su-35S** (stealth BVR — the ~90× RCS asymmetry).
  - **Bit-identity:** the F-16vMiG-29 definition reproduces the T3.4(d2) canary's inline builder
    exactly (positions, squadron order, skill 0.55, altitudes 8/10 km, engage point, name, weather,
    seed) — `OutcomeDistributionTests` is refactored onto the shared definition, and the 100-seed
    Slow canary passes unchanged (the merged baseline holds: 11 vs 3, ratio 3.67).
  - **Tests (9 new; Core 682 → 691):** `CanonicalEngagementTests` — the d2 geometry pinned exactly
    (all four squadrons' names, factions, starts, orders, skill; the 9 km center point), the WWII
    geometry (the 20 km box scales ×0.5; 3/5 km starts), the F-22vSu-35 sharing the modern geometry,
    the fielding (8v8, the right airframes and default loads — F-16 4×AIM-9X + 4×AIM-120D, MiG-29
    6×R-73 + 4×R-27, the props guns-only with their real ammo counts, F-22 6×AIM-9X + 4×AIM-120D,
    Su-35 6×R-73 + 4×R-77 — no ground/ships), a missing roster entry failing with a descriptive
    error, and same-seed ⇒ same battle.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (914, +9); the 100-seed d2 canary
    passes unchanged (~10 min, Slow).
  - **Next:** T3.5(b) — the shot records + outcome metrics.


- [x] **T3.4(f) — CI cleanup: remove the PAT URL rewrite; fix the culture (ICU) issue instead of
      masking it** (2026-12-02). The sixth and final sub-part of T3.4, closing the unit.
  - **What the mask was hiding:** `ci.yml` set `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` (added
    2026-11-27, commit `f9cde0f`, no stated reason). Invariant mode makes every `CurrentCulture`
    format behave like the invariant culture — it *masks* culture-dependent code instead of fixing
    it. The audit found real culture dependencies in product output: the web viewer's SVG (`MapSvg`
    shapes/diamond/labels, `MapProjection.ViewTransform`, `MapRenderer` transforms + tooltips,
    `ScaleBar` labels, `TerrainSurface` points, `BattleRunner` event lines) — in a comma-decimal
    browser "123,4" parses as two SVG numbers and silently breaks the geometry; Core's
    `Weather.Summary` (percent formats) and `Vec3.ToString()` (digit grouping for values ≥ 1000);
    the terminal's CLI parsing (`--scale 0.5` was rejected on a comma-decimal machine) and its
    rendered frame (clock / speed / altitude).
  - **The fix:** every numeric format and parse in product code is now culture-explicit (invariant):
    Core `Weather.Summary` + `Vec3.ToString`; Web `MapSvg`, `MapProjection`, `MapRenderer`,
    `ScaleBar`, `TerrainSurface`, `BattleRunner`; Terminal `Cli` parsing + `IsoRenderer` frame +
    `Program` display. Pinned by new `CultureRobustnessTests` in all three test projects (9 cases):
    each culture-sensitive output is produced under both the invariant and a comma-decimal (de-DE)
    culture and asserted byte-identical; the tests skip gracefully when the runtime itself is in
    invariant mode. `ci.yml` drops both the `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` env and the PAT
    `url.insteadOf` rewrite (`actions/checkout` uses the built-in `GITHUB_TOKEN`; the long-lived PAT
    in `secrets.GITHUB` is no longer referenced).
  - **Verification:** `dotnet build` 0 warnings; quick suite green (905, +9); full Core suite green
    (693 — the unit-(b) golden canary confirms no battle changes; the format strings are
    display-only). The mask removal itself is verified by this PR's CI run (real ICU, no invariant
    flag).
  - **Next:** T3.4 complete (a–f). Tier 3 continues with T3.5 — the validation harness.

- [x] **T3.4(e) — fuzz the JSON loaders: missing / negative / huge fields are handled at the gate**
      (2026-12-02). The fifth sub-part of T3.4. The three data loaders (`AircraftModelLoader`,
      `MissileTypeLoader`, `MapLoader`) are the gate between untrusted data files and the sim; this
      unit extends their validation to every field and pins the whole adversarial-input contract
      with `LoaderFuzzTests` (112 cases: missing / negative / huge / malformed for every field of
      all three loaders).
  - **What the fuzz found:** the loaders already rejected the values that make a unit non-functional
    (aircraft mass / wing area / thrust / speed; the missile's guidance limit; the map's base
    arrays, heightmap shape, and cell size) and were lenient where 0 has a documented meaning (no
    radar / no jammer / no IRST / no countermeasures; the legacy constant-speed missile model). What
    was *not* checked: the remaining magnitudes — a negative `cd0` / `kInduced` / `clAlpha` /
    `stallAoA` / `militaryThrust` / `maxG` / fuel / `rcs` / jammer / ammo value would load and the
    flight model would happily integrate it (negative drag accelerates, negative fuel burns
    backward, a negative ceiling traps the jet at the ground); a missile with `pk` outside [0, 1], a
    zero speed / range / fuse, or a negative seeker / energy field would load; a map with `width:
    -5` would load (every unit out of bounds). None of these crash — the sim is
    NaN/Infinity-tolerant — but they silently poison a battle.
  - **The fix (loader-side, per the existing discipline):** non-physical values are rejected with a
    descriptive `InvalidDataException` that names the JSON field — aircraft: 23 new checks (incl.
    negative missile counts and nameless entries); missile: `speed ≤ 0`, `pk` outside [0, 1], zero
    `maxRange` / `launchRange` / `proximity`, negative ranges / aspects / errors / delays / loft
    angle / energy fields; map: `width` / `depth ≤ 0`, |lat| > 90 / |lon| > 180, heightmap `cellSize
    ≤ 0` (previously surfaced as the terrain constructor's `ArgumentException`, now the loader's own
    `InvalidDataException`). Documented sentinels (0 = none / legacy) still load;
    suspicious-but-loadable values warn on the existing `Warning` hook (one new: military thrust
    above max); huge-but-finite values load (the gate rejects non-physical data, it does not cap
    it); malformed JSON throws a `JsonException`; the literal `null` throws the loader's "empty"
    `InvalidDataException`. All 34 aircraft, 24 missiles, and every shipped map still load (the data
    is physical), so no battle changes — the unit-(b) golden canary verifies in the full suite.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (896, +112); full Core suite
    green (691).
  - **Next:** T3.4(f) — CI cleanup (remove the PAT URL rewrite; fix ICU instead of masking it).

- [x] **T3.4(d2) — outcome-distribution canary: F-16 vs MiG-29, 100 seeds, kill ratio in a band**
      (2026-12-02). The second half of T3.4(d), closing it. New `OutcomeDistributionTests` (Slow):
      the canonical modern matchup — F-16 (Blue) vs MiG-29 (Red), 8v8 on the modern 400 km box,
      symmetric deployment, both sides engaging the center — run over **100 seeds** (1000–1099),
      each battle capped at 10k ticks. Each seed's outcome is deterministic (the unit-(b) golden
      pins same-seed ⇒ same battle, across platforms), so the 100-seed aggregate is a *fixed*
      number: the bands are not statistical tolerances but regression headroom around the T3.4(d1)
      baseline — wide enough to absorb legitimate model evolution, tight enough to catch the balance
      erasing or flipping.
  - **Baseline (measured, 100 seeds):** the F-16 destroys **11**, the MiG-29 **3** → kill ratio
    **3.67**; survivors 797/789; 0/100 battles ended early (BVR engagements produce few total kills
    — 14 across 1600 aircraft — so the edge shows in lethality, the standard air-combat metric, not
    a wipe).
  - **Bands:** F-16 kill rate in [0.04, 0.30] (baseline 0.11; ~2.7× headroom each way); MiG-29 kill
    rate in [0, 0.15] (baseline 0.03; 5× headroom); the F-16 never loses or ties the matchup (11 >
    3); kill ratio ≥ 2.0 — the "decisive" threshold (baseline 3.67; ~1.8× headroom; no upper bound,
    since a more lopsided F-16 win is not a regression). A future model change that erodes the
    F-16's edge to a coin-flip (ratio < 2) or flips it fails the canary.
  - **Scope:** the F-16 vs MiG-29 is the first canonical matchup (the one T3.4(d1) corrected); the
    other canonical matchups (Spitfire vs Bf 109, F-22 vs Su-35) follow with the T3.5 validation
    harness.
  - **Verification:** `dotnet build` 0 warnings; the canary passes (100 battles, ~9 min on the dev
    machine — Slow, runs in CI not the quick loop); quick suite green (785, unchanged); full Core
    suite green (579). Test-only change (no product code).
  - **Next:** T3.4(e) — fuzz the JSON loaders.

- [x] **T3.4(d1) — active vs semi-active missile guidance: the R-27 is no longer fire-and-forget**
      (2026-12-02). The first half of T3.4(d) (the second half — the 100-seed outcome-distribution
      canary — follows). The canonical F-16 vs MiG-29 BVR matchup measured a survivable stalemate
      (survivor ratio ≈ 1.0) against the expected decisive F-16 edge (superior radar, data link,
      ergonomics, active-radar missile). Root cause: there was no active-vs-semi-active distinction
      — `MissileType.IsRadarGuided` was one boolean, so the MiG-29's **R-27** (semi-active in
      reality) modeled exactly like the F-16's **AIM-120D** (active in reality): both homed
      autonomously, both pitbulled identically. The R-27's defining vulnerability — its seeker is a
      *passive receiver* that can only track while the launcher's radar keeps illuminating the
      target — was missing.
  - **Model:** `MissileType.IsSemiActive` is a computed property derived from the self-describing
    Fox convention (`IsRadarGuided && FoxNumber == 2`) — zero data churn: no new JSON field, and all
    24 data missiles classify correctly (Fox 2 = R-27 / AIM-7 / AIM-7B / R-5 / generic SARH →
    semi-active; Fox 3 = all active, including Meteor / MICA-EM / PL-15 / R-77; Fox 0 = the generic
    SAM stays autonomous — a documented simplification; the user-approved scope leaves the SEAD /
    ground-defense path untouched). The `WeaponsSystem` seeker branch now gates on `seekerLive =
    !IsSemiActive || MidcourseContact != null`: a semi-active seeker can only track while the
    launcher holds a live contact on the target (air launch: the launcher's own radar picture;
    ground launch: the SAM site's fire-control contact). The moment the illumination is lost (the
    target leaves range/aspect, is jammed past burn-through, or the launcher dies) the seeker goes
    blind and the missile falls through to midcourse/pitbull — flying pitbull to its stale intercept
    solution (or coasting if it never had an estimate). Active (ARH) and IR seekers are unchanged
    (always live); the midcourse branch reuses the same contact read (one call per missile per tick
    instead of two — no behaviour change).
  - **Measured effect (F-16 vs MiG-29, 8v8, modern box, 10k-tick cap, 100 seeds):** kill ratio
    Blue/Red = **3.67** (11 vs 3); survivors 797/789 (ratio 1.010). The F-16 already held a ~3–4×
    kill-ratio edge pre-fix (first-shot + range advantage: 120 km radar vs 70 km; AIM-120D ~105 km
    vs R-27 ~65 km); the illumination dependency reinforces it — a jamming, maneuvering F-16 blinds
    the MiG-29's R-27 mid-flight, while the fire-and-forget AIM-120 is unaffected. The aggregate
    survivor ratio stays near 1.0 because BVR engagements produce few total kills (14 across 1600
    aircraft) — the edge shows in *lethality* (the standard air-combat metric), not a wipe.
  - **Determinism:** the unit-(b) golden-hash canary passes unchanged — the pinned modern battle is
    unaffected by the gate.
  - **Tests (Core 575 → 578):**
    `WeaponsSystemTests.A_Blinded_SemiActive_Shot_Diverges_While_An_Active_Shot_Keeps_Homing` — a 50
    km BVR shot on midcourse with a fresh picture; when the contact drops and the target hard-turns
    90°, the blinded SARH pitbulls to the stale intercept solution (closest approach > 5 km) while
    the fire-and-forget ARH keeps homing (< 2 km). `AntiRadiationTests` is restructured: the old "a
    normal radar missile is not affected by the target's jammer" control was written when all radar
    seekers were autonomous; it is now `A_SemiActive_Missile_Tracks_While_Its_Illuminator_Holds` +
    `A_SemiActive_Missile_Is_Blinded_When_The_Target_Jams_Its_Illuminator` (jamming fails the
    fire-control radar's burn-through → no contact → the seeker never acquires — the core SARH
    vulnerability) + `An_Active_Missile_Is_Not_Affected_By_The_Targets_Jammer` (the original
    control, with an active seeker — jamming degrades the launcher's *sensors*, not the missile's
    own active seeker; lock quality is bit-identical).
  - **Docs:** `docs/architecture.md` — the `MissileType` paragraph now records the Fox-encoded
    guidance mode and the illumination dependency.
  - **Verification:** `dotnet build` 0 warnings; quick suite green (785); full Core suite green
    (578, incl. the Slow canaries — the unit-(b) golden unchanged).
  - **Next:** T3.4(d2) — the 100-seed outcome-distribution canary around the corrected baseline.

- [x] **T3.4(c) — sustained scale benchmark: 100 aircraft × 10k ticks under a budget** (2026-12-02).
      The third sub-part of T3.4. Extends the Phase-5 scale guard (`ScaleBenchmarkTests`) with the
      roadmap's sustained run: the 100-Fencer scenario (25 squadrons × 4, 13 Blue / 12 Red, all
      engaging the center — no ground/ships, so the cost is the air-to-air O(N²) sensor pass) run
      for **10k ticks (1000 s)** after a 500-tick warm-up, under a **15 ms/tick** average budget.
  - **Why a *sustained* run:** the existing per-tick benchmark measures 2000 ticks; a 10k-tick run
    additionally catches a *long-run* slowdown that a short run misses — e.g. memory growth or GC
    pressure that creeps the per-tick cost up as tracks and projectiles accumulate over 1000 s. It
    is tagged `[Trait("Category", "Slow")]` (a ~48 s dev-machine run) so it runs in the full suite /
    CI but not the quick loop.
  - **The budget:** 15 ms/tick matches the per-tick benchmark's budget. The sustained run measures
    **~4.7 ms/tick** on the dev machine (a little above the short run's 3.6 — more missiles in
    flight and longer track history), a ~3× margin: enough to absorb a slow CI box, tight enough to
    fail on a regression to the pre-Phase-5 cost (16.5 ms/tick). The scenario is a dense stalemate
    (98 of 100 still flying at the cap), so all 10k ticks are real work, not post-battle no-ops.
  - **Verification**: `dotnet build` 0 warnings; quick suite green; the Slow benchmark passes (~48 s
    ≪ the 150 s budget). No product code changed (test-only).

- [x] **T3.4(b) — cross-platform golden-hash determinism canary** (2026-12-02). The second sub-part
      of T3.4. Determinism must hold not only *within* a platform but *across* them: the same seed
      must give the same battle on Windows and Linux. New `BattleFingerprint` (Core, dependency-free
      — BCL `SHA256` + `CultureInfo.InvariantCulture`) reduces a battle to a stable 64-char hex
      SHA-256:
  - **What it hashes:** the sequence of event *types* (exact enums — no culture, no floating point),
    plus the durable final state (every aircraft / ground unit / ship, sorted by id, with kind /
    faction / alive and its position rounded to 1 m in invariant culture), plus the headline result.
    Transient projectiles (missiles, bullets) are excluded from the state part — their activity is
    already in the event sequence, and in-flight positions would only add fragility.
  - **Why it's platform-stable:** the serialization is deliberately coarse (1 m positions) and
    culture-invariant, so ulp-level floating-point drift and the machine's culture (the ICU issue)
    cannot flip the hash, while any real divergence (a different event, a jet ending elsewhere, a
    different winner) does.
  - **Tests (2 new; Core 572 → 574):** `DeterminismTests.ModernBattle_Hashes_To_The_Golden` (Slow)
    runs the modern battle (24 aircraft, twelve types, ground + ships, all three missile guidance
    types, data links, EW) at its default seed for a fixed 500 s and asserts the fingerprint equals
    a committed golden constant (`54c021bb…`, computed on Windows);
    `DeterminismTests.Fingerprint_Is_Deterministic_For_A_Fixed_Seed_And_Differs_Across_Seeds` (fast)
    asserts same-seed ⇒ identical and different-seed ⇒ distinct.
  - **CI:** the golden test runs in the existing `ubuntu-latest` job (the full `dotnet test`
    includes the Slow canaries). Because the golden was computed on Windows, running it on Linux
    verifies Linux-matches-Windows. A `ci.yml` comment documents how to complete the bidirectional
    check with a `windows-latest` matrix leg once that runner is available (kept out for now — the
    setup has only a Linux runner).
  - **Verification**: `dotnet build` 0 warnings; quick suite green; full suite green (790). The
    fingerprint is a pure observer (reads state, never mutates, never touches the RNG), so taking it
    cannot change the battle.
  - **Docs**: `docs/architecture.md` — the determinism contract gains a "cross-platform" paragraph,
    and the "Where things live" table lists `BattleFingerprint`.

- [x] **T3.4(a) — contact pictures have an explicit order (sorted by target id)** (2026-12-02). The
      first sub-part of T3.4 (engineering hardening). The data link's merge is an order-independent
      "best quality per target" reduction, so *which* contact a target has never depended on merge
      order — but the *order of the resulting list* did: it was whatever the backing `Dictionary`
      happened to enumerate, an implementation detail, not a contract. That order matters, because
      consumers break ties by list position (a pilot's "first head-on threat", a SAM's
      nearest-target tie, the squadron's nearest-contact point). T3.4 makes it explicit:
  - `DataLink` now sorts both contact lists it emits by `Contact.TargetId`: the per-aircraft picture
    (`a.Contacts`) and the faction-shared picture (`BuildFactionPicture`).
    `BattleSimulation.GroundPicture` (which feeds the faction picture and a SAM's target selection)
    is sorted the same way. The merge *values* are unchanged — only the list order is now a total,
    stable, platform-independent sort instead of `Dictionary` enumeration order.
  - **Behaviour note:** because the list order changed (insertion order → id order), tie-breaks that
    previously resolved one way now resolve another, so battle outcomes shift slightly. The 10k-tick
    modern battle (default seed) goes from **1 kill / 12–12 survivors** to **3 kills / 10–12** — a
    real but intended consequence of the explicit ordering, not a physics change. Determinism is
    preserved (two same-seed runs are byte-identical).
  - **Tests (1 new; Core 571 → 572)**: `DataLinkTests.Contact_Pictures_Are_Sorted_By_Target_Id`
    fabricates the sharer's contacts in a deliberately non-id order (`[4, 2, 3]`) and asserts the
    receiver's picture comes out sorted (`[2, 3, 4]`) — it fails on the pre-T3.4 insertion-order
    code.
  - **Verification**: `dotnet build` 0 warnings; full suite green (788); determinism confirmed
    (same-seed modern battle byte-identical across runs).
  - **Docs**: `docs/architecture.md` — the data-link section gains a "picture order is explicit"
    paragraph, and the determinism contract gains an "explicit collection order" bullet.

- [x] **T3.3(c) — the terminal can fight in spatial weather: `--weather front` / `shear`**
      (2026-12-02). The final sub-part of T3.3, completing the task (the *spatial* half of D1). The
      terminal's `--weather` option now accepts the two spatial presets:
  - **`front`** — a cold front sweeping across the map (mostly clear air + a band of heavy cloud,
    rain, reduced visibility, cooler air and a wind shift moving east from the west edge, plus
    low-level shear). The front's band scales to the theater: 10% of the map width, minimum 10 km —
    so the same preset reads plausibly on a 40 km skirmish box or a 400 km era map (and scales to a
    `--map` override, if given).
  - **`shear`** — calm, mostly clear air whose wind veers and strengthens with altitude (a 15 m/s
    low-level jet over 3 km): isolates the altitude-shear mechanism.
  - `ResolveWeather` gains the battle area (the map override now runs before the weather override in
    `CreateSim`, so a `--map` + `--weather front` combination scales the band to the map that will
    actually be used). The `Cli` docs and the usage line (which was missing `--weather` entirely)
    now list the full preset set.
  - **Tests (5 new; Terminal 106 → 111, suite 782 → 787)**: the known-presets theory gains
    `front`/`shear`; the front's band scales with the area (10 km / 40 km / fixed 20 km without
    one); the spatial presets are spatial (the front has a front, the shear does not); and
    `CreateSim("skirmish", …, "front")` builds a battle whose weather is spatial with the 10 km
    band.
  - **Verification**: `dotnet build` 0 warnings; full suite green; headless smoke runs
    (`--non-interactive --ticks 300 --scenario skirmish --weather front|shear`) play out cleanly.
  - **Docs**: `docs/adding-content.md` — a new "Adding weather" section (the three preset families,
    the spatial field + `sim.WeatherAt`, the reference-conditions convention, CLI usage, guards).
  - **T3.3 is complete**: conditions now vary by time (D1, 2026-11-26), location, and altitude;
    every consumer samples the field at its own position; a zero-spatial-variation battle is
    bit-for-bit the historical behaviour. Next on the roadmap: T3.4 (engineering hardening).

- [x] **T3.3(b) — every consumer samples the weather field at its own position** (2026-12-02). The
      second sub-part of T3.3: the field from T3.3(a) now drives the battle. New
      `BattleSimulation.WeatherAt(pos)` (`Weather.At(pos, Area.Width, Area.Depth)`) replaces the
      single global `sim.Weather` read in every per-entity consumer:
  - **Flight model** (the sim's physics step): `WeatherAt(a.Pos)` — the jet feels the wind shear at
    its own altitude (wind drift) and the local temperature/density where the front is.
  - **Air sensors** (`SensorSystem.UpdateContacts`): sampled at the observer's position — a jet
    inside the front's band has shorter radar/visual/IR/IRST ranges.
  - **Ground sensors** (`GroundSensorSystem.Update`): the sample moved inside the unit loop, at each
    radar's own position (a ground antenna sits at the surface, so only the front affects it — no
    shear).
  - **Pilots** (`Pilot`): the per-tick weather cache (`_sensorFactor`, `_weather` for the launch
    envelope) is now the field at the jet's own position; `InVisualRange` samples at the jet; the
    MAW F-pole samples at the *estimated* threat position (honest: the pilot infers the weather
    where it thinks the missile is).
  - **Missiles** (`WeaponsSystem`): the no-escape range and the launcher's radar range at the
    launcher's position; midcourse `StepSpeed`/`AeroG` and the terminal Pk at the missile's own
    position. The static `MissileKinematics` functions keep their `Weather`-by-value signatures —
    the snapshot is a `Weather`, so no signature churn.
  - **Backward compatibility (verified)**: with no spatial variation, `WeatherAt` returns the global
    weather object itself (T3.3(a)'s short-circuit), so every consumer reads exactly what it always
    read. Proof: the 10k-tick modern battle (default seed) produces a **byte-identical event
    stream** to the T3.2 baseline (183 launches / 4 hits / 176 misses / 1 kill / 40 decoys / 12–12
    survivors); the full suite incl. the 8 Slow canaries is green.
  - **Tests (6 new; Core 565 → 571, suite 776 → 782)**: `SpatialWeatherSimTests` (new) — `WeatherAt`
    returns the global weather itself (`Assert.Same`) for a spatially-constant weather at any
    position; it samples the shear profile with altitude (base wind at the surface, sheared at
    altitude); it feels the front at its location (inside: cloudier, worse visibility, colder, wind
    shifted) while the global weather keeps reporting the reference conditions with its markers; **a
    fronted battle diverges from its no-front twin** (the wiring proof — if any consumer still read
    the global weather the two battles would be identical); and a spatial battle is deterministic
    (two identically-configured fronted battles run to identical full state: aircraft, missiles,
    ground units, ships, bullets, event log).
  - **Docs**: `docs/architecture.md` — the spatial-field paragraph and the tick-table clock row
    (landed with T3.3(a)) already describe `sim.WeatherAt(pos)`; no further change needed.
  - **Next**: T3.3(c) — terminal `--weather front`/`shear` + docs.

- [x] **T3.3(a) — the weather is a field: wind shear with altitude + a moving front** (2026-12-02).
      The first sub-part of T3.3 (the *spatial* half of D1, whose time-varying global half landed
      2026-11-26): conditions can now vary by **location** and **altitude**, so a front sweeping
      across the map and a wind that shears with height are real features of the battle. The weather
      stays a plain data object — two new parameter groups, both defaulting to zero (no effect):
  - **Wind shear (altitude)**: `ShearSpeed`/`ShearHeading`/`ShearHeight` — the wind vector at
    altitude `z` is the (time-varying) base wind plus a shear vector scaled by `1 − e^(−z/H)`: 0 at
    the surface (sea-level entities feel exactly the historical wind), rising smoothly to the full
    shear at altitude. The classic "wind veers and strengthens with height" profile.
  - **Moving front (location + time)**: `FrontSpeed`/`FrontHeading`/`FrontWidth` + effect deltas
    (`FrontCloudDelta`, `FrontPrecipitationDelta`, `FrontVisibilityDelta`, `FrontTemperatureDelta`,
    `FrontWindDelta`/`FrontWindHeading`) — a line of bad weather (extra cloud/rain, reduced
    visibility, cooler air, a wind shift) whose position at time `t` is its t = 0 anchor advanced
    along its travel direction; the effect blends linearly across the front's width (1 a half-width
    behind, 0 a half-width ahead). The t = 0 anchor is a **fraction of the map** (`FrontOriginX/Y`),
    so the same front reads plausibly on any theater size. A zero speed is a static band (the effect
    still varies by location).
  - **Sampling**: `Weather.At(pos, mapWidth, mapDepth)` returns a `Weather` *snapshot* — the current
    values plus the spatial terms folded into the base (zero amplitudes, a frozen instant) — so
    every derived quantity (wind vector, sea-level density, sensor/missile/IR factors) follows from
    the *local* conditions. **Backward-compat invariant:** with every spatial parameter at zero the
    field is constant and `At` returns the weather *itself* (same object, no allocation) — existing
    battles are bit-for-bit unchanged. A front without map dimensions throws (a caller error); a
    pure shear needs none.
  - **Presets**: `FrontalPassage(mapWidth?)` (mostly clear + a 10 m/s cold front sweeping east from
    the west edge, band scaled to 10% of the theater (min 10 km), plus low-level shear) and
    `Shear()` (calm clear air with a 15 m/s low-level jet veering over 3 km). `Summary` appends a `+
    front` / `+ shear` marker when present (the historical presets' summary is unchanged).
  - **Tests (10 new; Core 555 → 565, suite 766 → 776)**: `WeatherFieldTests` (new) — the
    backward-compat invariant (all six historical presets sample as themselves, `Assert.Same`, at
    every position); the spatial presets are spatial and the historical ones are not; wind shears
    with altitude (exact base wind at the surface, monotone strengthening, veers toward the shear
    direction, approaches the asymptote); the front sweeps with time (a fixed point transitions 0 →
    ½ → 1 as the line passes, at exactly the predicted times); front effects are exact at full blend
    and untouched outside; degenerate deltas clamp to physical ranges; the front origin is
    map-relative (a point on the anchor is half-affected at any map size); the `FrontalPassage` band
    scales with the map; determinism (two identically-configured fields sample bit-for-bit
    identically over time at a position grid); and the API contract (a front without map dimensions
    throws; a shear without a front needs none).
  - **Verification**: `dotnet build` 0 warnings; all Core tests green. No consumer rewiring yet (the
    sim still reads the global values) — that is T3.3(b), so this unit changes no battle dynamics;
    the field is available and pinned, waiting for its consumers.
  - **Docs**: `docs/architecture.md` — the spatial-field paragraph in the data-driven section + the
    tick-table clock row.
  - **Next**: T3.3(b) — rewire the consumers (flight model, sensors, missiles, pilots) to sample the
    field at their own position via `sim.WeatherAt(pos)`.

- [x] **T3.2(e) — the data link is not ideal: latency, range quality falloff, and the degraded
      picture under jamming** (2026-12-02). The final sub-part of T3.2 (roadmap 349–354), completing
      the EW-depth task. The pre-T3.2(e) data link was ideal: instant, full quality, from any
      distance. Now it is a real link with three honest limitations — all pure functions of the
      geometry (no RNG, so the determinism contract holds):
  - **Latency (1 s)**: a receiver merges the faction's picture from `DatalinkPhysics.Latency` (1 s)
    ago — the link's one-way latency. `DataLink` keeps a per-faction ring buffer of (time, picture)
    snapshots and each receiver merges the oldest still-buffered one, so a shared track's position
    is stale by that much (a target has moved on by v·Latency since the snapshot was taken). Cold
    start: while the battle is younger than the latency the delay ramps up over the first second.
    The buffered contacts are fresh objects every tick (the sensor systems rebuild them and never
    mutate an old one), so a snapshot is frozen history — safe to share read-only by every receiver
    of the faction (a `MaxBuffered` count cap guards a caller that updates the link without
    advancing the clock).
  - **Range quality falloff**: each shared contact's quality is degraded by the range from the
    *receiver* to the target — `DatalinkPhysics.QualityFactor(d) = 1/(1+(d/200 km)²)` (≈ 0.8 at 100
    km, 0.5 at 200 km, 0.33 at 300 km, 0.2 at 400 km): a far track is a faint one. Measured
    receiver→target (not receiver→sharer) to keep the pre-merged faction picture O(N·C).
  - **Degraded picture under jamming**: enemy jammers near the *receiver* (inside their own
    `JammerRange` envelope, read with the same X12 two-tick lag as the sensor model) load the
    receiver's link — the sum of their loads (power adds incoherently) mapped through a new
    `JammingPhysics.QualityFactor(load)` overload (`1/√(1+ΣLoad)`, air sensitivity 1.0). In the
    merge zone, where the nearest enemy is jamming, a receiver's shared picture can fall far below
    the launch bar even though the sharer's own picture is fine.
  - **A live own fix always beats a relayed one** for the same target: the faction picture contains
    the receiver's *own* contacts (relayed to themselves, delayed and degraded), and a momentary
    quality dip must not let the stale self-copy win the merge (a live fix is strictly fresher). A
    *coasted* own track (the receiver has lost sight) still loses to a fresher shared fix — the real
    wingman case where the link has value. The receiver's own sensor contacts never cross the link,
    so they are untouched by it.
  - **The engagement picture stays instant** (who has a live long-range missile on whom): a coarse
    coordination signal, and a missile's flight time dwarfs the 1 s link latency.
  - **Tests (6 new; Core 549 → 555, suite 760 → 766)**: `DataLinkTests` (new) — the link-quality
    curve (1.0 at 0, 0.5 at the half-range, monotone, > 0); no data link → no shared picture; the
    shared quality falls with the receiver→target range (a near receiver gets ≈ the sharer's full
    quality, a far one a strongly degraded track); the shared contacts are delayed by the latency (a
    controlled 3 s flight: the receiver's shared track sits ~v·Latency behind the truth,
    unambiguously stale); jamming near the receiver degrades the shared picture (the
    received-quality ratio is exactly the jamming factor); and a jammer out of the receiver's
    envelope does not degrade the link (the negative control).
  - **Verification**: `dotnet build` 0 warnings; all 555 Core tests green including the Slow
    full-battle canaries — the `BattleSmokeTests` + `TacViewExporterTests` + `SeadBattleTests`
    canaries **survived without a re-pick**. Determinism: the latency, the range falloff, and the
    jamming load are pure functions of the geometry (no RNG draws added or removed), so same seed ⇒
    same battle; the battle changes only through the degraded picture.
  - **Battle impact** (modern battle, default seed, 10k ticks, vs the T3.2(c) baseline): launches
    190 → 183, hits 7 → 4, misses 181 → 176, kills 3 → 1, decoys 32 → 40, blackouts 613 → 608,
    survivors 11/11 → 12/12. The degraded shared picture (stale + faint + jammed) makes fewer shared
    tracks launch-worthy, so pilots fire fewer missiles and the battle is slightly less lethal
    (fewer kills, more survivors) — the intended "degraded picture under jamming" outcome: networked
    fire control is real but no longer omniscient.
  - **Docs**: `docs/architecture.md` — the tick-table data-link row + a "The data link is not ideal"
    paragraph in the honest-sensing section; `docs/adding-content.md` — the `hasDataLink` row (the
    latency/quality/jamming are code constants, not per-airframe data).
  - **Next**: T3.2 is complete (a + b + c + e). On to T3.3 — spatial weather (moving fronts / wind
    shear, the *spatial* half of D1).

- [x] **T3.2(c) — anti-radiation seeking: home-on-jam + ARM/SEAD** (2026-12-01). The third sub-part
      of T3.2 (roadmap 349–354). A new data-driven `MissileType.IsAntiRadiation` flag
      (loader-mapped) drives two roles that share "home on radiation":
  - **Home-on-jam**: a ground-launched anti-radiation missile (the generic SAM, now
    `isAntiRadiation`) locks onto its target's *jammer* while it transmits — a bright beacon that
    gives the seeker a tighter lock (a fixed, range-independent error instead of the noisy RCS
    return). Jamming is a double-edged sword: it blinds the enemy's sensors (T3.2(a)) but beacons
    its missiles. A non-jamming target gives no beacon (the normal RCS lock) — which is what makes
    the quiet window (T3.2(b)) worth it: go silent and the enemy's missiles lose their bright
    beacon.
  - **ARM/SEAD**: an air-launched anti-radiation missile (the ARM) selects and homes on the best
    radiating emitter (a ground SAM site, or a radiating aircraft) — SAM-priority, then nearest —
    and re-selects/goes-dark if its target stops radiating. The missile target now resolves to an
    aircraft **or** a ground unit, with a ground-aware proximity fuse and a static-target terminal
    Pk. A fixed ground asset (SAM site, radar) does not maneuver, so the seeker applies no
    velocity/acceleration lead to it (a stationary target's correct intercept is its current
    position; leading it on the filter's wobbling estimates would aim the missile tens of metres
    off).
  - **Pilot SEAD trigger** (doctrine): the pilot's `TrySead` — if its own radar detects an enemy
    ground emitter inside the ARM's launch envelope and it carries an ARM, launch one (subject to a
    per-emitter 20 s cooldown). The picture is `Aircraft.GroundContacts` — ground emitters the radar
    detects — a *separate* list from the aircraft contacts (which feed air-to-air target
    acquisition, weapon selection, and the data link, and must not see ground units). This works
    even while the aircraft is jamming (its jamming blinds the *ground* radar to it, not the
    reverse) — which is what lets a SEAD platform find the threat it is there to suppress.
    `ChooseWeapon`/`InWeaponEnvelope` (the air-to-air selection) exclude anti-radiation missiles
    (the ARM is a SEAD/ground weapon, not an air-to-air candidate).
  - **Ground-emitter detection** (sensing): the aircraft's own radar detects radiating ground
    emitters (SAM sites, radars) within range + line-of-sight into `Aircraft.GroundContacts`. A
    ground unit is only detectable while it radiates (radar on); a silent or destroyed emitter gives
    no return. A detected ground unit is stationary + fixed, so its contact holds the true position
    (no sensor-noise draw — a pure function of geometry, keeping the battle deterministic). Only the
    SEAD trigger reads this list.
  - **Data**: `arm.json` (a HARM-like ARM; the launch range is 150 km — a long-range stand-in so
    SEAD reaches the emitters a platform actually gets near in the 400 km modern box, where the
    platforms meet mid-box ≈120+ km from the enemy's airfield-corner emitters; a real HARM is far
    shorter, and the named real-world ARMs are a TODO) + `sam.json` marked anti-radiation
    (home-on-jam). The F-15EX and Su-30SM each carry 2 ARMs (the natural SEAD platforms).
  - **Tests (10 new, 1 bound raised; Core 539 → 549, suite 750 → 760)**: `AntiRadiationTests` (9 —
    the roadmap's named *an ARM homes on a radiating SAM*, SAM-priority over nearer emitters,
    home-on-jam (the beacon tightens the lock), a non-jamming target gets no beacon,
    re-select/goes-dark, and the control that a normal seeker is unaffected by the target's jammer);
    `SeadBattleTests` (new Slow canary — SEAD actually happens in the modern battle: at least one
    ARM is launched and at least one ground emitter is destroyed); `JsonLoadingTests` (25 missiles;
    the launch-range plausibility cap raised 120 → 160 km for the long-range ARM).
  - **Verification**: `dotnet build` 0 warnings; all 549 Core tests green including the Slow
    full-battle canaries — the six `BattleSmokeTests` + the `TacViewExporterTests` canary **survived
    without a re-pick**, + the new `SeadBattleTests`. Determinism: the ground-emitter detection and
    the SEAD trigger are pure state reads (no RNG draws added or removed), so same seed ⇒ same
    battle.
  - **Battle impact** (modern battle, default seed, 10k ticks, vs the T3.2(b) baseline): launches
    190 → 190, hits 5 → 7, misses 185 → 181, kills 2 → 3, decoys 29 → 32, blackouts 624 → 613,
    survivors 11/11 → 11/11. **SEAD now happens**: the F-15EX (Blue) launches 4 ARMs at the Red SAM
    Battery and destroys it, suppressing the enemy's ground air defense (the extra kill is that
    battery). The Su-30SM (Red) carries ARMs but never fires them — its 150 km radar just misses the
    enemy emitters (156+ km), so only the F-15EX (180 km radar) is a SEAD platform in this battle.
  - **Docs**: `docs/architecture.md` — anti-radiation seeking (home-on-jam + ARM/SEAD) in the
    weapons section + ground-emitter detection in the honest-sensing section;
    `docs/adding-content.md` — the `isAntiRadiation` field + the ARM.
  - **Next**: the remaining T3.2 sub-part(s) — datalink latency + quality loss with range, and a
    degraded picture under jamming.

- [x] **T3.2(b) — jammer scheduling: the pilot drives the jammer** (2026-12-01). The second sub-part
      of T3.2 (roadmap 349–354). The pre-T3.2(b) jammer was a threat reflex: the EW suite switched
      it on while *it* sensed a radar threat, so it blinked off the moment the RWR picture went
      quiet — including the 3 s coast gap after the last real fix, a window in which the enemy radar
      could re-acquire the jet unjammed. Now the **pilot is the scheduler and the suite is the
      actuator + emission discipline**:
  - **Pilot scheduling**: new runtime state `Aircraft.JammerOn` (the T2.4b `RadarOn` pattern, now
    for the jammer). The pilot sets it each tick: on while a radar threat is present (an RWR alert,
    a ground-RWR alert, or an inbound missile), held for a **5 s quiet window** after the last
    warning, then dark. The window bridges the 3 s coast gap of the RWR picture, so the jammer stays
    on ~8 s after the last real fix — long enough that the enemy radar cannot re-acquire in the
    coast gap. The scheduling runs even while the pilot is unconscious (a semi-automatic defense,
    like the countermeasures: an unconscious pilot's last intent decays via the quiet window rather
    than latching on forever), and a destroyed/landed jet stops jamming.
  - **Suite gate**: `Jamming = JammerRange > 0 && a.JammerOn && (a.RadarOn || InboundMissile !=
    null)` — the threat-presence term moves to the pilot (the hold), the T2.4b stealth discipline
    stays in the suite (single source of truth): a silent stealth jet keeps its jammer dark even
    when the pilot has it scheduled on, except when a missile is inbound (self-protection beats
    stealth).
  - **Lag (X12, now two ticks)**: the suites read the pilot's *previous-tick* decision (they run
    earlier in the tick, same deliberate-lag pattern as `RadarOn`), and the sensors read the suites'
    previous-tick output — so the jamming effect lags the pilot's decision by two ticks (200 ms).
    Deliberate, not a bug: the RWR depends on the sensor picture, which depends on the jamming,
    which depends on the RWR — reordering would close a feedback loop. The jammer's state changes
    over seconds, not ticks, so the lag is harmless.
  - **Tests (6 new, 8 updated; Core 533 → 539, suite 744 → 750)**: `ElectronicWarfareTests` — all
    six run real ticks through the full pipeline (sensors → RWR picture → EW suite → pilot): no
    radar threat → the jammer stays dark; a tracked jet turns it on (RWR alert → `JammerOn` →
    `Jamming`); the quiet window (a tracked jet whose enemy radar goes dark: the alert coasts 3 s,
    the jammer holds through the coast + 5 s window, then goes dark); a silent stealth jet against a
    ground radar (pilot schedules on, suite discipline keeps it dark; an inbound missile flips the
    suite to jamming — self-protection beats stealth); an airframe without a jammer never jams even
    when tracked; a destroyed jet stops jamming (radar + jammer dark together). The seven
    pre-existing jamming tests (the unit (a) burn-through/quality/envelope tests, the
    stealth-discipline tests, `SensorSystemTests.Jamming_Degrades_Radar_Range`) now express the
    pilot's intent by presetting `JammerOn` — the suite no longer self-derives threat presence.
  - **Verification**: `dotnet build` 0 warnings; all 750 tests green including all 7 Slow canaries —
    `TacViewExporterTests` (seed 7, re-picked in T3.2(a)) **survived without a re-pick**.
    Determinism: the scheduling is a pure function of the warning history and dt (no RNG draws added
    or removed), so same seed ⇒ same battle.
  - **Battle impact** (modern battle, default seed, 10k ticks, vs the T3.2(a) baseline): launches
    190 → 190, hits 5 → 5, misses 185 → 185, kills 2 → 2, decoys 29 → 29, blackouts 624 → 624,
    survivors 11/11 → 11/11 — **every metric identical**. An instrumented battle explains why: the
    scheduling changes the jammer's *timing*, not its *duty cycle*, in this fight. The only
    difference is 18 single-tick onset lags — the jammer is dark for one tick at the start of each
    first tracking episode (the pilot's decision reaches the suite one tick late, the same
    deliberate-lag pattern as T2.4b's `RadarOn`) — all in the first 170 s, none of them changing any
    outcome. The quiet window never fires for the 18 non-stealth jets: in a dense 12v12 +
    ground-radar battle a first-detected jet is tracked continuously (at least one enemy radar
    always holds a fix, so the hold is always refreshed). For the 6 stealth jets it fires 385 times,
    but the emission discipline masks it (a silent jet keeps the jammer dark either way). The quiet
    window matters in *sparse* engagements — the pinned unit tests (a single-radar 1v1) — where it
    bridges the 3 s coast gap so the enemy radar cannot re-acquire unjammed.
  - **Docs**: `docs/architecture.md` — the tick-table EW + pilot rows, the "Jamming and
    burn-through" paragraph (the scheduling + quiet window), the emission-control paragraph (both
    runtime states, the discipline on top of the schedule), the X12 two-tick note;
    `docs/adding-content.md` — the `jammerRange` row (a jammer gets the scheduling automatically)
    and the emission-control section.
  - **Next**: T3.2(c) — home-on-jam: the roadmap's test *an ARM homes on a radiating SAM* (a missile
    that can track the jammer's emission when its own target is lost).

- [x] **T3.2(a) — jamming physics: jammer power, burn-through range, quality degradation**
      (2026-12-01). The first sub-part of T3.2 (roadmap 349–354, split a–e). The jammer replaces the
      pre-T3.2 flat model (a fixed ×0.5 range / ×0.35-quality factor anywhere inside the jammer's
      envelope) with a range-dependent one:
  - **Jammer power (data)**: new `AircraftModel.JammerPower` (watts) + JSON `jammerPower`; all 18
    jammer-equipped airframes declare 3000 W (the "standard airborne noise jammer"). Loader
    fallback: a declared jammer with an unset power falls back to the standard 3 kW (pre-T3.2 files
    keep jamming); an airframe without a jammer range has no power either, whatever the field says.
  - **Burn-through range** (`JammingPhysics`, a new pure-function module in `EW/`): the jammer sits
    on the target, so its noise (∝ 1/R²) and the target's return (∝ 1/R⁴) arrive at the radar
    together; detection requires the return to beat the *combined* floor (noise + jamming), which
    yields a single burn-through radius — `R₀/√x` where `x² = 1 + c·x` and `c` is the jamming load
    at the unjammed range `R₀` (RCS aspect, clutter, notch, and weather already folded in). It
    reduces to `R₀` without a jammer and approaches `R₀/√c` in the strong-jamming limit. The air
    radar, the ground radar, and the `RecordLockLoss` telemetry all consume it (applied after the
    clutter/notch factors, so the physics sees the radar's full unjammed range; the one-tick-lagged
    jammer read is unchanged — X12).
  - **Quality degradation**: a track's quality degrades with the jamming load at the contact's range
    — `1/√(1+load)` (the square root reflects the radar's clutter/MTI processing resisting the
    jamming: confidence falls slower than the raw SNR) — and the base quality ramp is normalized by
    the burn-through radius, so a jammed track is worst close in, exactly where the jammer's signal
    is strongest. Ground radars are twice as jamming-sensitive as air radars (a large dish gathers
    more of the noise; calibrated to the pre-T3.2 flat factors: ground ×0.35 vs air ×0.5).
  - **Calibration**: a reference jammer (1 kW) imposes a unit load on a standard radar at the
    reference range (30 km); the standard jammer is 3 kW, so at 30 km its quality factor is exactly
    1/√4 = 0.5 — the same magnitude as the pre-T3.2 flat air factor (the ground factor lands at 1/√7
    ≈ 0.38, near the old 0.35). The Fencer canary (RCS 0.05 → unjammed range 21.3 km; standard
    jammer) burns through at ≈ 8.6 km — a ~60% range cut, vs the old flat 50%.
  - **Tests (17 new, 1 rewritten; Core 516 → 533, suite 727 → 744)**: `JammingPhysicsTests` (new) —
    the load's anchors and 1/R² decay, power/sensitivity scaling, burn-through
    identity/monotonicity/strong-jamming asymptote, the 33 km calibration anchor, ground < air;
    quality-factor anchors (1 without jamming, 0.5 at 30 km) and worst-close-in monotonicity.
    `ElectronicWarfareTests` — the roadmap test *burn-through at the predicted range* (a 30 kW
    jammer: a target at 0.8×R_bt stays in the picture, one at 1.2×R_bt is lost); quality falls with
    the load (pinned to the exact factor, base ramp normalized by the burn-through radius); a ground
    radar loses a jamming target sooner than an air radar (80 km radar, 70 km target, heading chosen
    so the loss is the burn-through alone, not the Doppler notch); a target outside the jammer
    envelope is not jammed (quality unchanged). `SensorSystemTests` — `Jamming_Degrades_Radar_Range`
    rewritten to the new model (a 40 km target, inside the unjammed 45 km but outside the ≈ 33 km
    burn-through radius, drops out). `JsonLoadingTests` — `jammerPower` round-trip, documented
    defaults (no jammer → 0 whatever the field says), the standard-jammer fallback, and a
    jammed-airframe power-consistency check over all 34 shipped airframes. `SimFixture.ConvModel`
    gains a `jammerPower` parameter (same fallback as the loader).
  - **Verification**: `dotnet build` 0 warnings; all 744 tests green including all 7 Slow canaries —
    the six `BattleSmokeTests` canaries resolve as before;
    `TacViewExporterTests.Projectiles_Are_Removed_And_Platforms_Get_Destroyed` needed a one-time
    seed re-pick (11 → 7): jamming reshapes every battle, and the previous seed's 10k-tick battle
    now ends 0 kills, while seed 7 reliably produces five platform deaths (a 40-seed sweep: 36/40
    still produce a kill — a higher floor than T3.1(b)'s 28/40, but fewer kills per battle;
    lethality is reduced, not collapsed). Determinism: the model is a pure function of geometry (no
    RNG draws added or removed), so same seed ⇒ same picture.
  - **Battle impact** (modern battle, default seed, 10k ticks, vs the T3.1(c) baseline): launches
    201 → 190, hits 5 → 5, misses 192 → 185, kills 2 → 2, decoys 54 → 29, blackouts 676 → 624,
    survivors 12/10 → 11/11 — lethality preserved; the battle is slightly less active, and the decoy
    count nearly halves. The mechanism: a jamming target's radar track sits below the launch bar at
    close range (the jammer's load is strongest there), so radar-guided missiles on a jamming target
    become a long-range shot rather than the norm — the intended T3.2 outcome: jamming defends the
    close-in fight and motivates SEAD (unit (d)).
  - **Docs**: `docs/architecture.md` — a "Jamming and burn-through" paragraph in the honest-sensing
    section (the model, the calibration, the practical consequence), the tick-table EW row, and an
    update to the T3.1c quality-bar note; `docs/adding-content.md` — the `jammerPower` field +
    example.
  - **Next**: T3.2(b) — jammer scheduling: a pilot-driven `JammerOn` (mirroring the T2.4b `RadarOn`
    pattern) so a jet jams only when it pays, not for the whole battle.

- [x] **T3.1(c) — skill effects: track quality, shot discipline, and reaction variance**
      (2026-11-30). The third and final sub-part of T3.1 (roadmap task 11, split a–c). Skill now
      shapes how a pilot works the fight, in three places:
  - **Track quality**: a better pilot gets a better track out of the same sensor — the observer's
    skill scales their radar contact quality (×0.85 at skill 0 .. ×1.15 at skill 1, **1.0 at the
    default 0.5, so a default-skill pilot is unchanged**). The quality is the observer's *effective*
    track quality (sensor × pilot), which is what the launch gate, the per-target best-contact
    selection, and the data-link merge consume (a better pilot's track wins the merge; no
    guidance-path changes).
  - **Shot discipline (the T1.5 bar, inverted per user decision)**: `MinQualityForSkill = 0.35 +
    0.20·skill` — a poor pilot fires on whatever track it has (0.35 at skill 0), a top-skill pilot
    holds fire until the track is good (0.55 at skill 1; 0.45 at the default 0.5 — the same bar as
    before). Unjammed radar tracks are always ≥ 0.6, so the bar only really bites on **jammed tracks
    (0.3–0.5)**: a sloppy pilot fires on a marginal jammed track, an expert waits for the jam to
    weaken. The pinned T1.5 tests in `SensorSystemTests` and `WeaponsSystemTests` were rewritten to
    the inverted direction.
  - **Reaction variance**: a poor pilot is not only slow but *inconsistent* — when the reaction gate
    (T1.4) arms a decision it stretches the delay by a uniform draw from the battle RNG (`sim.Rng`):
    ±30% on a deliberate decision, ±15% on a trained reflex (evade/SAM break) at skill 0, shrinking
    linearly to **zero at skill 1** (a top-skill pilot is exactly on time — no variance, no draw).
    The draw happens once per armed decision; a re-trigger of what is already pending consumes none
    (the priority check runs first), so same seed ⇒ same draws ⇒ same battle.
  - **Tests (5 new, 2 rewritten; Core 505 → 509 non-Slow, suite 716 → 720)**: `SensorSystemTests` —
    the inverted threshold values (0.35/0.45/0.55, monotonic the other way); the roadmap test *a
    low-skill pilot shoots on a poor track* (a jammed 0.4 track is launch-worthy at skill 0,
    rejected at skill 1); and a real sensor scan where two observers with the same radar see the
    same target — the better pilot's track has higher quality. `PilotTests` — a skill-0 pilot's
    reaction-time variance stays within the ±30%/±15% bands and really spreads (reflexes less than
    deliberate), while a top-skill pilot is exactly 1.0 every draw; and determinism (two same-seed
    battles with a non-zero reaction time ⇒ identical state trajectories). `WeaponsSystemTests` —
    the T1.5 launch-gate test inverted (a 0.40 track launches for a skill-0 pilot, is rejected for a
    skill-1 one). The unit (b) end-to-end RTB test window was widened (4.0 → 5.0 s) to cover the
    variance band.
  - **Verification**: `dotnet build` 0 warnings; all 720 non-Slow tests green (every pinned T1.4
    gate test, the G-LOC/SA suites, and all three BFM regression battles pass unchanged — their
    timing windows sit outside the variance band); all 7 Slow full-battle canaries green, and this
    time the TacView canary (seed 11, re-picked in T3.1b) **survived without a re-pick**.
    Determinism: two runs of the modern battle (default seed, 10k ticks) are byte-identical (4206
    event lines, zero diff).
  - **Battle impact** (modern battle, default seed, 10k ticks, vs the T3.1(b) baseline): hits 4 → 5,
    launches 198 → 201, misses 194 → 192, kills 3 → 2 (MiG-29 2 by F-22 1, Su-35S 1 by F-15EX 1),
    blackouts 621 → 676, decoys 35 → 54, survivors 12/9 → 12/10 — lethality preserved, the battle
    slightly more active (more maneuver starts: 1265 → 1404), no collapse.
  - **Docs**: `docs/architecture.md` — a skill-effects paragraph in the pilot section (the three
    effects, the arm-time draw rule, the determinism argument).
  - **Next**: T3.1 is complete (a + b + c). On to the Tier 3 measurement loop (roadmap 408–413):
    outcome bands, cross-platform determinism, performance budget.

- [x] **T3.1(b) — SA: workload degrades the pilot's picture, and a fatigued pilot reacts more
      slowly** (2026-11-30). The second sub-part of T3.1 (roadmap task 11, split a–c). The pilot now
      has a *cognitive* limit to go with the physiological one (G-LOC, T3.1a): a pilot who has been
      evading inbound missiles for a while loses the picture. Their situational awareness
      (`Pilot.SituationalAwareness`, 0..1) decays under high workload — flying an evade of an
      inbound missile — fully over **45 s**, and recovers over **15 s** once the threat is gone
      (recovery is faster than decay: a pilot whose missile dies re-looks around and regains the
      picture quicker than it took to lose it). An unconscious (G-LOC) pilot is out of control — not
      working — so their SA recovers while they are out.
  - **Per-kind extension of the reaction gate (T1.4)**: a degraded SA stretches the reaction delay
    **per decision kind**, not by scaling one number: trained reflexes (evade, SAM break) degrade
    only mildly (×1.5 at zero SA) while deliberate decisions (attack entry/disengage, RTB, a state
    change, a new maneuver) degrade more strongly (×2) — a fatigued pilot thinks about tactics about
    twice as slowly, but the trained missile-break reflex stays mostly sharp. The SA at the moment a
    decision is *armed* sets its delay (a pending decision keeps the fatigued delay even if SA
    recovers while it waits). At full SA every factor is 1 — the T1.4 behaviour, bit-identical. The
    whole model is a pure function of the workload history and dt (no RNG), so the battle stays
    deterministic.
  - **Tuning**: the first cut (30 s decay; deliberate ×3 at zero SA; workload = evading *or* flying
    any combat maneuver) broke the pinned
    `BfmRegressionTests.Slower_Fighter_With_Energy_Advantage_Extends_And_ReEngages` — counting
    maneuvers as workload drove SA to 0 in a guns-only merge (no missiles), and the 3×-delayed
    re-engage decision expired stale. Two fixes: the workload signal is now **evade-only** (SA is
    the cognitive cost of *threat* overload; the physiological cost of sustained load is the G-LOC
    model's), and gentler constants (45 s decay, deliberate ×2). With those, every T2.5 regression
    battle passes unchanged.
  - **Tests (6 new; Core 499 → 505 non-Slow, suite 710 → 716)**: `PilotTests` — SA decays fully
    under a sustained evasion and recovers once the threat is gone (driven through the real Evade
    state by an inbound missile); a fresh pilot (full SA) keeps the exact T1.4 delays; a fatigued
    pilot (zero SA) reacts more slowly with reflexes degrading less than deliberate decisions (0.5 →
    0.75 s vs 2 → 4 s); end to end through the gate, the same RTB trigger takes nearly twice as long
    for a fatigued pilot; SA recovers while the pilot is unconscious; and determinism (identical
    workload history ⇒ identical SA + state trajectory).
  - **Verification**: `dotnet build` 0 warnings; all 716 non-Slow tests green; all 7 Slow
    full-battle canaries green —
    `TacViewExporterTests.Projectiles_Are_Removed_And_Platforms_Get_Destroyed` needed a one-time
    seed re-pick (12 → 11): SA reshapes every battle, and the previous seed's 10k-tick battle now
    ends 0 kills, while seed 11 reliably produces six platform deaths (deterministic across runs; a
    40-seed sweep shows 28/40 still produce a kill or crash, so lethality is reduced, not
    collapsed).
  - **Battle impact**: the modern battle (default seed, 10k ticks) — hits 4 → 4, launches 192 → 198,
    kills 0 → 3 (all Blue over Red), blackouts 629 → 621: lethality is preserved and the battle is
    slightly more decisive. (An apparent collapse to 0 launches during development was a measurement
    artifact — the event grep matched the wrong pattern; with the SA factor disabled the battle is
    byte-identical to the T3.1(a) baseline, 7807 event lines, zero diff.)
  - **Docs**: `docs/architecture.md` — an SA/workload paragraph in the pilot section (the
    decay/recovery, the per-kind gate factor, the arm-time rule; a pure function of the workload
    history).
  - **Next**: T3.1(c) — skill effects: track quality, shot discipline (inverting the T1.5 quality
    bar per user decision), and reaction variance.

- [x] **T3.1(a) — G-LOC: sustained high-g pulls black the pilot out** (2026-11-30). The first
      sub-part of T3.1 (roadmap task 11, split a–c). The pilot was a machine that could pull hard
      turns indefinitely; now it is a human with a physiological g-limit. Sustained load above the
      pilot's (skill-scaled) G-LOC threshold — 9 g for a top-skill pilot, 7 g for a poor one
      (`Pilot.GLocThreshold`) — accumulates an exposure clock; after **5 s of sustained
      over-threshold load** the pilot **blacks out** and is out of control: level flight only — no
      tactics, no reaction gate (a pending decision waits for the pilot to wake), no safety
      overrides — though the flight model's own stall/terrain rules still apply, so a G-LOC at low
      altitude can still end in a crash. While unconscious, consciousness returns only after the
      load has been comfortably low (< 4 g) for the recovery time (4 s for a poor pilot, 2 s for a
      top-skill one, `Pilot.GLocRecoveryTime`); pulling up again before the recovery completes
      restarts it (a real G-LOC re-blacks on a second pull). When the load drops, the exposure
      decays (τ = 2 s) rather than resetting, so a pilot who has been pulling hard is closer to the
      edge when the next turn comes. The whole model is a pure function of the load history and dt —
      no RNG — so the battle stays deterministic.
  - **Calibration**: `GLocBlackoutTime = 5 s` — real G-LOC at 9 g takes ~5–10 s for an untrained
    pilot. The first cut (2 s) made a single 3 s defensive break (T2.5d) black the pilot out, which
    degenerated close combat into low-lethality orbits; 5 s lets a pilot ride out one hard maneuver
    and blacks them out only on *sustained* load — a long scissors, or a few hard turns in a row
    with little recovery between.
  - **Tests (7 new; Core 492 → 499 non-Slow, suite 703 → 710)**: `PilotTests` — the roadmap's
    acceptance criterion (`A_Pilot_Held_At_9G_Blacks_Out`: 4 s at 9 g is awake, 5.5 s is unconscious
    and flying level, still pulling keeps them out, 3 s of comfortable load wakes them, both
    transitions logged); the threshold spans the untrained 7–9 g range across skill (a poor pilot
    blacks at 7.5 g, a top-skill one does not); exposure decay prevents a re-blackout after a
    recovery; recovery restarts on a second pull; an unconscious pilot does not evade an inbound
    missile but resumes the pending evasion on waking (the state survives the blackout); and
    determinism (identical load history ⇒ identical unconscious timeline).
  - **Verification**: `dotnet build` 0 warnings; all 710 non-Slow tests green; all 7 Slow
    full-battle canaries green — the six `BattleSmokeTests` canaries resolve as before (the 80k-tick
    ModernBattle still fights to a winner with casualties and all three Fox calls);
    `TacViewExporterTests.Projectiles_Are_Removed_And_Platforms_Get_Destroyed` needed a one-time
    seed re-pick (20_261_116 → 12): G-LOC reshapes every battle, and the old seed's 10k-tick battle
    now ends 4 hits / 0 platform losses, while seed 12 reliably produces six kills (deterministic
    across runs; a 30-seed sweep shows 29/30 still produce kills, so lethality is reduced, not
    collapsed).
  - **Battle impact**: the modern battle (default seed, 10k ticks) now logs 629 blackouts / 628
    recoveries — in close combat the pilots are constantly at the edge of their physiological limit,
    and the sustained-turn tactics T2.5 made them fly now carry a physiological cost.
  - **Determinism**: verification surfaced a suspected cross-host divergence (a console vs terminal
    battle that appeared to fork at tick 458) — fully exonerated: the comparison runs had been
    seeded with a dropped digit (2026116 vs 20_261_116). Same code + data + seed ⇒ byte-identical
    battles across the console, test-host, and terminal hosts (10k-tick event dumps: 7807 lines,
    zero diff) — the determinism contract held throughout.
  - **Docs**: `docs/architecture.md` — a G-LOC paragraph in the pilot section (the threshold, the
    blackout, the recovery, the decay; a pure function of the load history).
  - **Next**: T3.1(b) — SA decay under high workload, extending the T1.4 per-kind reaction model
    rather than scaling one number.

- [x] **Tier 2 exit verification — all four exit criteria met, Tier 2 accepted** (2026-11-30).
      One-off analysis recorded in `docs/tier2-exit-verification.md` (the behaviour-based criteria
      needed a parametric runner, which was throwaway — the permanent validation harness is
      T3.4/T3.5 scope; no product code changed).
  - **Geometry/energy** (criterion 1): a 1v1 symmetric F-16 matrix (4 aspects × 3 energy states × 6
    seeds, 72 battles). Energy asymmetry produces kills in every geometry (6 kills across its 4
    cells vs 3 across the 8 equal-energy cells), and the aspect decides who benefits: the faster
    side wins head-on/quarter but *loses* tail, where the defender's missile fires at an approaching
    target and the chaser's must catch a fleeing one. In the symmetric pair the first launch is a
    seed coin-flip, yet per-cell outcomes are stable and aspect-dependent — the correlation is with
    engagement shape, not who shot first.
  - **Feature A/B** (criterion 2, paired by seed, 8 seeds): evasion flips the winner (and Red's
    decoy use climbs 2.5 → 3.6 as decoys become the only countermeasure); chaff makes kills appear
    (0/8 → 2/8); flares halve the kill rate (2/8 → 1/8); the look-down notch flips the winner (Blue
    2/8 → Red 2/8 via the × 0.25 range); IRST (silent F-35C vs F-16) changes timing and
    countermeasure economy but does not flip the outcome in a head-on merge — the F-16's radar sees
    the F-35's frontal RCS (0.0025 m²) at ≈ 27 km, ahead of the F-35's 15 km IRST — documented as
    real-but-modest.
  - **Seed sweep** (criterion 3): 30 seeds × ModernBattle 12v12 × 20 000 ticks through the terminal
    binary. Blue/Red kill ratio 1.5–7 (mean 3.9, n=10 where both scored); the asymmetry is
    roster-driven (Blue's six stealth jets — F-22/F-35C/F-35A, RCS 0.01–0.03 — are seen by Red's
    radars at ~30–40% of nominal range, while Red's conventional jets are seen at full range), with
    both sides launching comparably (3389 vs 3277).
  - **Determinism + performance** (criterion 4): two separate processes, same seed → byte-identical
    TacView export and events CSV (SHA-256 match); full suite 713/713 green including the seven Slow
    canaries; the 100-aircraft benchmark runs ≈ 6–7 ms/tick against its 15 ms/tick budget.

- [x] **T2.5(d) — Retire the fixed-duration profiles, aspect-aware defense, and the regression
      battles** (2026-11-30). The fourth and final sub-part of T2.5 (roadmap task 10, split a–d),
      completing Tier 2. The roadmap's last requirement — "retire or parameterize the fixed-duration
      profiles" — is resolved by **retirement**: the profile bodies in `Maneuvers` (the 24
      per-maneuver command generators and their turn-rate helpers) became dead code in T2.5(c), when
      the pilot started flying the `BfmController`, and are deleted, leaving `Maneuvers` a pure
      metadata table. And the last behavioral gap in the closed loop — a chased pilot orbits
      forever, because the base engage (`NavigateTo(InterceptPoint)`) is aspect-blind — is closed by
      an **aspect-aware defense**, and the roadmap's three acceptance criteria are pinned by
      **regression battles**.
  - **Profile retirement**: `Maneuvers` keeps `ManeuverKind` (the 24 named CFMs — the labels for
    events/TacView), `ManeuverScope`, `ManeuverPurpose`, the `ControlCommands` struct, and per-kind
    `Duration`/`Scope`/`Purpose`. Deleted: the 24 profile bodies (the per-phase command generators),
    the `TurnDir`/`TurnRateFor` helpers, and the `MaxTurn` constant — all superseded by T2.5(b/c).
    The duration now exists only as a *safety cap* consumed by `BfmController.Durations`.
    `ManeuverTests` is rewritten metadata-only (61 → 16 tests; the profile-body tests retire with
    the bodies).
  - **`BfmController.DefenseTrigger(a, s)`** (new) — the reference is in our **rear hemisphere**
    (angle-off > ~99° — behind the beam, i.e. we are being chased) and within ~3 km (a guns/missile
    threat). Its complement with the offensive aim (reference ahead) partitions the geometry: a
    pilot is always either driving at the reference or breaking from it, never orbiting it.
  - **`BfmController.DefensiveManeuver(a, s)`** (new) — the energy-ordered defensive selection:
    energy-poor (`PsMargin < 0`) → FlatScissors below 3 km, else UnloadedExtension (extend first to
    regain energy); energy-rich → Break inside 1.5 km, else Scissors (the classic guns defense:
    trade energy for angle).
  - **Pilot wiring**: `DoEngage` runs the defense after the high-yo-yo check (gated on no active
    maneuver + visual range): a chased pilot runs the defensive maneuver against the contact instead
    of orbiting it. The decision is flagged *defensive* — the flag threads `StartManeuver` →
    `PendingDecision` → `BeginManeuver` → `StepManeuver` → `ShouldExit` — so the exit rule can tell
    an aircraft threat from an inbound missile.
  - **Scissors exit complement**: in a *mutual* scissors both aircraft turn, so the reference stays
    dead behind (the aspect asymptotes to 180°; the 90° swing-around exit is unreachable within the
    8 s safety cap — the run always ends on the clock, exactly the script-like behavior the roadmap
    forbids). The solo scissors family (scissors / flat / rolling / defensive spiral) therefore
    additionally ends when the defensive trigger no longer holds — the reference swings out of the
    rear hemisphere, or the range opens past 3 km: the pair separating is the honest resolution. The
    `defense` flag limits this to maneuvers started by the defensive trigger: a missile on the side
    (the evasion path) keeps the pure swing-around exit, so a just-behind-the-beam missile cannot
    end the turn after the 1 s minimum and make it flap.
  - **Regression battles** (`BfmRegressionTests`, 3 new) pin the roadmap's acceptance criteria at
    the *decision* level, each run through the full sim pipeline: (1) a faster fighter (480 vs 250
    m/s) directly behind a slower one **converts to a gun solution** — it reaches the guns envelope
    and fires (the same 50–1500 m / aspect < 0.55 gate as `FireGuns`, on the sensor estimate); (2) a
    slower but much higher fighter (250 m/s at 10 km vs 400 m/s at 3 km) **extends and re-engages**
    — it dives below 7 km, gains speed past 350 m/s, and enters Attack; (3) a chased, energy-rich
    fighter **runs a scissors that ends on its exit condition, before its safety cap** — geometry,
    not a script. The assertions are on BFM decisions, not kills: the projectile gun model predates
    T2.5 (last touched by T2.3(a)) and is not lethal enough at orbit ranges to end a guns-only fight
    (a 3000 s tail-chase exhausts both magazines without a kill — the accuracy model never reaches
    the 50 hits a kill needs in the oscillating orbit). Tuning it is out of scope for T2.5 (canary
    risk); the criteria are about the BFM decisions.
  - **Tests**: `ManeuverTests` metadata-only (−45), `BfmRegressionTests` +3 — Core non-Slow 534 →
    492, full non-Slow suite 745 → 703.
  - **Verification**: `dotnet build` 0 warnings; all 703 non-Slow tests green; all 7 Slow
    full-battle canaries green — the ModernBattle canaries play out differently (a chased pilot now
    breaks/scissors/extends instead of orbiting, and mutual scissors are shorter) but every canary
    still resolves to a winner with the expected Fox/gun calls — no seed re-pick or constant tuning
    was needed.
  - **Docs**: `docs/architecture.md` — the maneuvers bullet (profiles retired, durations are safety
    caps, the defensive trigger and the exit complement) and the file map; `AGENTS.md` — the
    maneuver lines corrected to the metadata + controller shape.
  - **Next**: T2.5 complete — Tier 2 exit criteria (BVR outcomes correlate with launch geometry and
    energy; evasion/notching/chaff/IRST change the outcome through the model; a canonical BVR
    engagement produces a plausible kill-ratio band across seeds; full suite green, determinism hash
    unchanged, performance within benchmark) → Tier 3 (T3.1: pilot limits and skill).

- [x] **T2.5(c) — Closed loop: the pilot flies the controller, and maneuvers end on geometry, not a
      clock** (2026-11-30). The third sub-part of T2.5 (roadmap task 10, split a–d), and the first
      one that **changes battle behavior**: the controller from T2.5(b) is now what the pilot
      actually flies. A maneuver no longer runs its fixed-duration profile; `Pilot.StepManeuver`
      computes its commands each tick from the live `BfmState` (the reference position *and
      velocity* are re-queried every tick, the same per-tick pattern as the intercept point), and
      the maneuver ends when its exit condition — the geometry/energy that triggered it — no longer
      holds. The profile's old duration survives only as a safety cap, and a 1 s minimum commitment
      keeps a just-started maneuver from flapping (start → exit → re-start every tick) when its exit
      is already true at start.
  - **`BfmController.Durations(kind)`** (new) — `(MinDuration, MaxDuration)`: 1 s minimum; cap = the
    old profile duration, doubled for the energy family (a speed shed/gain can legitimately take
    longer than the old 5–6 s profile).
  - **`BfmController.ShouldExit(a, s, kind, side, start)`** (new) — the per-family exit rules
    (`start` = the `BfmState` at the maneuver's first tick): **energy** (yo-yos, pitchback,
    extension) end when the speed goal is met — the complement of the trigger that started them, so
    a finished maneuver is not re-started; **defensive turns** (break, guns defense, scissors
    family, splits, combat spread, Thach weave) end when the reference has swung ≥ 90° around own
    nose since start (the turn has paid off) — a break also ends once the range has opened by > 1.5
    km; **offensive aim** (guns passes, barrel roll, sandwich, pincer) end when the pass is flown
    through (< 500 m guns envelope) or the target has left the guns/missile solution (aim error >
    ~28°), where plain pursuit re-converges; **repositioning** (imelmann, split S, wingover, high-G
    barrel roll) end when own heading has turned ≥ 135°; the lag-displacement roll has no geometry
    exit (its duration cap ends it — a full 360° is what the profile time provides).
  - **`BfmController.HighYoYoTrigger(a, s)`** (new) — the DoEngage merge yo-yo's trigger, kept in
    exact lockstep with its exit: fast (> 0.8·MaxSpeed) *and* energy-rich (at/above the corner — an
    energy-poor jet must extend, not climb out) *and* the merge is aggressive (closing ≥ 250 m/s or
    still > 3 km). A gentle close at guns range is not an overshoot risk, so no yo-yo fires — and
    one that exits is never re-started.
  - **`BfmState.Heading`** (new field) — own heading at the snapshot, for the repositioning exit
    (how far the jet itself has turned).
  - **Law fixes** (so the closed loop matches what the profiles intended): `Aim` gains a
    `followElevation` flag — the sandwich flies a pure ±100 m/s high/low bias without
    elevation-following (the target's altitude must not pull both attackers to the same side);
    `BarrelRollAttack`'s roll defaults to the aspect side when the turn is zero (target dead ahead),
    matching the profile's convention.
  - **Pilot wiring**: `StepManeuver(reference, refVel, dt)`;
    `StartManeuver`/`BeginManeuver`/`PendingDecision`/`ClearManeuver` carry the reference's velocity
    estimate; new `Pilot.ManeuverReferenceVelocity` so a mate joining an element tactic flies the
    same (estimated) reference. Call sites pass the honest picture: DoEngage/DoAttack/DoThachWeave
    the contact's estimated velocity, DoEvade the MAW's inbound-missile velocity (zero until it
    converges), Reform the static slot (zero).
  - **Tests (8 new; Core 526 → 534, suite 737 → 745)**: `BfmControllerTests` — the per-family exits
    (the energy thresholds pinned against the trigger lines 472/413/195 m/s, the 90° swing for the
    defensive turns, the 1.5 km range-opening for the break, the guns-envelope/off-solution exits
    for the aim family, the 135° heading turn for repositioning) and the durations (1 s minimum, the
    energy family's doubled cap). `PilotTests` — a fast jet merging gently (closing 171 m/s at 2 km)
    does **not** yo-yo (the trigger is the exit's complement); and a slow jet (180 m/s above its
    ~158 m/s corner) whose low yo-yo exit is already true at start runs its 1 s minimum without
    flapping, then ends on geometry well before the 12 s cap. One existing assertion updated to the
    new energy-managed policy: an energy-rich jet does not crank during a guns attack (the
    afterburner is saved for the break).
  - **Verification**: `dotnet build` 0 warnings; all 745 non-Slow tests green; all 7 Slow
    full-battle canaries green — the ModernBattle canaries play out differently (the closed loop
    changes every maneuver trajectory: proportional turns instead of constant-max, exits on geometry
    instead of the clock) but every canary still resolves to a winner with the expected Fox/gun
    calls — no seed re-pick or constant tuning was needed.
  - **Docs**: `docs/architecture.md` — the maneuvers bullet is now present-tense: triggers fire on
    geometry/energy, exits end the maneuver, the profile duration is a safety cap.
  - **Next**: T2.5(d) — regression battles + tuning: the profile *bodies* in `Maneuvers` are now
    superseded (their durations are caps, their commands unused) — retire or parameterize them, and
    tune the laws against full battles.

- [x] **T2.5(b) — BfmController: pursuit/lead/lag, yo-yos, scissors — commands from the loop, not a
      clock** (2026-11-30). The second sub-part of T2.5 (roadmap task 10, split a–d). The open-loop
      profiles in `Maneuvers` fly their scripted shape on a timer — a "high yo-yo" climbs for 6 s
      whether or not the jet is actually too fast. Now a `BfmController` computes each maneuver's
      commands from the live `BfmState` (T2.5a), with **zero behavior change** (nothing is wired
      into the pilot yet, so every battle is bit-identical):
  - **`AI/BfmController`** (new) — a small set of guidance laws, each a pure function of the state:
    **Aim** (pursuit/lead/lag — a proportional turn toward the aim point, which is the reference led
    or lagged by the intercept angle `Atan2(cross-track, closing)`; a crossing reference gets the
    full ±90° lead, a fleeing one degrades to pure pursuit), **BreakAway** (a full-rate turn away
    from the threat, full power — a break spends energy to buy separation), **ScissorsTurn** (a hard
    sustained turn that trades energy for angle, part power — the bleed is the point), **YoYo** (a
    wings-level climb/dive energy conversion: up sheds speed at part power, down gains it with the
    afterburner), **Roll** (a 360° roll that displaces the reference's lag geometry), and
    **Reposition** (a 180° turn with a loop and a roll to upright). `Commands` maps all 23
    `ManeuverKind`s onto the laws — the kind stays the label for events/TacView; the commands come
    from the loop.
  - **Energy management**: the turn is proportional to the aim error and saturates at the pilot's
    max — the flight model then resolves it against the G limit, so a small error turns gently
    (bleeding less than a constant-max turn). The afterburner is lit only when the jet is at or
    below its corner state (`PsMargin < 0`): that regains energy and — through the flight model's
    excess-energy check — unlocks the instantaneous (harder) turn, while an energy-rich jet turns at
    the sustained rate and bleeds.
  - **`BfmState.CrossTrackRate`** (new field) — the signed horizontal rate at which the reference
    moves across the line of sight (+ = to its right): the missing input for the lead angle.
  - **Tests (14 new; Core 512 → 526, suite 723 → 737)**: new `BfmControllerTests` — the
    pursuit/lead/lag anchors (beam saturation, the proportional small-error turn, the 45°-crossing
    geometry where the three laws give 1.57 / max / −1.57 rad/s, and the fleeing → pure-pursuit
    degradation), the climb law (±150 saturation at 45°, the high-side bias), the energy-poor →
    afterburner policy, the per-kind mapping (yo-yos, break, scissors, high-side pass, Thach-weave
    roles), and determinism. `BfmStateTests` — the cross-track sign anchors (right +300 / left −300
    / head-on 0) and the vertical-line fallback to own's right vector.
  - **Verification**: `dotnet build` 0 warnings; all 737 non-Slow tests green; all 7 Slow
    full-battle canaries green — bit-identical by construction (nothing reads the controller yet).
  - **Docs**: `docs/architecture.md` — the maneuvers bullet documents the controller, and the "Where
    things live" table lists `AI/BfmController.cs`.
  - **Next**: T2.5(c) — wire the controller into the pilot: commands from the loop, fixed durations
    replaced by trigger/exit conditions on the state.

- [x] **T2.5(a) — BFM geometry/energy state: the closed loop gets its inputs** (2026-11-30). The
      first sub-part of T2.5 (roadmap task 10, split a–d). The 24 combat maneuvers are fixed timed
      profiles: "high yo-yo" fires on a timer regardless of whether the jet is actually too fast and
      too close. The closed loop needs its shared inputs first — a pure snapshot of the engagement
      geometry and energy — so this part adds them with **zero behavior change** (nothing reads the
      new state yet, so every battle is bit-identical):
  - **`Aircraft.CornerSpeed`** — the airspeed at which the jet can pull its full (damage-adjusted)
    max-G without stalling: `√(2·m·g·nMax / (ρ(h)·S·clMax))`, with `clMax = ClAlpha·StallAoA` — the
    same saturated lift curve the flight model already caps induced drag at. Above it a max-G turn
    is limited by energy (induced drag bleeds it); below it the wing cannot hold the load factor and
    the turn stalls out. It rises with altitude (thinner air) and scales with √(mass/wing-area).
  - **`AI/BfmState`** (new readonly struct) — a snapshot between an aircraft and a target
    *reference*: `Range`; signed `Aspect` (nose-based, +right — the turn geometry); 3D `AngleOff`
    (velocity vector vs line to target: 0 head-on, π/2 beam, π tail-chase — the classic BFM
    angle-off); signed `Elevation` (the climb geometry); `ClosingRate` (line-of-sight component of
    the relative velocity, + closing); `Ps = v²/2 + g·h`; `CornerSpeed`; and `PsMargin = ½(v² −
    v_corner²)` — the energy above the corner state (positive = free to spend on turns and yo-yos;
    negative = at/below the corner, must extend before it can turn hard).
  - **Honest sensing + determinism**: `BfmState.Of(self, targetPos, targetVel)` takes the caller's
    *estimates* (a sensor contact's or a MAW's position/velocity) — never truth; it is a pure
    function of its inputs (no RNG, no sim access), so it is deterministic and unit-testable in
    isolation.
  - **Tests (15 new; Core 497 → 512, suite 708 → 723)**: new `BfmStateTests` — the angle-off anchors
    (head-on 0 / beam π/2 / tail-chase π, and the 3D version: a target 45° above the beam is at 45°
    angle-off despite zero aspect); the aspect/elevation signs; the closing-rate convention (closing
    +600 / matching 0 / fleeing −200) and the line-of-sight pin (a crossing pair has zero range rate
    despite 600 m/s total relative speed); Ps anchors + monotonicity in speed and altitude; the
    corner-speed formula (≈ 117 m/s for the conventional test airframe at sea level), its altitude
    scaling, and its √(m/S) scaling; the PsMargin sign and its purely-kinetic form (no g·h term);
    the estimates-not-truth contract; and determinism.
  - **Verification**: `dotnet build` 0 warnings; all 723 non-Slow tests green; all 7 Slow
    full-battle canaries green — bit-identical by construction (nothing reads the new state yet).
  - **Docs**: `docs/architecture.md` — the maneuvers bullet documents the BFM state, and the "Where
    things live" table lists `AI/BfmState.cs` (and corrects the stale profile count, 21 → 24).
  - **Next**: T2.5(b) — the `BfmController` that turns this state into pursuit/lead/lag turn + climb
    commands.

- [x] **T2.4(b) — Emission control: a stealth jet flies silent, and is absent from the enemy's RWR
      until it commits** (2026-11-29). The second sub-part of T2.4 (roadmap task 9), completing it.
      Before this, every aircraft's radar was on at all times, so every jet was permanently visible
      to the enemy's RWR — a stealth airframe was *hard to see* (RCS, T2.3) but never *silent*. Now
      a true-stealth airframe (`AircraftModel.Stealth` — exactly the four low-observable types:
      F-22, F-35C, F-35A, J-20) flies under **emission control**: its pilot keeps the radar **off**
      (silent running) except while in `Attack`, when it turns it on to get a fire-control fix and
      launch. The runtime state is `Aircraft.RadarOn`, set by the pilot each tick; the sensors, the
      RWR picture, and the jammer gate read it with a one-tick lag (they run earlier in the tick),
      the same deliberate-lag pattern as the jammer read. The roadmap's three acceptance criteria
      are pinned by tests: (1) an F-22 with its radar off is **absent from the enemy's RWR** but
      still IRST-detectable (the T2.4(a) sensor); (2) the moment it turns the radar on, the **RWR
      alerts**; (3) a **silent intercept** still receives its allies' tracks over the data link (the
      datalink is independent of its own radar). Two further properties: the jammer **respects
      emission control** (a silent stealth jet keeps its jammer dark — jamming is an active
      emission, and a pilot who went silent does not switch on a louder transmitter; the one
      exception is an inbound missile, where self-protection beats stealth), and the **launch stays
      strict** — a stealth jet may *enter* `Attack` on a fresh passive (IRST) picture, but it
      *fires* only on a live radar/IR/visual fix: it enters Attack, turns the radar on, and launches
      on the next tick. Silent until launch. For non-stealth airframes every new term is a no-op
      (their radar is always on), so their behaviour is exactly the pre-T2.4 one.
  - **Core**: `AircraftModel.Stealth` (bool, default false) + the loader field/`ToModel` mapping/doc
    example; `Aircraft.RadarOn` (bool, default true) — the runtime transmission state;
    `Pilot.Update` sets it (a dead/landed jet stops transmitting; otherwise `!Model.Stealth || State
    == Attack`) and `Pilot.InEnvelope`'s quality gate is relaxed for stealth airframes only (a
    fresh, non-coasted contact counts for the Attack *decision* — without this a silent jet holding
    only an IRST picture could never enter Attack on a BVR target, a deadlock: silent ⇒ no radar fix
    ⇒ never launch-worthy ⇒ never Attack ⇒ never turns the radar on; the actual launch in
    `WeaponsSystem.TryLaunchMissile` keeps the full quality gate). `SensorSystem` — a radar-off
    aircraft makes no radar fixes (effective range 0) and reports `RadarState.Off`; its passive
    sensors are unaffected. `BuildRwrPictures` skips a radar-off aircraft entirely (a radar that is
    off emits nothing — the skip also drops its *coasted* radar contacts, which would otherwise keep
    the target's RWR alerting for the 3 s coast window after the radar went quiet).
    `ElectronicWarfareSuite`'s jammer gate gains the `(RadarOn || InboundMissile != null)` term.
  - **Data** (`data/aircraft/*.json`): `"stealth": true` in exactly the four true-stealth files
    (f22, f35c, f35a, j20); the other 30 types (including the semi-stealth Rafale / Gripen / J-10C —
    shaped but not low-observable, and the Fencer) keep the default `false`.
  - **Tests (13 new; Core 484 → 497, suite 695 → 708)**: `SensorSystemTests` — a radar-off aircraft
    makes no radar fixes and reports `RadarState.Off` (switching it back on restores the track); a
    radar-off aircraft still sees through visual and IRST (silencing the radar is not blinding); a
    silent aircraft does not appear on the target's RWR (and does once the radar is on); a coasted
    radar contact drops from the RWR immediately when the radar goes off (not after the coast
    window). `ElectronicWarfareTests` — a silent stealth jet does not jam on a RWR alert alone, jams
    when a missile is inbound (the self-protection exception), and a non-stealth jet's jamming is
    unchanged. `PilotTests` — a stealth pilot enters Attack on a fresh passive IRST contact (the
    deadlock breaker) and turns the radar on but does not fire on the passive picture; a non-stealth
    pilot does not attack on the same picture (the relaxation is stealth-only); a coasted contact
    never counts even for stealth; the end-to-end silent intercept (silent ⇒ absent from the RWR ⇒
    enters Attack on the IRST ⇒ radar on ⇒ fires on the live fix ⇒ RWR alerts); and the silent jet
    still receives its mate's radar track over the data link (the target's RWR sees the mate, not
    the silent jet). `AircraftDataTests` — exactly the four true-stealth airframes declare the flag
    (the other 30 do not). `JsonLoadingTests` — the field round-trips and defaults to false when
    omitted.
  - **Verification**: `dotnet build` 0 warnings; all 708 non-Slow tests green; all 7 Slow
    full-battle canaries green — the Skirmish/WWII/ColdWar canaries are unaffected by construction
    (none of their airframes is stealth-flagged, so `RadarOn` is always true and the RNG stream is
    bit-identical); the ModernBattle canaries play out differently (the four stealth airframes now
    fly silent and turn the radar on only in Attack) but every canary still resolves to a winner
    with the expected Fox/gun calls — no seed re-pick or constant tuning was needed.
  - **Docs**: `docs/adding-content.md` — the schema documents `stealth`, the example and realism
    guidance cover when to set it (the four true-stealth designs only), and a new "Emission control
    (how `stealth` is used)" section explains the five effects (no radar fixes, absent from the RWR,
    jammer dark, strict launch, datalink unaffected). `docs/architecture.md` — the tick table notes
    the emission-control effect in the sensor, RWR, EW, and pilot steps, and the honest-sensing
    section gains an "Emission control" paragraph.
  - **T2.4 complete**: IRST (a) + emission control (b). A stealth airframe is now both *hard to see*
    (aspect-dependent RCS, T2.3) and *silent* (this part), while the passive IRST is the sensor that
    sees through both — the roadmap's stealth-detection triangle.

- [x] **T2.4(a) — IRST: a passive infrared search that sees through stealth** (2026-11-29). The
      first sub-part of T2.4 (roadmap task 9). Before this, the only sensors that ignore stealth
      were the short-range visual (6 km) and IR-lock (~4 km) — a stealth airframe beyond those
      ranges was simply *nowhere* in the enemy's picture. Now every modern airframe carries an
      **IRST** (infrared search and track): a passive, medium-range sensor that detects the engine
      exhaust plume. Its range depends on the target's **aspect** (the plume points astern, so the
      rear is hottest: × 1.0 rear, × 0.7 side, × 0.4 nose-on — the mirror image of stealth shaping),
      **altitude** (a near-ground target blends into the warm ground background: × 0.6 at the
      surface, ≈ 1 above ~10 km), and **weather** (clouds/rain absorb IR: × 1 clear, × 0.1 in a full
      storm) — and on **nothing else**: no RCS term, so stealth is fully visible to it. Three
      honest-sensing properties are pinned by tests: IRST is line-of-sight (terrain blocks it), it
      reports a noisy estimate (no god-view; coarser than radar — 150 m + 2%/km), and — being
      passive — it **never appears on the target's RWR**. An IRST contact is also **not
      launch-worthy** (`Contact.IsLaunchWorthy` excludes it): it is an awareness picture, not a
      fire-control solution — the pilot uses it to find and track a target, then launches on its
      radar/IR/visual fix. Where both radar and IRST reach the same target, the radar contact wins
      the per-target best (quality 0.6–1.0 vs 0.5–0.8), so IRST fills the gaps (stealth, jamming,
      beyond radar range) rather than displacing the primary sensor.
  - **Core**: new `SensorType.InfraredSearch`; `AircraftModel.IrstRange` (0 = no IRST) + the loader
    field/`ToModel` mapping/doc example; new `IrPhysics` helper (`AspectFactor`, `AltitudeFactor`)
    in `Sensors/` alongside `RadarPhysics`; `Weather.IrFactor`; `SensorSystem` — the coarse
    pre-filter gains the IRST range, and the IRST block is appended after the IR-lock block in the
    fixed sensor order (the aspect/altitude factors are properties of the *target*, like RCS: true
    geometry in, honest noisy estimate out). `Contact.IsLaunchWorthy` now excludes IRST.
  - **Data** (`data/aircraft/*.json`): all seventeen modern airframes declare `irstRange` (10–18 km,
    public approximations: F-22 18 km, F-35C/A/Typhoon/Rafale/J-20/MiG-31/Su-34 15 km,
    F-15EX/F-16/F/A-18F/J-10C/Su-35S/Su-30SM 12 km, Gripen/MiG-29/MiG-35 10 km). The pre-IRST eras
    (WWII props, early cold-war jets) and the fictional Fencer keep the default 0 — no IRST fitted.
  - **Tests (20 new; Core 464 → 484, suite 675 → 695)**: new `IrPhysicsTests` — the aspect
    anchors/symmetry/monotonicity (front → rear only heats up) and the altitude factor (0.6 at the
    surface, > 0.98 by 10 km, monotonic, negative-AGL clamp). `SensorSystemTests` — an IRST-only
    observer sees a target radar cannot reach; stealth and conventional targets at the same geometry
    are seen equally (the radar sees only the conventional one); the rear of a target is seen but
    not its front; clouds/rain and near-ground altitude each shrink the range; a radar contact wins
    the per-target best where both reach; the IRST estimate is noisy but bounded (no god-view); an
    IRST detection does not trip the target's RWR; terrain masks the IRST like it masks radar; an
    IRST track is never launch-worthy. `WeatherTests` — `IrFactor` anchors (1 clear, 0.16 storm, 0.1
    floor) + time-invariance/variation. `JsonLoadingTests` — the field round-trips, defaults to 0
    when omitted, and every shipped file is range-checked (0–25 km). `AircraftDataTests` — the
    seventeen modern IRST ranges are pinned (and sit in the plausible 10–18 km band); exactly the
    other 17 types declare 0.
  - **Verification**: `dotnet build` 0 warnings; all 695 non-Slow tests green; all 7 Slow
    full-battle canaries green — no constant tuning was needed. The Skirmish/WWII/ColdWar canaries
    are unaffected by construction (no IRST fitted on those airframes — the RNG stream is
    bit-identical); the ModernBattle canaries play out differently (the IRST block adds fixed-order
    RNG draws wherever an IRST reaches a target, and the extra detection changes the fight) but
    every canary still resolves to a winner with the expected Fox/gun calls.
  - **Docs**: `docs/adding-content.md` — the schema documents `irstRange`, the realism guidance
    covers when to set it (all modern fighters; pre-IRST eras are 0), and a new "IRST (how detection
    uses it)" section explains the three factors and the RWR/launch-worthiness behavior.
    `docs/architecture.md`'s tick table lists the IRST among the air sensors.
  - **T2.4(b)** (see below): emission control — a stealth airframe keeps its radar silent until it
    commits to an attack, so it never appears on the enemy's RWR; the IRST from this part is what
    lets it (and the enemy) find each other silently.

- [x] **T2.3(c) — Aspect data for the seven stealth/semi-stealth types + validation** (2026-11-29).
      The final sub-part of T2.3: the model and the sensors are in place (a, b), now the data uses
      them. The seven shipped stealth/semi-stealth airframes declare `rcsFront`/`rcsSide`/`rcsRear`
      (relative, 1.0 = conventional): **true stealth** — F-22 (0.0025/0.025/0.02), F-35C
      (0.0025/0.075/0.025), F-35A (0.002/0.07/0.02), J-20 (0.005/0.05/0.04): nose-on is an order of
      magnitude smaller than broadside; **semi-stealth** — Rafale (0.05/0.2/0.15), Gripen
      (0.25/0.6/0.5), J-10C (0.25/0.6/0.5): a few times. The other 27 types (and the fictional
      Fencer) keep the scalar fallback: a conventional airframe's RCS is roughly aspect-independent,
      so their behavior is exactly the pre-T2.3 behavior.
  - **Validation (2 new tests, Core 462 → 464)**: `AircraftDataTests` —
    `Stealth_Types_Are_Smaller_Nose_On_Than_Broadside` pins the seven aspect sets and checks the
    roadmap's "stealth front aspect ≪ side aspect" (front < side for all seven; ≥ 5× smaller for the
    true-stealth quartet); `Conventional_Types_Keep_The_Scalar_From_Every_Aspect` pins that exactly
    the other 27 types fall back to the scalar from every aspect (a dropped or drifted field fails
    the gate).
  - **Verification**: `dotnet build` 0 warnings; all 671 non-Slow tests green; all 7 Slow
    full-battle canaries green — the aspect data changes the ModernBattle detection dynamics (the
    F-22/F-35/J-20 are now much harder to see nose-on) but every full-battle canary still resolves.
  - **Docs**: `docs/adding-content.md` — the aspect section lists the seven aspect-bearing types and
    the clutter/MTI terms, so a new stealth type knows to declare the three fields (and a
    conventional one knows to omit them).
  - **T2.3 complete**: aspect-dependent RCS (a) + Doppler notch/clutter (b) + aspect data (c). The
    BVR-geometry driver from the roadmap is in: a stealth airframe presents a very different
    cross-section nose-on than broadside, a crossing target escapes a look-down radar where a
    closing one is seen, and the seven real stealth/semi-stealth types carry the published aspect
    contrast.

- [x] **T2.3(b) — Doppler notch + low-altitude clutter: crossing targets escape look-down radars**
      (2026-11-29). The second sub-part of T2.3, and its main behavior change: before this, a
      radar's range depended only on RCS (and jamming/weather/terrain), so a target crossing the
      beam was seen exactly as well as one closing on it. Now two clutter/MTI terms shrink the
      detection range, both pure functions of the sensor-target geometry (no RNG — determinism
      preserved):
  - **Doppler notch**: a target whose radial (line-of-sight) velocity is within ±30 m/s of zero
    (roadmap: 30–60; the lower end) is crossing the beam, and the clutter/MTI processing that
    suppresses ground clutter rejects it. The **air radar** applies it look-down-gated (the target
    below the observer, so the beam passes through ground clutter): range × 0.25 (roadmap: 0.15–0.3;
    the midpoint). The **ground radar** applies it AGL-scaled — the notch factor *is* the clutter
    factor — because a ground radar's beam only passes through clutter when the target is close to
    the ground: a high crossing target (≈ 1 above ~1 km AGL) is still seen, a low one (× 0.4 at 30 m
    AGL) is cut.
  - **Ground clutter**: a range factor `1 − 0.7·e^(−AGL/200m)` (× 0.3 at the surface, ≈ 1 above ~1
    km AGL; the 200 m decay length is where the clutter contribution falls to 1/e), applied
    unconditionally by the target's AGL. The ground radar's existing hard `< 30 m AGL` gate (X3) is
    unchanged.
  - **Consumers**: new `RadarPhysics` helper (`NotchWidth`, `NotchFactor`, `InNotch`,
    `ClutterFactor`) in `Sensors/`, applied by `SensorSystem` (air radar) and `GroundSensorSystem`
    (ground radars + SAM fire-control radars). The radial velocity is the true line-of-sight
    component of the target's velocity — a physical property of the geometry, like the RCS aspect,
    not a measurement; the reported contact data (position, velocity, quality) is unchanged and
    stays honest.
  - **Tests (11 new, suite 662 → 669; Core 451 → 462)**: new `RadarPhysicsTests` — the notch
    boundary/symmetry, the clutter factor (0.3 at the surface, > 0.99 by 1 km, monotonic,
    negative-AGL clamp). `SensorSystemTests` — a notched low target escapes a look-down radar (15.1
    km > the 11.25 km notched range) while a hot target of the same RCS/range is seen; a crossing
    target at the observer's own altitude is *not* notched (pins the look-down gate); low-altitude
    clutter alone shrinks the air radar range (a 31 km target at 100 m AGL escapes; its 8 km AGL
    twin is seen). `GroundTests` — a notched low target escapes the ground radar (60 km > 46 km)
    while its hot twin is seen; a high crossing target is *not* notched (pins the AGL-scaled ground
    notch against a flat 0.25 cut).
  - **Verification**: `dotnet build` 0 warnings; all 669 non-Slow tests green; all 7 Slow
    full-battle canaries green — no constant tuning was needed (modern BVR at 8–12 km AGL is
    clutter-free; WWII/cold-war altitudes sit well above the 200 m clutter decay; close-in fights
    are decided by visual/IR, which the clutter and notch terms do not touch).

- [x] **T2.3(a) — Aspect-dependent RCS: radars see the target from its aspect, not a scalar**
      (2026-11-29). The first sub-part of T2.3. RCS was one scalar, so a stealth airframe shrank
      radar range by the same factor from every direction — a stealth plane was equally invisible
      nose-on and broadside, which is not how stealth works. Now `AircraftModel` carries
      `RcsFront`/`RcsSide`/`RcsRear`, and `RcsAt(aspect)` interpolates linearly between the three
      anchors (front 0°, side 90°, rear 180° off the nose). The air sensor, the ground sensor, and
      the LockLoss analysis compute the angle between the target's nose and the line from the target
      to the radar and read `RcsAt` — a stealth airframe is now detected much closer nose-on than
      broadside (the ¼-power law turns a ~30× RCS contrast into a ~1.8× range contrast). **No data
      changes in this part:** the loader fills unset aspect values with the nominal scalar `rcs`, so
      all 34 shipped types keep exactly their old behavior (detection is bit-identical — an
      all-equal anchor set interpolates to the scalar for every aspect) — this commit is a pure
      feature addition. The aspect uses the target's true geometry: like the jammer read, RCS is a
      physical property of the target, not a measurement; what is *reported* (the noisy position)
      stays honest. No new RNG draws — determinism preserved.
  - **`AircraftModel`** (`Aircraft/AircraftModel.cs`): new `RcsFront`/`RcsSide`/`RcsRear` (0 = not
    set) + `RcsAt(aspect)` — linear interpolation between the anchors, symmetric left/right, clamped
    ≥ 0 (invalid data cannot make the ¼-power scale NaN, X7), falling back to the nominal `Rcs` when
    no aspect values are set.
  - **`AircraftModelLoader`** (`Aircraft/AircraftModelLoader.cs`): `rcsFront`/`rcsSide`/`rcsRear`
    added to the JSON schema (each optional, falling back to `rcs`) + the doc example.
  - **Consumers**: `SensorSystem` (air radar), `GroundSensorSystem` (ground radars + SAM
    fire-control), and `WeaponsSystem.RecordLockLoss` (the LockLoss CSV now records the aspect-based
    value) all read `RcsAt(aspect)` instead of the scalar.
  - **Tests (9 new, suite 653 → 662; Core 442 → 451)**: new `RcsTests` — the three anchors,
    left/right symmetry, linear interpolation between anchors, the stealth front < side ordering,
    the scalar fallback, and the negative-value clamp. `SensorSystemTests` — a stealth target at 15
    km is detected broadside (23.5 km shrunken range) but not nose-on (10.1 km). `GroundTests` — the
    same contrast for a ground radar. `JsonLoadingTests` — the aspect round-trip (an omitted aspect
    falls back to the scalar) + the shipped-file plausibility loop now asserts all three aspect
    values are positive and ≤ 10.
  - **Verification**: `dotnet build` 0 warnings; all 662 non-Slow tests green; all 7 Slow
    full-battle canaries green (unaffected by construction — no shipped data changed).
  - **Docs**: `docs/adding-content.md` — the schema documents the three aspect fields, the realism
    guidance covers when to set them (stealth/semi-stealth types; conventional types omit them), and
    a new section explains how detection uses the aspect.

- [x] **T2.2(c) — Pk-band calibration: the target's defensive effort enters the Pk, and every
      missile gets a calibrated lethal radius** (2026-11-29). The final sub-part of T2.2. The
      terminal Pk now also scales by the target's **peak load factor** since launch —
      `exp(−0.14·max(0, g−2))` (1.0 at ≤ 2 g, 0.57 at 6 g, 0.38 at 9 g) — and all 24 shipped
      missiles are calibrated to `pk = 0.95` (a warhead that detonates against the airframe is a
      near-certain kill) with a per-missile `lethalRadius`. This is the demoted `EvasionFactor`
      (deleted in T2.2(a), which returned 1.0 for every radar missile): a hard-maneuvering target is
      a harder kill *even when the miss distance barely widens*, because a radar seeker's CA track
      follows a smooth turn well. The Pk is now monotonic in **both** the miss distance and the
      target's g, as the roadmap requires; a 0 m miss is a near-certain kill (0.95) and a 25 m miss
      with a 15 m lethal radius is a miss (0.25).
  - **`Missile`** (`Weapons/Missile.cs`): new `TargetG` — the peak load factor the target has pulled
    since launch (1.0 until a live target is observed). The four built-ins get `pk = 0.95` + a
    `LethalRadius` (4.8/10/8.8/15 m) mirroring their data files, so the built-in and JSON paths
    agree.
  - **`WeaponsSystem`** (`Weapons/WeaponsSystem.cs`): `StepMissiles` tracks the peak every tick
    while the target is alive (`max(current, min(10, target.LoadFactor))` — the 10 g cap is a safety
    margin; the flight model's bank rate-limit keeps a real aircraft at or below its structural
    limit). `TerminalPk` multiplies in the g-factor. **Why the peak, not the g at the fuze:** a
    pilot's defensive burst (a 2–3 s break/scissors) usually *ends before the intercept* — at fuze
    time the target is often flying straight again, so the instantaneous g would read ~1 g and see
    no evasion at all; a short endgame window has the same problem, less of it. The peak captures
    the defensive effort wherever it happened, and cannot be gamed by a sub-second spike (the flight
    model rate-limits bank, so the peak is always a sustained pull). No new RNG draw — the Pk is a
    pure function of fuze-time state, so the determinism contract is untouched.
  - **Data** (`data/missiles/*.json`, all 24): `pk = 0.95` + a calibrated `lethalRadius`. The radius
    is derived from the seeker's measured behavior: `L = d_s·√(Pk_m/(0.95−Pk_m))`, where `d_s` is
    the miss distance a tail-chase shot at a fleeing 300 m/s target measures and `Pk_m` the roadmap
    band's non-maneuvering Pk — this preserves the measured Pk at the measured miss distance while
    giving the warhead a physically sensible radius. Missiles whose seeker never converged in the
    test (0 m) get a physical warhead radius (15 m modern BVR / 10 m SARH). Every `L` fits inside
    its proximity fuse (no caps needed). Band overrides: AIM-120D `L = 15.2` (→ 0.85 vs
    non-maneuvering, 0.32 at a 9 g peak — both in the roadmap bands 0.7–0.9 / 0.2–0.4) and AIM-9X `L
    = 3.0` (→ 0.70 from the rear, in the 0.6–0.8 band).
  - **Tests (9 new, suite 644 → 653; Core 433 → 442)**: new `PkModelTests` — the four roadmap
    acceptance criteria (a 0 m miss ≈ 0.95; monotonic in the miss distance; monotonic in the
    target's g; a 25 m miss with a 15 m lethal radius < 0.5), the three calibrated bands (hard-coded
    on the measured miss distances: AIM-120D 5.2 m at 1 g → 0.7–0.9, at 9 g → 0.2–0.4; AIM-9X 2.5 m
    rear → 0.6–0.8), and the peak-g tracking in `StepMissiles` (a 3 s 9 g burst is remembered after
    the target flies straight; a degenerate ~57 g bank is capped at 10). `JsonLoadingTests` — the
    plausibility loop now asserts `pk ∈ [0.9, 1.0]` (the new calibration) and that every shipped
    missile declares a lethal radius ≤ the fuze radius. Two T2.2(a) tests updated for the new
    built-ins (the 70%-default test uses a type that declares no radius; the monotonicity sweep
    de-duplicates its distances).
  - **Verification**: `dotnet build` 0 warnings; all 653 non-Slow tests green; all 7 Slow
    full-battle canaries green (the higher lethality did not break the gun-call / Fox-call canaries
    — no seed re-pick needed).
  - **Docs**: `docs/adding-content.md` — the Terminal Pk section documents the full formula, the
    peak-g rationale, the calibration method, and the calibrated bands; the schema rows, the
    example, and the "What guards it" section are updated.
  - **Watch-outs (for later)**: (1) the g-sensitivity (0.14 per g above 2 g) is a single **global**
    constant in v1 — if a specific missile's band drifts, make it (or the 2 g threshold) a
    per-missile parameter; (2) the two loss terms are tuned **together**, not independently — for a
    radar missile the g-factor carries the band (the CA track follows a smooth turn, so the miss
    distance barely widens), for an IR missile both act (the seeker lags, so the geometry widens and
    the g-factor drops); (3) in a compressed engagement where the target turns 9 g for the *entire*
    terminal phase, both terms act at once and the Pk drops below the band — a harsher case than the
    roadmap's burst, and a better one for the defender.

- [x] **T2.2(b) — Geometry-based decoys: the burst success roll is a function of aspect, angle-off,
      and range** (2026-11-29). The countermeasure burst rolled a flat `0.30 + 0.45·skill`
      regardless of how the engagement was shaped, so a missile dead ahead at 900 m was as easy to
      decoy as one crossing your beam at 1 km. Now the probability is `0.55 × aspect × angle-off ×
      range × skill`: **aspect** — flares work best from *behind* (the seeker sees the bright flare
      ahead of the target's engines) and chaff best from *ahead* (the cloud sits between the seeker
      and the target), ×1.5 in the favorable hemisphere, ×0.5 in the other; **angle-off** — a
      head-on closing missile leaves the least time for the decoy to separate (×0.75), a crossing
      one gets no penalty; **range** — ×1.0 at ≥ 500 m, falling to 0 as the missile closes (less
      time for the seeker to re-lock); **skill** — a modest ×1.0…1.2 multiplier (a good pilot times
      the burst better, but geometry dominates). The aspect and range are read from the MAW's
      *estimated* position (honest sensing, X10); the angle-off from the missile's flight direction
      (its bearing-rate measurement). The one success roll stays where it was — no new RNG draws, so
      the determinism contract is preserved. The model is symmetric with T2.2(a): a tail-chase IR
      shot is a better kill *and* easier to decoy with flares, while a head-on IR shot is a poor
      kill and hard to decoy — the geometry sets both sides of the trade.
  - **`ElectronicWarfareSuite`** (`EW/ElectronicWarfareSuite.cs`): new `internal static
    DecoyProbability(missile, aircraft, mawEstimate)` (unit-testable via the existing
    `InternalsVisibleTo`); `DeployCountermeasures` rolls it instead of the flat formula. The 1 km
    deployment gate and the one-burst-per-missile rule are unchanged.
  - **Tests (6 new, suite 638 → 644; Core 427 → 433)**: `ElectronicWarfareTests` — IR decoys more
    easily from behind (×3 aspect ratio), radar from ahead (×3), the probability falls as the
    missile closes (×0.5 at 250 m vs 800 m), a closing missile is harder to decoy than a crossing
    one (×0.75), skill scales it ×1.2, and the result stays within [0, 1] across extreme geometries.
  - **Verification**: `dotnet build` 0 warnings; all 644 non-Slow tests green; all 7 Slow
    full-battle canaries green.
  - **Docs**: `docs/architecture.md`'s honest-sensing section documents the geometry-based decoy
    model.

- [x] **T2.2(a) — Miss-distance lethality: the terminal Pk is derived from geometry, not a coin
      flip** (2026-11-28). The terminal Pk was `Type.Pk × EvasionFactor × weather`, and
      `EvasionFactor` returned 1.0 for every radar missile, so geometry and energy never affected
      the kill. Now, at the swept fuse, the Pk is derived from the **miss distance** (the
      closest-approach distance `fuseDist` the code already computed) and the warhead's **lethal
      radius**: `Pk = Type.Pk × L²/(L² + d²) × weather`, plus a 1.25× rear-hemisphere factor for IR
      missiles (a tail-chase shot has a clear view of the target's high-IR-signature tail).
      `EvasionFactor` is **deleted**: a hard-maneuvering target now acts through the miss distance
      (T2.1 kinematics — a target that out-turns the missile widens it) and through track quality
      (T1.5), not a flat multiplier.
  - **`MissileType`** (`Weapons/Missile.cs`): new optional `LethalRadius` (m) +
    `EffectiveLethalRadius` (the declared value, else 70% of the proximity fuse radius, floored at 1
    m). `Pk` is now documented as the *maximum* Pk (at a 0 m miss).
  - **`MissileTypeLoader`** (`Weapons/MissileTypeLoader.cs`): `lethalRadius` added to the JSON
    schema (optional; 0 = derived from the fuze radius) + the doc example.
  - **`WeaponsSystem`** (`Weapons/WeaponsSystem.cs`): the terminal event now rolls `TerminalPk(m,
    target, fuseDist)` (made `internal` for unit tests, via the existing `InternalsVisibleTo`)
    instead of the old flat formula; `EvasionFactor` deleted. RNG usage is unchanged (one
    `NextDouble` per terminal event), so determinism is preserved.
  - **Tests (8 new, suite 630 → 638; Core 419 → 427)**: `WeaponsSystemTests` — Pk is monotonic in
    the miss distance; a 0 m miss yields exactly the base Pk; Pk is halved at one lethal radius; a
    25 m miss with a 15 m lethal radius is a miss (the roadmap acceptance case); a rear-aspect IR
    shot gets the 1.25× boost; radar missiles are aspect-insensitive; bad weather degrades the Pk;
    the `EffectiveLethalRadius` default. `JsonLoadingTests` — `lethalRadius` in the all-fields
    round-trip + a plausibility check (a declared lethal radius must not exceed the fuze radius).
  - **Verification**: `dotnet build` 0 warnings; all 638 non-Slow tests green; all 7 Slow
    full-battle canaries green.
  - **Docs**: `docs/adding-content.md` — the schema documents `lethalRadius`, a new "Terminal Pk
    (miss-distance lethality)" section explains the model, and the "What guards it" section is
    updated (including fixing a stale sentence that the energy fields are not range-checked — they
    have been since T2.1d).
  - **Note**: the per-missile `lethalRadius` values and the Pk-band calibration (AIM-120D 0.7–0.9 vs
    non-maneuvering, 0.2–0.4 vs hard-maneuvering; AIM-9X rear-aspect 0.6–0.8) landed in part (c)
    (2026-11-29).

- [x] **T2.1(d) — Per-missile data calibration: all 24 missile types get realistic energy values**
      (2026-11-28). Part (a) gave every missile a uniform, "plausible" energy profile (e.g. all
      modern radar at 160 kg / 0.03 m² / ClMax 3.0). Part (d) refines each of the 24 types to
      realistic per-missile values, in five commits by group: the modern IR (AIM-9X, MICA-IR,
      IRIS-T, ASRAAM, PL-10, R-73, R-35), the modern radar (AIM-120D, MICA-EM, Meteor, PL-15, R-33,
      R-77), the cold-war (AIM-4C, AIM-7, AIM-7B, AIM-9B, R-3, R-5, R-27), and the four generic
      archetypes (IR, ARH, SARH, SAM). For each: a real total mass (spread across the class, 72–290
      kg), a real frontal area from the real body diameter (0.021 m² for 165 mm, 0.032 m² for 203
      mm, 0.049 m² for 250 mm), a propellant fraction of ~30–55% of the total, and `clMax` 4.0 (a
      realistic available aero-g). Single-motor IR missiles lose their (unphysical) sustain phase;
      dual-pulse missiles (R-35, the radar types) keep it. The boost/sustain structure, design
      max-speed caps, `cd0`, and loft angles are unchanged — they define the per-missile speed
      profile and battle character. The ballistic coefficients (mass/area) stay in a realistic band,
      so the drag behaviour is preserved.
  - **Verification**: `dotnet build` 0 warnings; all 630 non-Slow tests green; all 7 Slow
    full-battle canaries green after every group (the battle character is intact); the scale
    benchmark stays within its budget.
  - **Docs**: `docs/adding-content.md` — the missile example now uses realistic calibrated values,
    and a note tells contributors to start a new missile from a real spec sheet (measure the
    diameter for `referenceArea`, take the total mass + propellant fraction, keep `clMax` near 4.0).

- [x] **T2.1(c) — Lofted launch profile + pilot post-launch tactics + the evade reflex**
      (2026-11-28). The long-range missiles fly a climb (loft) profile during boost, the pilot's
      post-launch tactics are realistic (crank to build energy, break hard at a pitbull, respect the
      F-pole), and the launch envelope models the target's evade reflex honestly (the T1.4 reaction
      gate). The per-missile calibration is part (d).
  - **Loft (c.1)**: `MissileType.LoftAngle` + `StepMissiles` apply a climb profile during boost for
    long shots (beyond half the max range) from a loft-capable type, trading speed for altitude so a
    lofted long shot out-ranges a direct one (the high-altitude coast is in thinner air). The five
    long-range types (Meteor, AIM-120D, PL-15, R-33, R-77) get a 0.6 rad loft in their JSON.
  - **Pilot tactics (c.2)** (`AI/Pilot.cs`): after a launch the pilot cranks (afterburner) for a
    fixed window to build the speed to out-run a counter-attack; it breaks hard when a pitbull
    missile is active (a pitbull is committed to a fixed point and cannot re-aim, so the pilot turns
    away rather than the usual defensive maneuver); and it respects the F-pole — when the MAW shows
    a missile that can out-turn the pilot, it escapes with energy (a low yo-yo, or an unloaded
    extension below 3000 m) instead of a futile turn.
  - **AeroG unit fix** (`Weapons/MissileKinematics.cs`): `AeroG` returned the available aero g in
    m/s² but both call sites (the `Steer` clamp and the F-pole) compared it against `MaxTurnG` in g,
    so the aero-g limit was a silent no-op (the missile always got full design g) and the F-pole
    fired on almost every evade. `AeroG` now returns a load factor in g (`q·S·ClMax/(m·g₀)`), making
    the missile's turn authority and the pilot's F-pole consistent. This resolves the
    `Projectiles_Are_Removed` canary failure.
  - **Evade reflex (c.3)** (`Weapons/MissileKinematics.cs`): the no-escape range now models the T1.4
    evade reflex honestly — the target flies straight on its current heading for the reflex (a
    representative 0.5 s, the median of the skill-scaled 0.25–0.75 s; the launcher does not know the
    target's skill), then breaks to flee radially at its full speed. A shot whose fly-out is shorter
    than the reflex is effectively unavoidable; a target already fleeing radially (a tail-chase)
    keeps running, so the reflex is a no-op for it. The pilot's `InEnvelope` and the fire gate both
    pass the target's estimated airspeed + the reflex, so they agree.
  - **Tests**: `MissileKinematicsTests` — the no-escape range for a crossing target (it escapes
    after the reflex), a tail-chase is unaffected by the reflex, and a faster crossing target
    shrinks the range more. `PilotTests` — the post-launch crank, the pitbull break, and the F-pole
    (a pilot that cannot out-turn the missile escapes with energy; one that can uses the usual
    defensive maneuver). `WeaponsSystemTests` — a lofted long shot out-ranges a direct one.
  - **Verification**: `dotnet build` 0 warnings; all 630 non-Slow tests green; all 7 Slow
    full-battle canaries green; the 100-aircraft scale benchmark stays within its budget.
  - **Docs**: `docs/architecture.md`'s launch-envelope section documents the loft + the evade
    reflex.

- [x] **T2.1(b) — Missile launch envelope: the fire gate and pilot tactics use the energy model**
      (2026-11-27). The launch gate fired on the scalar `LaunchRange`; now it fires on the
      *no-escape range* — the range within which the missile can still close on a fleeing target
      before it runs out of energy — estimated on the fly from the energy model (the same one that
      steps the live missile) as a function of launch altitude/speed, target altitude, and the
      target's radial velocity. The design `LaunchRange` is kept as a hard cap on top. Part (b) is
      the launch envelope; the loft profile and the pilot's launch tactics are part (c), and the
      per-missile calibration is part (d).
  - **`MissileKinematics`** (`Weapons/MissileKinematics.cs`): new launch-envelope section —
    `IntegrateFlight` (integrates the energy model over a straight, constant-path-angle flight; ends
    when the propellant is exhausted and the speed falls below the floor, or the time-of-flight cap)
    and `IterateFlight` (a few damped iterations to converge the path angle to the target altitude),
    plus the public `MaxRange(…, launchAltitude, launchSpeed, targetAltitude, weather)` and
    `NoEscapeRange(…, targetRadialSpeed, weather)`. The drag is evaluated at the *launch* altitude
    (a coarse gate: holding the air density fixed makes the gravity cost of climbing to a higher
    target dominate, so the range decreases with target altitude). The integration step is 0.5 s
    (coarser than the 0.1 s sim tick) and the angle iteration is capped at 4 — the estimate is a
    coarse gate called for every missile × contact every tick, so it trades a little accuracy for
    speed. No RNG — determinism preserved.
  - **`WeaponsSystem.TryLaunchMissile`** (`Weapons/WeaponsSystem.cs`): the fire gate is rewritten —
    the cheap checks first (range floor, a hard-cap pre-check, aspect, track quality), then the
    energy-model no-escape range: `maxLaunch = min(LaunchRange, max(0, rne)) · launchPct`, and the
    launch is refused if `dist > maxLaunch`. The hard-cap pre-check (`dist > LaunchRange`) skips the
    expensive integration for contacts beyond it (the usable range is ≤ `LaunchRange`, so the gate
    fails regardless). The missile inherits the launcher's velocity (`launchSpeed = type.Speed +
    launcher.Speed`), so a faster launch has a longer envelope. `TryLaunchSam` is unchanged (the
    roadmap names `TryLaunchMissile` only).
  - **`Pilot.InEnvelope`** (`AI/Pilot.cs`): the pilot's weapon selection uses the same
    `NoEscapeRange` estimate (a `_weather` reference, refreshed each tick, since `InEnvelope` has no
    `sim` parameter) with the same hard-cap pre-check, so the pilot's decision and the fire gate
    agree. The pilot's `LaunchRangePct` (launch aggressiveness) now scales the *whole* usable range
    (a behavior change: it previously scaled only `LaunchRange`).
  - **Tests (10 new, suite 612 → 622; Core 401 → 411)**: `MissileKinematicsTests` — the max range is
    positive and bounded, decreases with target altitude, increases with launch speed, and is
    deterministic; the no-escape range is less than the max range for a fleeing target, equals it
    for a non-fleeing one, decreases with the target's radial speed, and the legacy
    (no-energy-model) fallbacks. `WeaponsSystemTests` — a launch beyond the no-escape zone is
    rejected (the new gate), and the existing no-escape *physics* test is rewritten to spawn the
    missile directly (bypassing the gate) so it still asserts the flight physics.
  - **Verification**: `dotnet build` 0 warnings; all 622 non-Slow tests green; all 7 Slow
    full-battle canaries green; the 100-aircraft scale benchmark stays within its 15 ms/tick budget
    (the coarse integration step + capped angle iteration + the hard-cap pre-check keep the per-tick
    cost down).
  - **Docs**: `docs/architecture.md`'s data-driven + honest-sensing sections document the launch
    envelope; `docs/adding-content.md`'s `launchRange` row notes it is a hard cap on top of the
    no-escape range.

- [x] **T2.1(a) — Missile energy model: boost/sustain/coast kinematics** (2026-11-27). The missile's
      constant-speed / range-timer model is replaced by a physical energy model: mass flow, thrust,
      drag (with a Mach wave-drag factor), gravity, and an aero-g-limited turn, with a physical end
      condition (propellant exhausted + speed below a floor) instead of a range timer. Part (a) is
      kinematics only; the launch profile (loft), the pilot tactics, and the per-missile calibration
      are parts (b)/(c)/(d).
  - **`MissileType`** (`Weapons/Missile.cs`): ten new energy fields (`LaunchMass`, `PropellantMass`,
    `BoostThrust`, `BoostTime`, `SustainThrust`, `SustainTime`, `ReferenceArea`, `Cd0`, `ClMax`,
    `LoftAngle`) + a `TotalBurnTime` property. All default to 0 = "absent": a type without them
    falls back to the legacy constant-speed model. `Speed` is reinterpreted as the design *max*
    speed (a cap); the energy model computes the actual speed.
  - **`MissileKinematics`** (`Weapons/MissileKinematics.cs`, new): the pure energy model —
    `HasEnergyModel` (the gate), `MassAt` (linear mass flow), `PropellantExhausted`, `ThrustAt`
    (boost/sustain/coast), `SpeedOfSound` (ISA), `Drag` (dynamic pressure × area × Cd, with a Mach
    wave-drag factor + a lumped induced-drag term `K·cl²` bounded by `ClMax`), `AeroG`
    (`q·S·ClMax/m` — the physical F-pole limit), `StepSpeed` (integrates `dv/dt = (T−D)/m − g·sin
    γ`, caps at the design speed, preserves direction), and `IsExhausted` (propellant gone + speed <
    120 m/s floor). No RNG — determinism preserved.
  - **`WeaponsSystem`** (`Weapons/WeaponsSystem.cs`): `Steer` is now an instance method; the turn is
    capped by `min(MaxTurnG, AeroG)` (the air can only support so many g at this altitude) and the
    speed is preserved (the energy is integrated by `StepSpeed`, called after the guidance). The R6
    linear bleed is kept only for the legacy model. `StepMissiles` accumulates `Travelled` at the
    *actual* speed (not the design value — the L14 hack is gone for the energy model) and the end
    condition is `IsExhausted || Travelled > MaxRange` (the MaxRange is kept as a hard cap).
  - **`Missile.Fuel`**: now the propellant fraction (1 until the burn starts, 0 at burnout) for the
    energy model; the legacy range-budget fraction is kept for types without the fields.
  - **`MissileTypeLoader`** (`Weapons/MissileTypeLoader.cs`): the ten energy fields added to the
    JSON schema (all optional; 0 = legacy model) + the doc example updated.
  - **Data**: the four built-ins (`MissileTypes.Ir/Sarh/Arh/Sam`) and all 24 `data/missiles/*.json`
    files filled with plausible energy values (thrust scaled to each missile's design speed; the
    precise per-missile calibration is T2.1d).
  - **Tests (34 new, suite 578 → 612; Core 367 → 401)**: new `MissileKinematicsTests` — the gate,
    the mass flow, the propellant exhaustion, the thrust phases, the speed of sound, the drag
    (speed/load/Mach), the aero-g (altitude/speed), the speed integration
    (accelerate/decay/cap/direction/no-op), the end condition, and determinism. Three existing tests
    updated for the new semantics: `A_Missile_Bleeds_Energy…` (now tests the real induced-drag decay
    rate, stepped past burnout), `Decoyed_Arh_Reacquires…` (a real velocity so the missile is not
    "out of energy"), and `Missile_Fuel_Is_Remaining_Fraction` (propellant fraction, not range
    fraction).
  - **Verification**: `dotnet build` 0 warnings; all 612 non-Slow tests green; all 7 Slow
    full-battle canaries green (the energy model is stable — the missiles reach their design speed,
    decay after burnout, and the battles complete within the tick cap).
  - **Docs**: `docs/architecture.md`'s weapons section + `docs/adding-content.md`'s missile schema
    document the energy model.

- [x] **T1.5 — Gate launches on track quality** (2026-11-27). `Contact.Quality` was computed but
      barely used: a coasted (predicted), stale, or jammed track could still produce a launch,
      wasting a missile on a picture the sensor no longer holds. The launch gate now refuses to fire
      on a coasted or low-quality track, and the threshold scales with skill (better pilots shoot on
      worse tracks).
  - **`Contact`** (`Sensors/SensorSystem.cs`): new `IsCoasted` flag (set in both the air and ground
    `CoastTracks` — a coasted contact is a pure extrapolation of the last track, not a fresh fix),
    plus `IsLaunchWorthy(minQuality)` (a coasted track never is; a fresh IR/visual lock always is; a
    radar track must clear the bar) and `MinQualityForSkill(skill)` (0.55 at skill 0 → 0.35 at skill
    1, 0.45 at the default 0.5).
  - **`Pilot.InEnvelope`** + **`WeaponsSystem.TryLaunchMissile`**: both gate on
    `IsLaunchWorthy(MinQualityForSkill(skill))`, so the pilot's weapon selection and the fire gate
    agree (defense in depth). A coasted or jammed track no longer produces a launch.
  - **Tests (6 new, suite 579 → 585; Core 368 → 374)**: `SensorSystemTests` — a coasted track is
    never launch-worthy (even a high-quality one), a fresh radar track is launch-worthy above the
    bar but not below, a fresh IR/visual lock is always launch-worthy, and the threshold scales
    monotonically with skill; `WeaponsSystemTests` — a coasted contact does not launch but a fresh
    radar contact does, and a high-skill pilot launches on a 0.40-quality track that a low-skill one
    refuses.
  - **Docs**: `docs/architecture.md`'s honest-sensing section now describes the track-quality launch
    gate.
  - **Measured canary numbers (post-T1.5, five seeds each)**: Modern 400×400 ends in 9:42–59:29
    (7–45% of the 80k-tick cap, 14–17 kills) — a modest shift from T1.1 (9:42–53:51, 15–20 kills) as
    the gate withholds some shots on jammed / low-quality tracks (modern jets carry jammers).
    ColdWar 60×60 (19–36 min, 8–12 kills) and WWII 20×20 (11–13.5 min, 1–5 kills) are unchanged: the
    cold-war jets carry no jammers and fight at close range on fresh tracks, and the WWII props are
    guns-only, so the gate never blocks a launch there. All 7 Slow full-battle canaries green.
- [x] **T1.3 — Correct the data errors and add a plausibility gate** (2026-11-27). Several airframes
      were off by large factors (a MiG-15 with ~2× the real thrust and 55% too fast, a Zero 55% too
      fast), and the range checks only proved a value was *somewhere* sane — not close to the real
      airframe. The data is now corrected to published figures, and a plausibility gate compares
      every real airframe against a reference table so a large drift can't ship.
  - **Data** (`data/aircraft/*.json`, 13 files): the five cold-war jets corrected to real
    engine/airframe figures — MiG-15bis thrust 55→26.5 kN (VK-1) + maxSpeed 480→300 (Mach 0.92),
    F-86F thrust 60→26 kN (J47-GE-27) + maxSpeed 500→310 + mass 7500→6500, F-5E thrust 60→38 kN (the
    J85's real afterburner — the 60 kN was ~58% high), Su-15 mass 10000→8000, MiG-23ML mass
    10000→9000 (both were above real combat mass, skewing T/W and wing loading to the tolerance
    boundary). All eight WWII props get their real top speeds (Zero 230→148, Spitfire 230→182, P-51D
    250→195, Corsair 260→230, Yak-9 220→194, Bf 109 250→210, Fw 190 240→210, Bf 110 250→210) and a
    new `propeller: true` flag.
  - **`AircraftModel` / `AircraftModelLoader`**: new `Propeller` flag (parsed; the flight model
    treats props and jets the same until Tier 2's prop model branches on it). `ToModel()` now
    validates: a non-positive mass / wing area / thrust / speed is rejected with an
    `InvalidDataException` (the airframe would be non-physical); a stall speed at or above the max
    speed, or a non-positive ceiling, is reported via a new `AircraftModelLoader.Warning` hook
    (default `Console.Error`) but still loads.
  - **Tests (10 new, suite 569 → 579; Core 358 → 368)**: new `AircraftDataTests` — the plausibility
    gate (every non-exempt airframe within ±15% top speed / ±20% T/W / ±25% wing loading of a
    reference table of published figures, and the table must cover every non-exempt roster name so a
    new real type added without a reference fails), the era-not-inverted check (a MiG-15 does not
    out-accelerate an F-16; the fastest prop does not out-accelerate the slowest jet), the
    propeller-flag check (exactly the eight WWII props), and the loader sanity checks (4 reject
    cases, 2 warn cases, 1 silent case). `JsonLoadingTests`'s maxSpeed lower bound drops 200→100 m/s
    (the Zero is now 148).
  - **Docs**: `docs/adding-content.md`'s aircraft schema documents `propeller`; the "What guards it"
    section now describes the three layers (loader sanity checks, range checks, plausibility gate).
  - **Measured canary numbers (post-T1.3, five seeds each)**: ColdWar 60×60 ends in 19–36 min
    (14–27% of the 80k-tick cap, 8–12 kills); WWII 20×20 in 11–13.5 min (8–10%, 1–5 kills). Modern
    is unchanged (no modern airframe data was touched) — still 9:42–53:51 (7–40%, 15–20 kills). All
    7 Slow full-battle canaries green — the corrected data shifts balance but breaks no cap.
- [x] **T1.1 — Fix the map / weapon scale mismatch: era boxes sized to their weapons** (2026-11-27).
      `Era.Modern` was 40×40 km while the AIM-120D launches at 90 km (max 150 km) and the F-22's
      radar is 200 km — missiles that leave the box are deleted (`StepMissiles`), so the era's
      long-range weapons were unusable and BVR was fought in a phone booth. The era boxes are now
      sized to their weapons: **Modern 400×400 km** (not the roadmap's 200×200 — six of the nine
      shipped maps are already 400×400, and 400 km leaves the longest launch (110 km Meteor/PL-15)
      at 27% of the box, well under the 60% rule, and the longest radar (200 km) at 50%), **ColdWar
      60×60**, **WWII 20×20**.
  - **`BattleArea.cs`**: `SizeForEra` updated; new `ForEra(era, sizeOverride)` so a scenario can
    keep a smaller box than the era default.
  - **`Scenario.cs`**: `Skirmish` is decoupled from the era default — an explicit 40×40 WVR box (the
    Fencer's weapons are 8–18 km; zero behavior change). `EraBattle`/`WithArea` scale placements
    proportionally, so the built-in geometry (10%/90% corners) is preserved at any size.
  - **Terminal auto-fit** (`CommandHandler` + `IsoRenderer`): the view now auto-fits the live action
    each frame — centered on the bounding box of the live aircraft + missiles, zoom =
    `(w+d)/(bw+bd+altSpan)` clamped to the 1–16× manual range (frame-size independent), including
    altitude centering (`SetView` gains an optional `panZ`). Manual view keys (z/x/w/a/s/d) switch
    it off; a new `f` key re-enables it. This is what makes a 400 km battle watchable in the
    terminal.
  - **MapGen defaults follow the era** (`MapGenCli`): `--size` 40000 → 400000, `--cells` 40 → 80 (5
    km cells — the resolution of the six shipped real-world maps).
  - **`--scale` semantics shift**: it is a multiplier on the era default, so modern ×1 = 400 km and
    ×0.1 = 40 km (previously ×10 = 400 km). The web scale input is now `min="0.1" step="0.1"`.
  - **Tests (11 new, suite 558 → 569; Core 354 → 358, Terminal 99 → 106)**:
    `ScenarioValidationTests` — `Modern_Map_Fits_Its_Weapons` (the longest launch the battle can
    field ≤ 0.6× the box, the longest radar ≤ the box; fully data-driven over the deployed roster +
    the data catalog) + a three-era `Era_Box_Fits_Its_Missiles` Theory (modern 110 ≤ 240, cold war
    30 ≤ 36, WWII guns-only 0 ≤ 12); seven auto-fit tests (fit to the action, proportional zoom,
    missiles in the box, no-live fallback, manual keys disable, `f` re-enables).
  - **Docs**: README scenario bullets (skirmish 40×40 WVR / modern 400×400 BVR / wwii 20×20 /
    coldwar 60×60), GLOSSARY BVR line, `docs/adding-content.md` MapGen table, `BattleRunner` param
    docs, `BattleViewer` tooltip.
  - **Measured canary numbers (post-T1.2, five seeds each)**: Modern 400×400 ends in 9:42–53:51 sim
    time (7–40% of the 80k-tick cap, 15–20 kills); ColdWar 60×60 in 24–35 min (30–44%); WWII 20×20
    in ~11 min (~14%). All 7 Slow full-battle canaries green — the bigger box lengthens the merge
    but breaks no cap.
- [x] **T1.2 — Missile turn-rate units and values: guidance authority is a load-factor limit, not an
      angular rate** (2026-11-27). `MissileType.TurnRate` was documented and used as rad/s with
      values of 8–28 — at 850 m/s, 22 rad/s is ~1 900 g, so guidance authority was effectively
      infinite and kinematic evasion almost never worked. The values were load factors in g all
      along; the sim now treats them that way.
  - **`Missile.cs`**: `TurnRate` → `MaxTurnG` (maximum guidance load factor, g) + a new
    `MaxTurnRate(speed)` that converts it to an angular rate (ω = `MaxTurnG · g / speed`), so a fast
    missile turns through fewer degrees per second than a slow one at the same airframe limit. The
    four built-ins updated (IR 45 g, SARH 22 g, ARH 35 g, SAM 25 g).
  - **`MissileTypeLoader.cs`**: accepts `maxTurnG`; the legacy `turnRate` field is still read (as g
    — the unit its values were in) so old data files keep working; a missing/zero limit fails loudly
    (`InvalidDataException`) instead of producing a missile that cannot turn.
  - **`WeaponsSystem.Steer`**: the angle turned per tick is capped by `MaxTurnRate(speed) · dt` (a
    40 g missile at 850 m/s turns ~0.46 rad/s — physical control-surface authority), and
    `LoadFactor` is now the *achieved* g (≤ `MaxTurnG`), which the R6 energy bleed reads. The bleed
    is now gentle (a few percent of speed at a full-rate turn) rather than the ~50% the old ~1 900 g
    interpretation produced; the bounded linear form is kept until T2.1's real drag model.
  - **Data** (`data/missiles/*.json`, all 24 files): migrated to `maxTurnG` with plausible values —
    early IR/SARH 11–15 g, modern imaging-IR 50–60 g, modern ARH 35–40 g, SAM 25 g.
  - **Tests (4 new, suite 554 → 558; core 350 → 354)**: `JsonLoadingTests` — the legacy `turnRate`
    loads as g, a missing limit is rejected, and every shipped missile's implied turn rate at its
    design speed is physical (0.05–1.2 rad/s, never above 60 g); `WeaponsSystemTests` — a 7 g
    hard-turning target defeats a 15 g missile (closest approach > 100 m) but not a 50 g one (< 60
    m), the kinematic-evasion mechanism the old rad/s field had erased.
  - **Docs**: `docs/adding-content.md`'s missile schema now documents `maxTurnG` (with the
    legacy-field note); the R6 entry in `TODO.md` notes the bleed is now gentle.
  - **Expected outcome shift (the point of the task):** lethality drops until Tier 2 rebalances Pk
    (T2.2) — today's lethality was a dice roll, not kinematics. The smoke canaries assert
    kills/casualties, not exact scores, and all 7 Slow full-battle canaries stay green.
- [x] **T1.4 follow-ups — per-kind reaction scaling, a launch-cooldown rename, and the review's test
      gaps** (2026-11-27). Finishes the reaction gate (`f145f6b`) with the review's recommendations;
      suite 545 → 554 (Core 341 → 350), full suite green, 0 warnings.
  - **Per-kind reaction scaling** (`src/AirCombat.Core/AI/Pilot.cs`): `ReactionTime` (1–3 s from
    skill) now scales by decision kind — `Evade` 25% (0.25–0.75 s) and `SamBreak` 35% (0.35–1.05 s)
    are trained reflexes, everything else (attack entry/disengage, RTB, maneuver starts) uses the
    full value. A 1–3 s reaction to an inbound missile is 250–750 m of fly-out at 250 m/s closure —
    often inside the lethal envelope — and would have fought Tier 2's lethality calibration.
    `ArmGate` and `StartManeuver` both use the new `ReactionDelay(kind)`.
  - **Rename `_reaction` → `_launchCooldown`**: the old field was the missile launch cooldown
    (0.5–2.0 s, set after firing), not the decision gate — two different "reaction" concepts in one
    class.
  - **`Revalidate` hardening**: `StateChange` now requires `State == d.FromState && State !=
    d.ToState`, so a stale resume transition cannot apply after a direct `State =` assignment moved
    the pilot on.
  - **Comments for the two remaining ungated/ignored paths**: `DoAttack`'s lost-contact `State =
    Reform` is a forced transition (nothing left to attack, so waiting is meaningless);
    `StartManeuver` deliberately keeps a same-priority pending maneuver instead of re-arming it.
  - **Tests** (`tests/AirCombat.Core.Tests/PilotTests.cs`, 72 → 76): the four existing reaction
    tests now pin the short reflex delays (evade at 0.5 s with a 2 s `ReactionTime`, not 2 s; SAM
    break at 0.7 s) and four new ones cover a positive SAM break-away at the reflex delay, terrain
    safety firing on tick 1 at `ReactionTime = 3`, a pending evade preempting a pending RTB, and a
    gated combat spread starting only after the full delay.
  - **Docs**: `docs/architecture.md`'s reaction-delay paragraph now describes the per-kind scaling
    and the preemption order.

- [x] **Closed the three presentation/tooling test-coverage gaps (Q16–Q18) — the terminal game loop,
      the web viewer's SVG/zoom-pan, and the map generator's OpenTopoData retry** (2026-11-27). The
      sim core was well covered; the largest untested surfaces were the front-ends and the map tool.
      All three are now tested (suite 484 → 545; the sim core is untouched).
  - **Q16 — Terminal `Program.cs` + `Screen.cs`** (`src/AirCombat.Terminal` +
    `tests/AirCombat.Terminal.Tests`): 12 `Program.cs` methods made `internal static` (the two CSV
    writers, `CreateSim`, `ResolveWeather`/`ResolveMapPath`/`LocateDataSubDir`, `SafeInt`, `Fail`,
    `OpenDiagnostics`, `RunInteractive`, `PrintSummary`; `Main` + the scenario builders stay
    private). New `ProgramTests` (30) + `ScreenTests` (7) + an `AssemblyInfo.cs`
    (`CollectionBehavior(DisableTestParallelization)` — the tests redirect the global
    `Console.Out`/`Error`). `ReadKeyChar` is deliberately untested (it blocks). Terminal.Tests 62 →
    99.
  - **Q17 — Web `BattleViewer.razor` + `view.js`** (`src/AirCombat.Web` +
    `tests/AirCombat.Web.Tests`): extracted the razor's pure logic into two testable classes —
    `MapSvg` (the SVG string helpers: the dart/wreck shapes, the ground diamond + grid, the base
    placement, the scale bar, the callsign labels) and `MapView` (the zoom/pan state + the
    button-zoom / wheel-zoom-about-cursor / drag-pan / reset math) — the razor now delegates to
    them. New `MapSvgTests` (12) + `MapViewTests` (8, incl. the "the point under the cursor stays
    put" invariant). `view.js` is a thin browser-only DOM bridge (`getScreenCTM`/`matrixTransform`)
    that can't be unit-tested in xunit (no DOM); the zoom/pan *math* consuming its output is covered
    by `MapView` (documented in `view.js`). Web.Tests 48 → 68.
  - **Q18 — MapGen OpenTopoData retry** (`tools/AirCombat.MapGen` + `tests/AirCombat.MapGen.Tests`):
    the live fetch is skipped (it needs network), but the **retry logic** is now tested offline —
    `OpenTopoDataSource` takes an injectable `HttpClient` + retry base delay (defaults unchanged: 1
    s base, 2 s/4 s/8 s backoff), and 4 tests drive a fake `HttpMessageHandler` (429-then-200 = 3
    requests, 5xx-then-200 = 2, give-up after the max = 9 → `InvalidDataException`, other-4xx = 1 →
    `HttpRequestException`) with zero backoff. MapGen.Tests 33 → 37.
  - **Verification:** full 545-test suite green (0 warnings), including all 7 Slow full-battle
    canaries (the sim core is untouched — Q16/Q17/Q18 are presentation/tooling only).
- [x] **Realistic BFM gating — combat jets don't start Basic Fighter Maneuvers until WVR / after the
      merge, and the combat spread is a pre-engagement formation** (2026-11-27). Combat jets
      generally don't start BFM (close-in turns, rolls, pursuit) until they are within visual range
      and at an effective engagement distance; before the merge they fly a plain intercept, and the
      combat spread (the classic ~1-mile / 1,500-ft separation) is a *pre-engagement* formation. The
      sim was running BFM at BVR: the Engage high yo-yo fired at 8+ km (beyond visual range for
      every era), and the post-launch combat spread ran at any range (including right after a BVR
      ARH launch).
  - **WVR gate** (`AI/Pilot.cs`): new `InVisualRange(sim, contact)` — the pilot's own
    weather-adjusted visual range (`Model.VisualRange × Visibility × (1 − 0.5·Precipitation)`, the
    same formula the sensor uses; honest — the pilot knows its own eyes, never the target's; no
    RNG). Era visual ranges: WWII props 2.5 km, cold-war jets 5 km, modern jets 6 km.
  - **Engage** (`DoEngage`): the high yo-yo (excess-energy shed) is now gated on WVR — at BVR the
    pilot flies a plain intercept; the yo-yo only starts once the contact is inside visual range.
  - **Post-launch spread** (`DoAttack`): after a missile launch the spread is WVR-aware — at WVR the
    element runs a combat spread; at BVR (before the merge) it breaks away (solo) / runs an
    offensive split (with a live mate) instead.
  - **Pre-engagement combat spread** (`DoEngage`): on the rising edge into WVR (the merge begins),
    with a live mate and not yet at guns range, the element runs a combat spread to get into
    position for the close-in fight, then re-closes to attack. The edge is tracked with a
    `_wasInVisualRange` flag (updated in both `DoEngage` and `DoAttack`) so the element spreads once
    per WVR entry, not every tick. (It lives in `DoEngage` — the closing phase — because that is
    where the merge is reachable: a missile-carrying pilot in `DoAttack` launches before a spread
    could fire, and a guns-only pilot only enters `DoAttack` at guns range.)
  - **Tests (5 new, 1 adjusted; core 327 → 332, suite 477 → 482):** `PilotTests` — the WVR high
    yo-yo (contact moved to 4 km to the side: WVR but a bad aspect → Engage), a fast-closing pilot
    at BVR flies a plain intercept (no yo-yo), a WVR launch spreads with a combat spread, a BVR
    launch breaks away (solo) / runs an offensive split (with a mate), and an element entering
    visual range runs the pre-engagement combat spread.
  - **Verification:** full 482-test suite green (475 non-Slow + 7 Slow), including all 7 Slow
    full-battle canaries (the BFM gating + combat-spread restructure shifts battle dynamics — the
    canaries confirm none broke).
- [x] **Bingo fuel / Winchester status calls — the pilot calls its own fuel and weapons state over
      the net** (2026-11-26). The pilot now announces when it reaches its bingo fuel level and when
      it spends its last air-to-air weapon, so the net (and the HUD / TacView) knows a jet's fuel
      and weapons state.
  - **Radio** (`AI/Radio.cs`): two new data-driven `RadioCallKind`s — `Bingo` ("Bingo fuel") +
    `Winchester` ("Winchester") — each a new enum value + a phrase entry, per the
    no-per-type-classes convention.
  - **Distance-aware bingo** (`AI/Pilot.cs`): `BingoFuel(sim)` = `distanceToBase / max(airspeed,
    stallSpeed) × FuelBurn + FuelReserve` (3D distance via `Aircraft.DistanceTo`; the conservative
    full-throttle sea-level burn). Used for **both** the RTB trigger (replacing the fixed `Fuel <
    FuelReserve`) and the bingo call — a jet deep in the map RTBs earlier than one near base. Honest
    (own position/speed/burn model + the public base) and deterministic (no RNG).
  - **Once, not every tick** (`AI/Pilot.cs`): the bingo call is latched (`_hasCalledBingo`) so the
    moving distance-aware threshold can't re-trigger it; Winchester fires on the armed→unarmed edge
    (`_hadWeaponsLastTick`, null until the first tick so a jet that starts unarmed never calls it),
    mirroring the Guns-call `_firingGuns`/`_firingGunsLastTick` pattern. Both are made in addition
    to the tactical call, like Fox/Guns.
  - **Tests (4 new, core 323 → 327, suite 473 → 477):** `RadioTests` (the two static phrases) +
    `PilotTests` (Bingo called once when fuel drops below the distance-aware level, latched;
    Winchester called once on the last-weapon-spent edge).
  - **Verification:** full 477-test suite green, including all 7 Slow full-battle canaries with the
    distance-aware RTB trigger (the trigger change shifts battle dynamics — the canaries confirm
    none broke). End-to-end: a 30k-tick WWII battle shows **13 "Bingo fuel" calls matching 13 "RTB,
    RTB" calls** (props RTB on fuel before spending guns, so no Winchester — realistic); the modern
    battle is too decisive/short to reach bingo (0 calls, as expected).
- [x] **Web interactivity — the player is a general: select a squadron and issue it orders from the
      browser** (2026-11-25, milestone 2). The web viewer was read-only; now the player picks a
      squadron and issues general orders (Engage / Move / Hold / RTB) that the AI pilots execute —
      the same "player is a general" model as the terminal, over the browser.
  - **Web plumbing** (`src/AirCombat.Web`): `FrameData.Squadrons` (new `SquadronData`: index, name,
    faction, current order, alive/total strength, leader callsign) — the HUD's selectable squadron
    list. `BattleRunner.IssueOrder(squadronIndex, kind)` is the order seam: it mirrors the
    terminal's `CommandHandler` policy (Engage/Move take the squadron leader's nearest detected
    contact as the task point — honest sensing, no god view — falling back to the area center;
    Hold/RTB take none) and calls `Squadron.SetOrder`. Out-of-range or wiped-out squadrons are a
    no-op (returns false). **No Core change** — `Squadron.SetOrder` was already the player-order
    API.
  - **Viewer** (`BattleViewer.razor` + `app.css`): a "Squadrons" panel in the HUD — one row per
    squadron (faction dot, name, current order, strength), click to select (accent highlight;
    wiped-out squadrons dimmed), plus the four order buttons (disabled once the battle is over).
    Orders work while paused (pause → order → resume); the frame rebuilds immediately so the order +
    strength update in the HUD.
  - **Tests (6 new, web 30 → 36, suite 402 → 408):** `BuildFrame` includes the squadron data (the
    skirmish's four squadrons, two per faction, strength 4/4, names + order mirror the sim);
    `IssueOrder` Engage sets the order with the task point (the leader's nearest contact, or the
    area center when it sees nothing); Hold/RTB change the order (and raise the battle event);
    out-of-range and wiped-out squadrons are no-ops; **orders preserve determinism** (two same-seed
    runners given the same order sequence produce identical frames).
  - **Verification:** full 408-test suite green (including the Slow canaries — the sim core is
    untouched); the viewer verified in the browser (squadron list renders, selection highlights,
    orders take effect and appear in the event log).
- [x] **Web terrain — the viewer renders real terrain, and battles can run over real-world
      geography** (2026-11-25). The web viewer always drew a flat diamond even when the map carried
      a heightmap, and the sample maps were synthetic grids. Now: (1) the isometric view renders the
      map's heightmap as an elevation-shaded 3D surface; (2) a real-world map — the **Samos Strait**
      (Greece/Turkey) — generated from actual SRTM elevation data.
  - **Real-world map** (`data/maps/samos.json`): a 40×40 grid @ 1 km cells over the strait between
    the island of Samos (N) and the Turkish coast (S), sampled from the OpenTopoData public API
    (`srtm90m`, no key; 1600 points in 16 requests). Max 1053 m, ~70% sea. The box is centered on
    the strait, so the frigate and the map center sit in the sea and the mountains fill the
    center-north. (Accepted quirks: the corvette sits on 516 m of terrain and most bases/ground
    units sit in the sea — the scenarios' fixed placements don't know the geography.)
  - **Web plumbing** (`src/AirCombat.Web`): `FrameData.TerrainGrid` (`[y][x]`, row 0 = south) +
    `TerrainMaxHeight` — sampled **once** per battle in `BattleRunner.SampleTerrain()` (40×40) and
    shared by every frame (no per-frame allocation). `DataCatalog` embeds `data/maps/*.json` as
    resources and exposes `Maps` (keyed by name); `BattleRunner` takes a `mapName` and applies
    `Scenario.WithArea`. New `TerrainSampler` (bilinear `HeightAt` on the grid) places ground-level
    symbols on the surface.
  - **Viewer** (`BattleViewer.razor` + new `TerrainSurface`): a "Map" dropdown (default flat + every
    embedded map); the terrain surface is a static `MarkupString` of elevation-shaded quads (one per
    grid cell, colored by an absolute ramp — sea / lowland / mid / high / snow — so a real map shows
    snow on peaks and green in valleys), built once per battle and sorted by (c+r) descending for
    painter's-algorithm overdraw; the map outline is traced along the surface. The geometry + color
    ramp live in `TerrainSurface` (pure, unit-testable) — the view only wraps the result in a
    `MarkupString`. Bases sit on the terrain; altitude drop lines land on the terrain (via
    `MapRenderer` + `TerrainSampler`). Flat maps keep the old flat diamond + grid.
  - **Tests (12 new, web 18 → 30, suite 390 → 402):** `DataCatalog` loads the three maps (including
    the real-world Samos with real elevation); `TerrainSampler` (cell centers exact, bilinear
    midpoint, edge clamping); `TerrainSurface` (one quad per cell + the outline, null for a flat
    map, the elevation color ramp, far-cells-before-near painter's order); the renderer lands drop
    lines on the terrain surface (a hill lifts the ground point, the sea stays at z=0); `BuildFrame`
    samples the terrain for a heightmap map (40×40 grid, max > 0, the sim runs over the real
    terrain) and has none for the flat default; `BuildScenario` applies the chosen map.
  - **Verification:** full 402-test suite green (including the Slow canaries — the sim behavior is
    unchanged for the default map); the viewer verified in the browser (Samos Strait: the terrain
    surface renders, ships in the sea, bases on the terrain, drop lines land on the hills).
- [x] **Aircraft radar ranges set to verified real-world values** (2026-11-24). The shipped radar
      ranges were roughly half of real-world detection ranges. Each of the twelve real airframes'
      radar is now its open-source detection range against a 1 m² target (the sim's reference;
      effective = `radarRange * targetRCS^0.25`), taking the low end of each published "standard
      fighter (1–5 m²)" estimate band. Ranges now span 70–200 km (MiG-29 N019 legacy up to the F-22
      / Su-35S heavy radars); the fictional Fencer is left at 45 km.
  - **Data** (`data/aircraft/*.json`): the twelve real airframes (F-15EX, F-16, F-22, F-35C,
    F/A-18F, Gripen, J-10C, J-20, MiG-29, Rafale, Su-35, Typhoon) get their real-world `radarRange`.
  - **Test** (`JsonLoadingTests`): the radar plausibility bound widens to 250 km to accommodate the
    real-world values.
- [x] **Datalink fire-control coordination — friendly aircraft share a picture of live long-range
      engagements, so a pilot holds fire while a target already has a live friendly missile on it**
      (2026-11-24). Suppresses redundant pile-on shots without weakening an individual engagement; a
      target is freed for re-engagement once the missile resolves.
  - **Aircraft** (`Aircraft/Aircraft.cs`): `EngagedTargets` / `AlliedEngagedTargets` sets.
  - **DataLink** (`Sensors/DataLink.cs`): `Update` rebuilds the per-faction engagement picture from
    live radar-guided air-launched missiles (keyed by original target).
  - **Pilot** (`AI/Pilot.cs`): `InEnvelope` gates long-range radar-guided shots on the target not
    already being engaged by a live friendly missile.
  - **Tests** (`PilotTests`): three new tests — the shared picture, the engagement gate, and
    re-engagement after a failed shot.
- [x] **Realistic pitbull + sensor-range launch gate — a radar-guided missile that loses its
      datalink picture flies to a fixed intercept point, and the launch gate keeps the target inside
      the sensor picture** (2026-11-24). Closes the midcourse-guidance residual from the
      named-missile work. A radar-guided missile beyond its seeker range is steered by the
      launcher's radar contact via datalink (honest — the estimate, never truth); when that picture
      is lost it goes **pitbull** to a fixed intercept point (the last guidance estimate
      extrapolated *once*, not a stale straight coast) — the realistic "fly to where the target was
      last predicted" behaviour.
  - **Midcourse guidance** (`Weapons/WeaponsSystem.cs`): `MidcourseContact(m)` returns the
    launcher's current radar contact on the missile's target (or null if it can no longer be guided
    — not radar-guided, target lost, launcher dead, or the radar no longer holds the contact). The
    `StepMissiles` midcourse branch steers on `contact.EstimatedPosition`/`EstimatedVelocity` (the
    same sensor error as the launcher's radar).
  - **Pitbull** (`Weapons/Missile.cs`, `Weapons/WeaponsSystem.cs`): when the datalink picture drops,
    the missile computes a fixed `PitbullPoint` (the last estimate extrapolated to the intercept,
    computed once on the transition) and steers there until the seeker activates. `RecordLockLoss`
    captures a `LockLoss` diagnostic (range, stealth, jamming, who else held the target, estimate
    staleness) at each transition — read-only, so it never affects the deterministic outcome.
  - **Sensor-range launch gate** (`AI/Pilot.cs`): a pilot will not fire a radar-guided missile until
    the contact is within `SensorRangePct` (default **0.95**) of the pilot's own weather-adjusted
    radar range, so the target is well inside the sensor picture rather than at its edge where a
    maneuver can drop the whole faction's coverage. Honest sensing (the gate uses the pilot's own
    radar range, never the target's RCS or jamming state); IR missiles are exempt. The gate is a
    non-monotonic (chaotic) knob — 0.95 matches the no-gate battle's 16 kills with the highest hit
    rate (24.8%) and the fewest wasted missiles. `--sensor-pct` overrides it (1.0 = no gate).
  - **Per-pilot launch aggressiveness** (`AI/Pilot.cs`): `LaunchRangePct` (`--launch-pct`) with a
    small deterministic per-pilot spread, so leaders and wingmen fire at different ranges.
  - **Diagnostics** (`Terminal/Cli.cs`, `Program.cs`): `--lockloss` CSV export of the lock-loss
    records + `--events` CSV export of the full event stream for outcome analysis.
  - **Verification:** gate behaviour (waits/launches/no-op/IR-exempt) + CLI parsing tests; full
    suite green (352 total).
- [x] **Countermeasure/decoy model — the decoy was destroying the kill rate; a burst + configurable
      re-acquire makes the missiles genuinely lethal** (2026-11-24). TacView trajectory analysis of
      the 400×400 battle (194 launches) showed the missiles *do* close on their targets (AIM-9X 14
      km→0.9 km, AIM-120D 112 km→5.7 km) and then drift off — the dominant failure mode was the
      **decoy** (137 of 194 launches, 71%), not guidance. The old `DeployCountermeasures` rolled
      `0.30 + 0.45·skill` **every tick** a missile sat inside the 1 km shell; at skill ~0.55 that is
      ~55%/tick over the 7–14 ticks a missile spends in the shell, so a successful decoy was *nearly
      certain*. A success set `TargetId = null` **permanently**, so the missile coasted straight off
      and expired.
  - **Fix 1 — burst the countermeasures** (`EW/ElectronicWarfareSuite.cs`): one burst per missile,
    not a per-tick stream. A `HashSet<int> _bursted` records which missiles this aircraft has
    already bursted (a missile is bursted at most once — which also prevents a
    decoy→re-acquire→re-decoy loop once seekers can re-acquire; missile ids are never reused, so the
    set is bounded). The first time a missile enters the 1 km shell the aircraft pops a burst of
    `BurstSize = 3` countermeasures with a **single** success roll (`0.30 + 0.45·skill`); it does
    not re-burst on later ticks. `_bursted` is cleared when the aircraft dies.
  - **Fix 2 — non-permanent decoy with a configurable re-acquire** (`Weapons/Missile.cs`,
    `Weapons/WeaponsSystem.cs`, `Weapons/MissileTypeLoader.cs`): `MissileType.ReacquireDelay`
    (seconds; **0 = cannot re-acquire**, a decoy is permanent) is new data on the type, so each
    missile declares its own capability (per the user: not all missiles can re-lock). `Missile`
    gains `OriginalTargetId` (fixed at launch, unlike `TargetId` which a decoy nulls) + `DecoyAge`
    (the `Age` at the decoy). `StepMissiles` gains a `Decoyed` branch: after `ReacquireDelay`
    elapses, if the original target is still alive and within `SeekerRange` the seeker re-locks it
    (`Decoyed = false`, `TargetId = orig.Id`, a fresh `SeekerTrack`) and logs an Info event; a type
    with `ReacquireDelay == 0` stays decoyed and coasts off (the older / semi-active seekers that
    lock onto the decoy and are lost).
  - **Data** (`data/missiles/*.json` + the built-in `MissileTypes.Arh`): modern seekers that can
    re-lock once the decoy burns out — IRSTs (AIM-9X, IRIS-T, MICA-IR, PL-10) get `reacquireDelay
    2.0`; active-radar seekers (AIM-120D, Meteor, PL-15, R-77, ARH) get `3.0`. The older /
    semi-active / SAM types (R-27, MICA-EM, AIM-7, SARH, SAM, ASRAAM, R-73, IR) stay at the default
    `0` (a decoy is permanent).
  - **Results (400×400, modern, scale 10, seed 20261116):** hit rate **11% → 17.2%** (28/163);
    decoys **137 → 32** (−77%); re-acquires **16** (the modern seekers re-lock and keep fighting);
    expired **168 → 88**. The Pk success rate among missiles that actually reach the target is
    **28/(28+11) = 72%** — right in the real-world PK range (0.5–0.75), so the missiles that get
    close now kill at a *realistic* rate. The battle is decisive: **16 kills / 1 crash** (was 3
    kills).
  - **Known residual (the next bottleneck, not fixed):** only 24% of launches get close enough to
    the target; the rest **expire (54%)** short of a fleeing target — the range-budget issue (most
    BVR missiles can't catch a target at afterburner from their launch range). Raising `MaxRange`
    toward real-world values (e.g. AIM-120D 150→200 km) is the follow-up. (A separate 18% of
    launches descend to intercept low targets and strike terrain — a pre-existing battle
    characteristic, present in the baseline too, not a defect.)
  - **Verification:** full 343-test suite green with 0 warnings.
- [x] **Named missile inventory + seeker lethality — the airframes fight with their real weapons,
      and the missiles actually hit** (2026-11-23). The four generic missiles (IR/SARH/ARH/SAM) were
      not as lethal as their real-world counterparts: a 400×400 battle (seed 20261116) ended **1
      kill / 22 crashes** with a **~1% missile hit rate** (213 launches → 1 hit). Two root causes:
      (1) the airframes carried generic weapons, not their real loadouts; (2) the seeker model's
      measurement noise (30–70 m) exceeded the proximity-fuse radius (18–30 m), so against a
      maneuvering target the missile almost never got inside the fuse.
  - **Named inventory** (`data/missiles/`): 13 new missile JSONs with real-world specs — US (AIM-9X,
    AIM-120D, AIM-7), EU (ASRAAM, IRIS-T, MICA-IR, MICA-EM, Meteor), RU (R-73, R-77, R-27), CN
    (PL-10, PL-15). The four generics stay (Fencer + tests + `Scenario`/`SensorSystem` depend on
    them). The 12 modern airframes now carry their real loadouts (F-35C/F-22: AIM-9X+AIM-120D ·
    F-15EX: AIM-9X+AIM-120D×8 · F-16/F/A-18F: AIM-9X+AIM-120D · Typhoon: ASRAAM+Meteor · Rafale:
    MICA-IR+MICA-EM · Gripen: IRIS-T+Meteor · Su-35: R-73+R-77 · MiG-29: R-73+R-27 · J-20/J-10C:
    PL-10+PL-15); the Fencer keeps the generics.
  - **Seeker fix** (`WeaponsSystem.cs` + `data/missiles/*.json`): the seeker's position error is now
    a small base (the data's `SeekerError`, a few metres — a real seeker is a precision instrument)
    plus a gentle range term (`dist·0.0002`, was `dist·0.001`), so the error stays *below* the
    proximity-fuse radius across the whole seeker range. The adaptive CA filter then tracks a
    maneuvering target tightly and the missile actually gets inside the fuse. `SeekerError` reduced
    in all 17 files (IR 12–15 → 6, radar 25–32 → 8).
  - **Tests (5 files, count unchanged, suite 342):** `TestData` gains a cached `MissileCatalog()`
    (the terminal's catalog; `Loadout.Count` compares by reference so the cached instance matters);
    `JsonLoadingTests` pins the 17-missile set by name + widens the range bounds for the long-range
    missiles; `ScenarioTests` asserts the F-35/Typhoon named loadouts; `BattleSmokeTests` +
    `TacViewExporterTests` build the ModernBattle with the data catalog. Two canaries reworked for
    the new (more decisive) battles: `Entity_Ids_Are_Unique_Across_Kinds` now checks ID uniqueness
    per tick (the battle resolves faster, so there may be no live projectiles at the end);
    `Projectiles_Are_Removed_And_Platforms_Get_Destroyed` runs 5000 → 10000 ticks (the RNG stream
    shifted, so the kill timing moved).
  - **Bug found + fixed:** `mica-ir.json` was named "MICA IR" (space) while the Rafale references
    "MICA-IR" (hyphen) — the Rafale's IR missiles were silently dropped, and via the deterministic
    RNG cascade the whole battle flipped to a no-kill outcome (the root cause of a TacView test
    failure).
  - **Canary impact (400×400, seed 20261116):** baseline (generic) **1 kill / 22 crashes, 01:11:56**
    → named + seeker fix **3 kills / 19 crashes, 01:19:31** (Blue wins both). The kill count
    triples, but the missile hit rate is still low (~1%) — the terminal-phase seeker fix is
    necessary but not sufficient.
  - **Known residual (now closed):** the missing piece was **midcourse guidance** — real BVR
    missiles (AIM-120, Meteor) are guided by the launch aircraft's radar via datalink until their
    own seeker activates, and the sim had no midcourse updates (a long-range missile launched with
    the target off-nose coasted straight and flew out of the map). **Done 2026-11-24** in the
    pitbull + datalink work (see below): radar-guided missiles now get datalinked midcourse updates
    from the launcher's radar contact, go pitbull to a fixed intercept point when the picture drops,
    and the sensor-range launch gate keeps the target inside the sensor picture.
  - **Verification:** full 342-test suite green with 0 warnings.
- [x] **Terrain-avoidance pull-up — a descending aircraft below the minimum safe altitude pulls up
      instead of crashing into the ground** (2026-11-23). In the fixed modern battle, 12 of 14
      terrain crashes had **no prior weapon hit** and most had fuel — the investigation traced them
      to **ordinary sustained pursuit dives** (e.g. a J-10C diving ~68 m/s for ~73 s from 4950 m to
      0, its last maneuver 796 s earlier), not to combat maneuvers. So the guard is a **general
      safety override on any commanded descent**, not a per-maneuver minimum altitude.
  - **`Pilot`** (`AI/Pilot.cs`): new `MinSafeAltitude = 500` (m AGL) constant + an
    `ApplyTerrainAvoidance(sim)` helper. When the aircraft is below 500 m above the terrain **and**
    descending (`ClimbRate < 0`), it overrides `ClimbCommand` with a hard pull-up (200, clamped to
    excess power by the flight model), levels the maneuver roll (`RollCommand = 0`), and lights full
    throttle/afterburner. The turn command is left alone so the map-boundary steering is preserved.
    It uses the terrain height (`sim.Area.Terrain.HeightAt`), so it is robust to non-flat maps and
    honest (terrain is public map info — the same AGL pattern `GroundSensorSystem` uses). It is
    called from **every** path out of `UpdateBody`: the three early-return safety states (missile
    inbound, stall recovery, SAM avoidance) **and** the final check after the state logic +
    map-boundary override — so no tactical state or maneuver can carry the aircraft into the ground.
  - **Tests (3 new, core 292 → 295, suite 339 → 342):** a low descending aircraft pulls up (climb +
    wings level); a low but *level* aircraft does **not** pull up (no wasted energy); a 300 m / −100
    m/s dive survives 10 s of full physics (would have crashed in ~3 s without the fix).
  - **Canary impact (accepted):** modern (seed 20261116) — the pull-up stops the terrain crashes at
    the individual level, but the rescued aircraft now **stay alive and keep fighting**, which
    stretches the battle and reshuffles the survivors. Baseline **Blue 4/0, 6 kills / 14 crashes,
    00:39:10** → pull-up only **Blue 1/0, 7 / 16, 01:04:50** → pull-up + early-return hardening
    **Red 1/0, 8 / 15, 01:03:21** (winner flips to Red). The raw crash count stays ~flat (14→15)
    because the longer battle gives more total opportunities to crash, but the crash *rate* falls.
    The user accepted the winner flip and the longer battle as the realistic consequence of planes
    no longer hitting terrain.
  - **Verification:** full 342-test suite green with 0 warnings.
- [x] **Element-level tactics — coordinated combat spread, defensive split, offensive split, Thach
      weave, pincer** (2026-11-23). Multi-aircraft tactics are now first-class: every tactic has an
      explicit scope × purpose classification, and the element tactics (two or more aircraft, each
      taking a role) are only offered when a live mate is in the right context. Cross turn and
      dig/pinch (pure formation-shaping) are deferred to a follow-up.
  - **Classification** (`AI/Maneuvers.cs`): new `ManeuverScope` (Solo | Element) + `ManeuverPurpose`
    (Offensive | Defensive | Energy | Repositioning) enums, exposed via `Maneuvers.Scope(kind)` /
    `Maneuvers.Purpose(kind)`. Element = CombatSpread, Sandwich, OffensiveSplit, Pincer,
    DefensiveSplit, ThachWeave; all else Solo.
  - **New profiles** (`AI/Maneuvers.cs`): `OffensiveSplit` (front drives at the target, flank swings
    wide, then both converge), `Pincer` (both swing to opposite flanks, then converge), `ThachWeave`
    (breaker breaks away and climbs, straight flies on, then the straight attacks from behind while
    the breaker levels out). `CombatSpread` and `DefensiveSplit` now take a `side`: with a side the
    element breaks/splits in opposite directions; with no side a lone aircraft keeps the old
    turn-away behavior.
  - **Trigger wiring** (`AI/Pilot.cs`): the launcher's combat spread uses `HasLiveMate() ?
    RoleSide() : 0` (a lone aircraft keeps the old turn-away-from-contact behavior);
    `SelectAttackManeuver` — a mate on the same target → sandwich (target above/below) or pincer
    (target level), a free mate within 3000 m → offensive split; `DoEvade` — a mate also evading →
    coordinated defensive split; a new head-on check (a contact that is not the current target,
    **inside the guns envelope <1500 m**, aspect <0.35 rad, closing >200 m/s, run *after* the state
    switch so a just-acquired target is not mistaken for a head-on threat) → Thach weave with a live
    mate; `JoinMateElementTactic` lets a free mate in Loiter/Reform join a mate's active combat
    spread / offensive split on the mate's exposed `ManeuverReference`.
  - **Tests (24 new, 2 adjusted; core 268 → 292, suite 315 → 339):** 15 classification theory rows +
    5 element profile tests (the roles diverge as intended) + 3 selection tests (offensive split,
    Thach weave, coordinated defensive split) + 1 pincer test. Adjusted: the sandwich test's target
    moved above (8600 m) to keep the sandwich case now that level targets run a pincer; the battle
    canary 3000 → 5000 ticks (the first platform death moved from ~260 s to ~306 s, so 500 s
    includes several deaths).
  - **Thach weave over-trigger (found in the balance investigation, fixed):** the first cut fired
    the weave on *any* head-on contact within 2500 m, in *all* states, re-firing every 6 s. In the
    dense 12v12 battle that was **698 events — 55% of all maneuvers** — crowding out the offensive
    maneuvers (BarrelRollAttack 121→29) and stalling the battle into a Red attrition win (0/1,
    00:51:26). A Thach weave is a defense against a head-on *attack*, so the trigger now requires
    the contact to be **inside the guns envelope (<1500 m, matching `InWeaponEnvelope`)** — an
    *imminent* threat, not one merely approaching. That cut it to **285 events (28%)** and restored
    the offensive tempo.
  - **Canary impact (balance restored):** modern (seed 20261116) — **Blue still wins** (4/0, 6 kills
    / 14 crashes, **00:39:10**) vs baseline 2/0, 5 kills / 17 crashes, 00:14:39. Same winner; the
    battle is ~2.7× longer and the survivors differ, a realistic consequence of the elements now
    coordinating (spreading, splitting, weaving) instead of acting as lone aircraft.
  - **Verification:** full 339-test suite green with 0 warnings.
- [x] **TacView: aircraft records carry `CallSign` — the callsign shows in TacView's object list**
      (2026-11-20). The ACMI file already carried the callsign in `Name=`, but TacView's object list
      has a dedicated CallSign column that was empty. Now the two are distinct: `Name` = the
      airframe (e.g. "Fencer"), `CallSign` = the radio callsign (e.g. "Viper 1") — matching the
      known-good Falcon BMS output.
  - **`Aircraft.Name`** (`Aircraft.cs`): now `Model.Name` (the airframe) instead of `Callsign`; the
    callsign stays on `Aircraft.Callsign`. `IEntity.Name`'s doc updated to match (airframe name for
    aircraft, unit name for ground/ship, type name for missiles/bullets).
  - **`TacViewExporter`**: the aircraft record now also writes `CallSign=<callsign>` (escaped, like
    every text value).
  - **Terminal impact (accepted):** the entity-model dump (`PrintEntityModel`) shows the airframe
    name for aircraft instead of the callsign — rows are still distinct by id.
  - **Tests (1 adjusted, 1 new, core 267 → 268, suite 314 → 315):**
    `EntityModelTests.Aircraft_Implements_IEntity` now asserts `Name == "Fencer"`; new
    `TacViewExporterTests.Aircraft_Records_Carry_Airframe_Name_And_Callsign` asserts every aircraft
    record carries both `Name=Fencer` and `CallSign=`, and that the exported callsigns are exactly
    the sim's. Full 315-test suite green with 0 warnings; a 300-tick export shows
    `Name=Fencer,CallSign=Viper 1` on the aircraft records.
- [x] **TacView: the residual roll wag is damped — a first-order lag on the bank** (2026-11-20).
      After the slew-rate fix (022fe29) the big wing-flips were gone, but some aircraft still showed
      a **sustained small (~1–3°) back-and-forth roll** in the replay — e.g. aircraft 7 oscillating
      ~2° around a −635° accumulated roll, aircraft 13 ±3° around a −72° bank, period ~1–1.5 s.
  - **Root cause:** the turn loop `Heading → err → TurnCommand (P, gain 1.6) → targetBank → Bank
    (eased) → yawRate → Heading`. The slew-rate easing is a nonlinearity that sustains a small limit
    cycle in the roll channel (the wag exists in both the `Bank` and `RollAttitude` channels).
  - **Fix** (`FlightModel.Step`): the bank now eases through **two limits** — (1) a first-order lag
    (`bankLagTau = 0.15 s`): the bank closes a fixed fraction of the *remaining* error each tick, a
    linear low-pass that damps the small high-frequency wag; (2) the existing roll-rate cap
    (`maxRollRate·dt`), so a *large* bank change (reversing a hard turn) still eases at a physical
    rate — the 022fe29 big-snap fix is preserved. For small bank changes the lag binds; for large
    changes the rate cap binds.
  - **Tuning:** the canary is τ-sensitive — τ=0.3 s halved the wag but flipped the modern canary
    (Red 0/4, 10/10); τ=0.2 s also flipped it (Red 0/3); **τ=0.15 s preserves it**. An
    amplitude-dependent τ (long for small errors, short for large) was tried and **rejected**:
    "small errors" include fine maneuver adjustments, not just the wag, so it damped those too and
    shifted the outcome far more (Red 0/1, 10/13, battle 00:21:34 — 7 min longer).
  - **Verification (the wag is reduced):** full modern-battle export, per-aircraft roll analysis —
    overall `deltaFlipFrac` **0.265 → 0.158** (−40%), `avgSwing` **7.16 → 5.23°/tick** (−27%); the
    worst waggers (7, 13, F, D) all drop substantially.
  - **Canary impact:** modern (seed 20261116) — **Blue still wins, 2/0**, **5 kills / 17 crashes**,
    **00:14:39** vs baseline 4/18, 00:14:41 (same winner, same survivors, near-identical).
    Trade-off: the lag adds turn delay, so the **skirmish battle resolves ~54% slower** (46k → 71k
    ticks) — the smoke-test cap is raised 60k → 80k to absorb it.
  - **Tests (2 adjusted, count unchanged, suite 314):**
    `Turn_With_Excess_Energy_Exceeds_Sustained_Bank` steps 5 → 15 ticks (the lag needs a few ticks
    to converge to the instantaneous bank); `FullBattleTicks` 60k → 80k (the lag slows the
    skirmish). Full 314-test suite green with 0 warnings.
  - **Known residual (not fixed, sim-side):** the wag in the `RollAttitude` channel (aircraft doing
    barrel rolls, e.g. a 2074° accumulated roll) is not damped by the bank lag — a possible
    follow-up if it is still visible in TacView.
- [x] **Maneuver event log — a pilot logs an event when it begins a combat flight maneuver**
      (2026-11-19). Previously a pilot's combat maneuvers (break, scissors, yo-yo, immelmann, …)
      were invisible in the log — you could only infer them from the flight path. Now each maneuver
      start is a first-class event.
  - **`SimEventType.Maneuver`** (new, `SimEvent.cs`): a dedicated event kind so consumers (terminal,
    TacView, tests) can filter maneuver starts specifically.
  - **`Pilot`** (`AI/Pilot.cs`): `StartManeuver` detects the **rising edge** (the maneuver was
    `None` before) and records it in a new `_maneuverStartedThisTick` field (reset each tick in
    `Update`, mirroring the `_launchedThisTick`/`_firingGuns` pattern). `Update` then raises
    `sim.RaiseEvent(SimEventType.Maneuver, "{callsign} begins {maneuver}")` — **once per maneuver
    start, not every tick it runs**. Re-starting an already-active maneuver (e.g. a launch
    superseding a guns attack) is not a new start, so it is not re-logged. **No RNG** → the battle
    dynamics are unchanged.
  - **Consumers:** the terminal HUD event log prints it (like every event); the TacView exporter
    emits it as a `Message` event automatically (it already emits all sim events) — so maneuver
    starts appear in the 3D replay's event log.
  - **Test (1 new, core 266 → 267, suite 313 → 314):**
    `Beginning_A_Maneuver_Raises_A_Maneuver_Event_Once_Not_Every_Tick` — a pilot evading an inbound
    missile (→ lag-displacement roll) is driven for 10 ticks; exactly one `Maneuver` event is raised
    (the start), naming the maneuver.
  - **Verification:** the canary is **unchanged** (Modern: Blue wins, 2/0, 4 kills / 18 crashes,
    00:14:41 — the event uses no RNG); the full 314-test suite is green with 0 warnings. A full
    modern-battle export logs **746** maneuver events covering **20 of the 21** `ManeuverKind`s
    (only `SplitS` — a rare low-altitude reform — didn't occur in that battle).
- [x] **TacView: the "wing wag" is gone — the bank eases instead of snapping** (2026-11-19). In the
      replay the aircraft *wagged their wings*: the roll oscillated violently, flipping the wings
      over and over. The wag was confirmed **real in the sim** (not an export artifact) and
      decomposed: it is **100% in the `Bank` channel** (the coordinated-turn bank that drives the
      yaw), with `bankSignFlips == turnCmdSignFlips` exactly — the bank flips precisely when the
      pilot's turn command flips.
  - **Root-cause chain** (traced with temporary per-tick instrumentation over the seeded modern
    battle): the onboard radar's **velocity estimate is very noisy** (avg ~482 m/s vs a true ~300;
    the `Track`'s `velocityGain 0.2` integrates a `120 + dist·0.012` m position noise), so
    `Pilot.InterceptPoint` — which leads the target by `tGo = dist/closing` (~20 s) — points in a
    random direction each tick. The `NavigateTo` P-controller (`err·1.6`, clamped ±2.2) chases that
    swinging setpoint, so the **turn command flips sign** tick to tick. The flight model then set
    `Bank` **instantly** from that command (`a.Bank = bank`, no rate limit), so a sign flip rolled
    the wings ~171° in a single 0.1 s tick — the wag.
  - **Fix** (`FlightModel.Step`): the actual bank now **eases toward the requested bank at the
    airframe's roll rate** (`maxRollRate·dt`, the same speed-scaled authority that drives the
    maneuver roll attitude) instead of snapping. A real airframe cannot flip its bank in 0.1 s. The
    yaw rate, load factor, and lift all use the *eased* `a.Bank`, so the turn, drag, and lift
    respond to the wings as they really are. This is a sim-side physics change (not an exporter
    change), so it is deterministic and dependency-free.
  - **Verification (the wag is gone):** a 4000-tick modern-battle export, analyzed per-aircraft on
    the exported (unwrapped) roll. The worst plane (3) drops from **42.6°/tick avg swing →
    9.2°/tick** and **171°/tick max swing → 25.7°/tick**; plane F 33.2° → 10.5°; the single-tick max
    across all planes falls from ~171–180° (a full unphysical flip) to 25–54° (bounded by the roll
    rate). The calm plane (E) is essentially unchanged (2.7° → 3.1°).
  - **Canary impact (the trade-off):** the bank easing adds turn lag, so the battle is slower.
    Modern (seed 20261116): **Blue still wins** (same outcome) but the battle is now **00:14:41**
    (was 00:10:11, ~44% longer), **2/0** survivors (was 1/0), **4 kills / 18 crashes** (was 5/18).
    The canary *tests* are robust (they assert `BattleOver` within the 60k-tick cap, a non-null
    result, `kills + crashes ≥ 1`, and that all Fox types + guns are called — not the exact time or
    split), so the full **313-test suite is green with 0 warnings**. The longer battle is a
    realistic consequence of the airframes being less twitchy (a real fighter takes time to roll
    into and out of a hard turn).
  - **Known residual (not fixed, sim-side):** the turn command still flips (the P-controller still
    chases the noisy intercept setpoint), but the bank now eases through the reversal instead of
    snapping, so the visual wag is gone. A deeper root-cause fix (capping the `InterceptPoint` lead
    and/or lowering the `Track` `velocityGain`) would shrink the command flipping and the
    battle-time impact further; deferred (the visual wag is already resolved, and it would change
    the sensor model).
- [x] **TacView: unwrap exported angles — the "wobble and sudden movement" is gone** (2026-11-19).
      Watching the replay, objects (notably aircraft) spun and wobbled unnaturally. Root cause: the
      sim wraps every angle to (-180°, 180°] (aircraft `Heading` each tick, `Roll`, and
      missile/bullet `Yaw = Atan2(v.X, v.Y)`), so a raw export jumps 360° whenever an object crosses
      true north (yaw) or inverts (roll). Tacview interpolates between samples, so it animated each
      wrap as a full spin in 0.1 s.
  - **`TacViewExporter`**: keeps, per object, the last *raw* and last *unwrapped* angle for each
    axis. Each new raw sample is compared to the last *raw* sample (both in (-180°, 180°]), the step
    is folded into (-180°, 180°] (every real per-tick turn is far below 180° — the fastest is the IR
    missile at ~126° — so any larger step is a wrap), and the folded step is added to the
    accumulated unwrapped value. Comparing raw-to-raw (not raw-to-unwrapped) keeps the step on one
    scale so the accumulation stays correct past 360°. Observer-side state only; the sim is
    untouched, so determinism and the canaries are preserved.
  - **Tests (1 extended, count unchanged, suite 313):**
    `Aircraft_Records_Carry_Valid_Geo_And_Attitude` now also asserts the exported attitude is
    *continuous* — consecutive samples of the same object never step by ≥ 181° (a wrap would). The
    old wrapped-angle bounds are relaxed to allow accumulation (roll/yaw can now grow past ±180°).
  - **Verification:** a 4000-tick modern-battle export (251k samples) went from **99** samples with
    a >181° jump (aircraft maxing at 359.4°) to **0**; the only remaining ~180° steps are 3 in total
    (2 rare aircraft bank-flips + 1 ground-vehicle edge reversal — real behavior, not wraps). Full
    313-test suite green with 0 warnings. Final confirmation (smooth replay) requires the user to
    open the `.acmi` in TacView.
  - **Known residual (not fixed, sim-side):** a hard turn-reversal flips `Bank` ~171° in one tick
    (the flight model sets `Bank` directly from the turn command with no smoothing), producing a
    rare 180° roll step. Smoothing the bank would change the sim's turn dynamics and the battle
    canaries, so it's deferred; it accounts for only ~2 of 251k samples.
- [x] **TacView: dead projectiles get a `-<id>` removal line — SAMs and bullets no longer hang in
      the 3D view** (2026-11-19). The `LeftArea` event alone did not remove a missile from Tacview's
      3D view: once an object stops being reported, Tacview keeps it frozen at its last position,
      and the event only annotates the log. The ACMI spec's third line type — a line starting with
      `-` followed by the object id — is the construct that actually removes an object from the
      battlefield, and the known-good Falcon BMS output writes exactly this pair
      (`0,Event=LeftArea|<id>|` followed by `-<id>`).
  - **`TacViewExporter`**: a dead projectile (missile, bullet) now gets the `LeftArea` event *plus*
    a `-<id>` removal line (the event stays for the event log; the line does the removing).
    Platforms keep `Destroyed` only — a wreck is the right visual for a killed/crashed platform, and
    it must stay in the view.
  - **Tests (1 extended, count unchanged, suite 313):**
    `Projectiles_Get_LeftArea_And_Platforms_Get_Destroyed` →
    `Projectiles_Are_Removed_And_Platforms_Get_Destroyed` — now also asserts every ended projectile
    has a removal line and no platform does.
  - **Verification:** full 313-test suite green with 0 warnings; a 3000-tick export shows 541
    `LeftArea` events each paired with its `-<id>` line. Final confirmation (SAMs/bullets vanish in
    the 3D view) requires the user to open the `.acmi` in TacView.
- [x] **TacView: projectiles get `LeftArea`, platforms get `Destroyed` — expired SAMs no longer hang
      in the air** (2026-11-19). In the TacView replay, every missile (notably the SAMs) that
      expired just sat frozen in the air. The exporter already emitted an end-of-life event for
      every object that died (9,787 in the modern battle), but it used `Destroyed` for *all* of
      them. In TacView, `Destroyed` renders an object as a frozen wreck — right for a crashed/killed
      aircraft, but a missile has no wreck model, so a `Destroyed` missile just hangs where it died.
      The official ACMI spec has no `EOL` event; the clean-removal construct is **`LeftArea`** ("an
      object cleanly removed from the battlefield, not destroyed").
  - **`TacViewExporter`**: the end-of-life event is now chosen by object kind. The exporter tracks
    `id → kind` (was a bare id set) so it can tell a projectile from a platform: **missiles and
    bullets get `LeftArea`** (they vanish when they end — hit, expire, or leave the area), while
    **aircraft, ground and ships keep `Destroyed`** (a wreck is the right visual). The modern battle
    now emits 9,764 `LeftArea` + 23 `Destroyed` (the 23 = the 5 kills + 18 crashes) instead of 9,787
    `Destroyed`.
  - **Tests (1 new, core 265 → 266, suite 312 → 313):**
    `Projectiles_Get_LeftArea_And_Platforms_Get_Destroyed` — runs the modern battle and asserts
    every `LeftArea` id is a missile/bullet and every `Destroyed` id is a platform.
  - **Verification:** the exporter is observer-only (reads sim state, never mutates it or its RNG),
    so the canaries are unchanged (Modern: Blue wins, 1/0, 5 kills / 18 crashes, 00:10:11); the full
    313-test suite is green with 0 warnings. Final confirmation (SAMs vanish instead of hanging)
    requires the user to open the `.acmi` in TacView.
- [x] **No trailing newline — the viewport no longer scrolls (the top ghost is gone)** (2026-11-19).
      A ghost of the squadron block appeared near the top of the screen from ~t+02:20 and survived
      every prior fix. The `AIRCOMBAT_DIAG` log was decisive: the .NET side was **perfect and
      constant** — `window=buffer=120x31` (identical, no scrollback), `frameH=30`, `cur=0,30` (never
      drifts), no resize. The one tell: the frame is **30 rows in a 31-row window, written with a
      trailing `\n`**. `RenderFrame` ends in `\n`; `Split('\n')` turns that into a trailing empty
      element, and the old `FormatFrame` re-appended a `\n` to every line — producing a 30th (blank)
      row *plus* a trailing newline. That newline lands the cursor on the window's **bottom row**,
      and Windows Terminal treats "cursor reaches the bottom row via a newline" as a **scroll**,
      nudging its rendered viewport down one row per frame. At 20 fps that accumulates into the
      visible ghost. `.NET BufferHeight` stays 31 (the Win32 buffer never scrolled) — only the
      terminal's viewport did — which is why the log looked clean while the screen drifted.
  - **`Program.FormatFrame(frame, width, height)`**: now (1) drops the trailing empty element, (2)
    emits **no trailing newline** (the cursor ends *on* the last row without a scroll-triggering
    newline — writing the last row's cells does not scroll), and (3) caps the line count to the
    window height (defensive: a very short window can push the map-floor frame over, and the cap
    trims it so it never scrolls). `RunInteractive` passes the live window height; the re-fit on
    resize is unchanged.
  - **Fit geometry and width are deliberately untouched** — the 2-line margin (`FitFrame`) and the
    `FrameWidth` cap stay, so the **skirmish display is unchanged** (the
    `Skirmish_In_A_24_Row_Window_Is_Unchanged` test still passes). The fix is purely the trailing
    newline + the defensive height cap.
  - **Tests (3 new, terminal 44 → 47, suite 309 → 312):** `FormatFrameTests` — no trailing newline,
    the trailing empty line is dropped, and a frame taller than the window is capped to the height.
  - **Verification:** terminal-only change; the sim core is untouched, so the canaries are unchanged
    (Modern: Blue wins, 1/0, 5 kills / 18 crashes, 00:10:11); the full 312-test suite is green with
    0 warnings. Final confirmation (the top ghost gone) requires the user to re-run in their
    terminal.
- [x] **Diagnostics log for the full-screen redraw** (2026-11-19). The mid-sim drift persisted after
      the alternate-screen fix, and the cause can't be seen without the user's terminal, so
      `RunInteractive` now writes an opt-in log when the `AIRCOMBAT_DIAG` env var is set (value =
      path; `1`/`true` → `aircombat-diag.txt`). It records the real console geometry each frame —
      window vs **buffer** size, cursor position, rendered frame height, event count — so a
      misalignment is diagnosed against the numbers (is the buffer taller than the window? is the
      frame height varying? is the cursor drifting?) instead of guessed at. Gated on `!redirected`
      (the issue never occurs on piped output) and best-effort (any failure just disables it); it
      only reads console state and writes to a file, so it never affects the sim or the canaries.
- [x] **Alternate screen buffer — the frame no longer drifts mid-sim** (2026-11-19). Mid-battle,
      some rows appeared to update near the top of the screen. Root cause: `Console.Clear()` does
      **not** remove pre-existing scrollback — per the .NET docs it only resizes the buffer to the
      window *if the window size changed since app start*. With a buffer taller than the visible
      window (shell history, a previous run), `SetCursorPosition(0,0)` landed *above* the visible
      area, so the frame (which also grows as the event log fills from a few lines to the fitted
      height) drifted — content landing "near the top". The width/height fitting from the prior
      fixes was correct but couldn't help, because the buffer origin was the problem, not the frame
      size.
  - **`Program`**: `RunInteractive` now enters the **alternate screen buffer** (`\x1b[?1049h` +
    `Console.Clear()`, gated `!redirected`) before the first frame, and restores it (`\x1b[?1049l`)
    in a `try/finally` around the game loop. The alternate screen is a clean, window-sized buffer
    with no scrollback, so `(0,0)` is always the visible top — the standard TUI mechanism (vim/htop
    use it). The `finally` restores the shell even on an unexpected exception, and the summary then
    prints to the restored shell. VT support is already assumed (ANSI color is emitted when
    `!redirected`), so the escape sequences are honored.
  - **Verification:** terminal-only change; the sim core is untouched, so the canaries are unchanged
    (Modern: Blue wins, 1/0, 5 kills / 18 crashes, 00:10:11); the full 309-test suite is green with
    0 warnings.
- [x] **Frame fits the console window width + re-fits on resize** (2026-11-19). The squadron block
      sometimes redrew in the wrong place in the modern scenario. Root cause: the frame was a fixed
      110-column block (`cols = FrameWidth`), but the width was never checked against the actual
      console window. When the window is narrower than 110 columns, every line wraps to the next
      line, shifting the whole frame (map + squadron block + events) down — and resizing the window
      during the run made it intermittent. (The height was already fitted; the width was the missing
      half.)
  - **`Program`**: the frame width is now `cols = min(FrameWidth, windowWidth)` — capped at 110 so a
    wide window keeps the usual look, but never wider than the window (so no line wraps). New
    `SafeWindowWidth()` (mirrors `SafeWindowHeight`). `FormatFrame` now takes the frame width as a
    parameter (was the `FrameWidth` const).
  - **Re-fit on resize**: each frame, the window dimensions are re-read; if the computed frame
    config (width / map rows / event lines) changed, the renderer is recreated and the screen
    cleared. Only re-fits when the config actually changes, so a width-only resize that stays above
    the cap doesn't flicker.
  - **Tests (3 new, terminal 41 → 44, suite 306 → 309):** new `FormatFrameTests` — every line
    becomes exactly the frame width (short padded, long truncated, exact unchanged), content
    preserved when it fits, truncated when it exceeds the width. `FormatFrame` made `internal` to
    test it.
  - **Battle verification:** terminal-only change; the sim core is untouched, so the canaries are
    unchanged; the full 309-test suite is green with 0 warnings.
- [x] **Clear the screen at interactive start** (2026-11-19). The full-screen redraw
      (`SetCursorPosition(0,0)` + write) only overwrites the frame area, so anything already in the
      console buffer (shell history, a previous run) below the frame stayed visible as residue.
      `RunInteractive` now calls `Console.Clear()` once before the first frame (guarded by
      `!redirected`, consistent with the redraw guard — `Clear` is a no-op on redirected output
      anyway).
  - **Verification:** terminal-only change; the sim core is untouched, so the canaries are
    unchanged; the full 306-test suite is green with 0 warnings.
- [x] **Squadron status columns align for double-digit indices** (2026-11-19). The squadron status
      line printed the index as `[{i}]`, so `[1]`–`[9]` were 3 chars but `[10]` was 4 — every column
      after the index (name, faction, strength, order, stats) shifted one to the right on the 10–12
      lines of the modern scenario.
  - **`IsoRenderer`**: the index is now a fixed-width field (`[{i,2}]` → `[ 1]` … `[12]`), so all
    columns line up regardless of index digit count.
  - **Tests (1 new, terminal 40 → 41, suite 305 → 306):**
    `IsoRendererTests.RenderFrame_Aligns_Squadron_Columns_For_Double_Digit_Indices` — twelve
    squadrons (the modern roster's names) all start their name column at the same position.
  - **Battle verification:** terminal-only change; the sim core is untouched, so the canaries are
    unchanged; the full 306-test suite is green with 0 warnings.
- [x] **Multi-digit squadron selection — squadrons 10+ are reachable** (2026-11-19). The modern
      scenario fields 12 squadrons, but the command handler only handled keys `'1'`–`'9'`, so
      squadrons 10–12 could never be selected (and thus never received orders). The player now types
      a squadron's 1-based number: a lone digit selects a single-digit squadron, "10"/"11"/"12"
      select the double-digit ones.
  - **`CommandHandler`** (`src/AirCombat.Terminal/CommandHandler.cs`): typed digits are buffered (up
    to two) and the number is committed either when the next non-digit key arrives (so `10` then `e`
    selects squadron 10 and immediately engages — no waiting) or after a short pause
    (`CommitDelayFrames`, ~0.25 s) so a number typed and left alone still commits. Out-of-range
    numbers (e.g. "99" with 12 squadrons, or "0") leave the selection unchanged. The key logic
    (`HandleKey`/`TickBuffer`) is now `internal` so it is unit-testable without the console.
  - **`IsoRenderer`**: the controls line reads `1-99 select` (was `1-9 select`).
  - **Tests (8 new, terminal 32 → 40, suite 297 → 305):** new `CommandHandlerTests` — single-digit
    select, two-digit select, number-then-order (the order lands on the right squadron),
    single-digit-then-order, out-of-range ignored, "0" invalid, the idle-buffer commit pause, and
    single-digit bounded by the squadron count.
  - **Battle verification:** terminal-only change (the sim core is untouched), so the canaries are
    unchanged; the full 305-test suite is green with 0 warnings.
- [x] **Terminal redraw fix — the frame fits the window for any squadron count** (2026-11-19). The
      modern scenario (12 squadrons) mis-rendered: the squadron block landed at the top of the
      screen and the console scrolled every frame. Root cause: the frame is header + map +
      "Squadrons:" + one line per squadron + "Events:" + 5 events + controls, but the map was sized
      with `mapRows = max(8, W − 15)` — a constant tuned for the 4-squadron skirmish (15 lines of
      chrome). With 12 squadrons the chrome is 21 lines, so the frame was 6 lines taller than the
      window every frame → the console scrolled and the full-screen redraw misaligned. (The long
      "Eurofighter" label was a red herring: 11 chars fits the 12-char name field, and the line is
      ~83 chars < the 110-col frame, so no wrapping.)
  - **`Program.FitFrame(windowHeight, squadronCount)`** (new, `internal`): the map gets whatever
    rows are left after the chrome (which grows with the squadron count) and a 2-line margin; the
    event log shrinks if the window is too short for the map's 4-row floor. The frame (`mapRows +
    eventLines + N + 4`) is always ≤ the window. Skirmish in a 24-row window still gets (9, 5) — the
    old display, unchanged.
  - **`IsoRenderer`** gains a `maxEvents` ctor param (default 5); `RenderFrame` shows the most
    recent `maxEvents` events.
  - **Tests (8 new, terminal 24 → 32, suite 289 → 297):** new `FitFrameTests` — the frame fits the
    window for (24,4), (24,12), (30,12), (40,12), (50,12), (20,4); the skirmish (24,4) → (9,5) is
    unchanged; `RenderFrame` with `maxEvents: 3` shows the 3 most recent events then the controls
    line.
  - **Battle verification:** non-interactive runs never render (guarded by `!redirected`), so the
    canaries are untouched; the full 297-test suite is green.
- [x] **Fully data-driven weapons** (2026-11-19). Missiles are now data like aircraft and maps: a
      `MissileType` is self-describing (name, Fox number, radar-vs-IR flag, tuning), a new missile —
      even a new guidance category — is a JSON file in `data/missiles/`, not code. The fixed
      `WeaponKind` enum + `WeaponKinds` helper are gone; the weapons, EW, radio, and sensor code all
      read the type's own flags.
  - **`MissileType` self-describing** (`Weapons/Missile.cs`): `Name`, `FoxNumber` (0 = no Fox call,
    e.g. a SAM), `IsRadarGuided` (drives the EW countermeasure choice, the evasion model, and the
    seeker's radar state), plus the tuning (speed/ranges/aspect/turn/Pk/fuse/seeker). The
    `WeaponKind` enum + `WeaponKinds` static class are deleted; the four built-ins
    (`MissileTypes.Ir/Sarh/Arh/Sam`) are now self-describing data instances, and `MissileTypes.All`
    feeds the default catalog.
  - **`MissileCatalog`** (`Weapons/Missile.cs`): the set of missile types available in a battle — a
    list + case-insensitive name index + `Find(name)` + `FindIr()` (the first non-radar-guided, for
    the sensor's IR lock) + `Default` (the four built-ins). Held by `BattleSimulation` (init
    property, default `MissileCatalog.Default`) and `Scenario` (init property +
    `WithMissileCatalog`; `WithArea` preserves it). This is the injection point: a new missile is a
    data instance, not code.
  - **`MissileTypeLoader`** (`Weapons/MissileTypeLoader.cs`, new): mirrors `AircraftModelLoader` —
    `Load`/`LoadJson`/`LoadDirectory` → `MissileCatalog`. The four shipped missiles move to
    `data/missiles/{ir,sarh,arh,sam}.json` with the exact built-in stats.
  - **`Loadout`** (`Aircraft/Loadout.cs`): the fixed `IrMissiles`/`SarhMissiles`/`ArhMissiles`
    fields are replaced by a `List<MissileLoad>` (type + count, one entry per type) with
    `WithMissile(type, count)` (fluent), `Count(type)`, `Consume(type)` (reference equality on the
    shared catalog instances), and `HasAirToAirWeapons` = guns || any missile. Guns/countermeasures
    stay as simple counts.
  - **`AircraftModel`** (`Aircraft/AircraftModel.cs`): the fixed count fields become
    `List<MissileLoadSpec>` (name + count) — the airframe's JSON *names* its missiles, resolved
    against the battle's catalog by `CreateLoadout(MissileCatalog)` (an unresolvable name is
    skipped). `AircraftModelLoader` maps the `missiles` array; the thirteen `data/aircraft/*.json`
    files now carry `"missiles": [{"name": …, "count": …}]` instead of
    `irMissiles`/`sarhMissiles`/`arhMissiles`.
  - **Consumers read the type, not a kind:** `WeaponsSystem.TryLaunchMissile(launcher, contact,
    MissileType)` (fire gate + `Loadout.Count/Consume`); `EvasionFactor` keys off `!IsRadarGuided`;
    the EW countermeasure choice (`isIr = !IsRadarGuided`); the sensor's IR lock uses the catalog's
    `FindIr()` (null-safe); the SAM site resolves its missile from the catalog (`Find("SAM") ??
    MissileTypes.Sam`); the pilot's `ChooseWeapon` = the loadout's missiles in envelope, longest
    launch range first (the same ARH → SARH → IR order the default stats imply), and the Fox call
    uses `type.FoxNumber`.
  - **Terminal:** `Program` locates `data/missiles` (new `LocateMissilesDataDir`, mirroring the
    aircraft walk) and loads the catalog into the scenario (falling back to the built-ins with a
    stderr warning if the directory is missing); the squadron status line shows the loadout's
    missiles from the `Missiles` list.
  - **Tests (3 new, core 263 → 265, suite 287 → 289):** `JsonLoadingTests` (missile round-trip +
    empty throws + all four shipped files load with plausible values, via a new
    `TestData.MissilesDataDir()`); the two `WeaponKind` theories restructured to `MissileType`
    (`PilotTests` Fox calls, `RadioTests` Fox numbers — the latter drops the non-missile `Gun` row,
    −1); `ScenarioTests`/`WeaponsSystemTests`/`ScaleBenchmarkTests` converted to the new
    `Loadout`/`MissileLoadSpec` API.
  - **Battle verification** (seed 20261116, 20000 ticks): the JSON stats exactly match the
    built-ins, so both canaries are **byte-identical** to the `86899d2` baseline — modern: Blue wins
    (Blue 1 / Red 0, 5 kills / 18 crashes, 00:10:11); Skirmish: in progress at 20000 ticks (Hawkeye
    loitering), as before.
- [x] **Per-airframe default weapons (hardpoints)** (2026-11-19). Every aircraft used to carry the
      *same* scenario-wide loadout (600 gun rounds / 4 IR / 2 SARH / 2 ARH), so an F-35 and a MiG-29
      fought identically. Now each airframe defines its own default weapons in `AircraftModel` + its
      JSON, and `Scenario.Build` derives each aircraft's `Loadout` from its airframe — so the twelve
      modern types fight with distinct, realistic loads.
  - **`AircraftModel`** (`Aircraft/AircraftModel.cs`): six new data fields — `GunAmmo`,
    `IrMissiles`, `SarhMissiles`, `ArhMissiles` (default 0 = a weaponless airframe) and
    `Flares`/`Chaff` (default 200 each, matching `Loadout`) — plus `CreateLoadout()`, which builds a
    fresh `Loadout` from them. A new airframe's weapons are a few JSON numbers, not code.
  - **`AircraftModelLoader`** (`Aircraft/AircraftModelLoader.cs`): the same six fields on
    `AircraftModelFile` (camelCase in JSON:
    `gunAmmo`/`irMissiles`/`sarhMissiles`/`arhMissiles`/`flares`/`chaff`), mapped in `ToModel()`.
    Omitted weapons default to a weaponless airframe; countermeasures to 200.
  - **The roster** (`data/aircraft/*.json`): each of the thirteen airframes now carries a realistic
    profile — 5th-gen (F-35C, F-22, J-20) and the Gripen/J-10C carry IR + ARH (no SARH); the F-15EX
    carries SARH + ARH (no IR); the multiroles (F-16, F/A-18F, Typhoon, Rafale, Su-35) carry all
    three; the older MiG-29 carries IR + SARH (no ARH). The Fencer keeps its skirmish load
    (600/4/2/2) so the prototype battle is unchanged.
  - **`Scenario`** (`Scenario.cs`): `SquadronSpec.Loadout` is now **optional** (`Loadout?`, no
    longer `required`) — when null, `Build()` gives each aircraft `spec.Model.CreateLoadout()`; an
    explicit loadout still overrides (e.g. a special mission load). `Skirmish` and `ModernBattle` no
    longer pass a shared loadout; each type fields its own.
  - **Tests (4 new, core 259 → 263, suite 283 → 287):** new `ScenarioTests` (`CreateLoadout` builds
    from the model; `Build` derives from the airframe when no loadout is given; `Build` honours an
    explicit override; the modern battle's F-35 and F-15 carry their own distinct loads) + extended
    `JsonLoadingTests` (weapon fields round-trip, omitted weapons default to weaponless, every
    shipped airframe carries a gun + ≥1 AAM).
  - **Battle verification** (modern, seed 20261116, 20000 ticks): the distinct loads change the
    outcome — now **Blue wins** (Blue 1 / Red 0 surviving, 5 kills / 18 crashes, 00:10:11),
    converging cleanly with no exceptions. All three Fox calls + the Guns call still appear. The
    Skirmish (Fencer) is byte-identical to before (its load is unchanged).
- [x] **"Guns guns guns" — the cannon call** (2026-11-19). Pilots used to fire their cannon
      silently; now a pilot calls **"Guns guns guns"** the moment it starts a gun attack, so the net
      (and the HUD / TacView) shows when guns are being used.
  - **`FireGuns` reports** (`Weapons/WeaponsSystem.cs`): `FireGuns` changed `void` → `bool` — it
    returns whether rounds were actually fired this tick (in envelope + aspect + ammo). All existing
    callers stay source-compatible (they ignore the return); the pilot captures it.
  - **`Radio`** (`AI/Radio.cs`): new `RadioCallKind.Guns` with the static phrase `"Guns guns guns"`
    (no placeholder — a new call is a new enum value + a new phrase entry, not a new type).
  - **`Pilot`** (`AI/Pilot.cs`): two new bool fields — `_firingGuns` (set in `DoAttack` from
    `FireGuns`, reset at the top of `Update`) and `_firingGunsLastTick` (remembered after
    `RadioCall`). The Guns call fires on the **rising edge** — `_firingGuns && !_firingGunsLastTick`
    — so it is made **once per gun-attack episode**, not once per firing tick (the cannon fires
    continuously every tick in range; without the edge it would spam the net). Emitted in
    `RadioCall` **in addition to** the tactical call, after the Fox call — a gun attack never
    preempts "Weapons free" or a contact call-out. Not squadron-deduped: each pilot calls its own
    gun attack. No RNG → deterministic.
  - **Tests (4 new, core 255 → 259, suite 279 → 283):** `RadioTests` (the Guns static phrase),
    `WeaponsSystemTests` (`FireGuns_Reports_Whether_Rounds_Were_Fired` — true in envelope, false out
    of range / out of ammo), `PilotTests` (`A_Guns_Call_Is_Made_Once_Per_Gun_Attack_Not_Every_Tick`
    — the cannon fires every tick but the call is made exactly once), and `BattleSmokeTests`
    (`Full_ModernBattle_Makes_Guns_Calls` — the seeded battle calls "Guns guns guns").
  - **Battle verification** (modern, seed 20261116, 20000 ticks): the Guns call uses **no RNG**, so
    the outcome is **identical** to the Fox-commit baseline — **Red wins** (Blue 0 / Red 1
    surviving, 1 kill / 22 crashes, 00:06:35), converging cleanly with no exceptions. "Guns guns
    guns" appears in the battle.
- [x] **All three Fox calls + the other AAM guidance types** (2026-11-18). Pilots now fire all three
      air-to-air missile guidance types and call the matching launch ("Fox 1/2/3"), so a battle
      exercises real BVR + medium + short-range weapons instead of IR-only.
  - **`WeaponKind` restructured** (`Weapons/Missile.cs`): `Gun`, `IrMissile` (Fox 1), `SarhMissile`
    (Fox 2), `ArhMissile` (Fox 3), and a new `SamMissile` (the ground SAM gets its own kind so
    `ArhMissile` is free for the active-radar AAM; the SAM's `Kind` moved `ArhMissile` →
    `SamMissile`). New `WeaponKinds` static helper centralizes the data-driven mapping:
    `IsRadarGuided()` (SARH/ARH/SAM), `FoxNumber()` (1/2/3, else 0), `MissileTypeFor(kind)`,
    `MissileCount(loadout, kind)`, `ConsumeMissile(loadout, kind)` — so the radar-vs-IR and
    Fox-number logic lives in one place instead of being scattered across weapons/EW/radio.
  - **New `MissileTypes`** (`Weapons/Missile.cs`): `Sarh` (1200 m/s, 24 km range, 12 km launch, 0.9
    rad aspect, turn 14, Pk 0.6) and `Arh` (1500 m/s, 30 km range, 18 km launch, 1.0 rad aspect,
    turn 11, Pk 0.55). Radar seekers track from further out than IR but with more error.
    `Missile.RadarState` now reports `Track` for any radar-guided missile in its seek phase (was
    ARH-only).
  - **`Loadout`** (`Aircraft/Loadout.cs`): added `SarhMissiles`; repurposed `ArhMissiles` from
    "anti-radiation" to "active-radar-homing AAM"; `HasAirToAirWeapons` = guns || IR || SARH || ARH
    (all three are air-to-air weapons the pilot can fire).
  - **Weapons + pilot** (`Weapons/WeaponsSystem.cs`, `AI/Pilot.cs`): `TryLaunchMissile` handles all
    three AAM kinds via the shared helpers; `ChooseWeaponKind`/`InWeaponEnvelope` consider all three
    (prefers the longest-range in envelope: ARH → SARH → IR as it closes). Radar-guided missiles are
    countered by chaff + radar-on, IR by flares (the existing EW logic already keyed off `Kind ==
    IrMissile`, so unchanged).
  - **Fox call** (`AI/Radio.cs`, `AI/Pilot.cs`): new `RadioCallKind.Fox` with a `"Fox {fox}"`
    phrase. On a successful launch the pilot records the kind (`_launchedThisTick`, set in
    `DoAttack`, cleared each tick) and `RadioCall` emits the Fox call **in addition to** the
    tactical call — the contact picture is always refreshed first, then the tactical call (missile
    inbound > new contact > state transition, at most one), then the Fox call. A launch never
    preempts "Weapons free" or a contact call-out. Not squadron-deduped: each pilot calls its own
    launch. No RNG → deterministic.
  - **Scenarios** (`Scenario.cs`): Skirmish + ModernBattle loadouts are now a modern mix `new
    Loadout(gunAmmo: 600, irMissiles: 4, sarhMissiles: 2, arhMissiles: 2)`. **Terminal**
    (`IsoRenderer.cs`): the squadron status line shows all three (`NIR NSAR NARH NG`).
  - **Tests (14 new, core 241 → 255, suite 265 → 279):** `RadioTests` (Fox phrase substitution + the
    `FoxNumber` guidance→number mapping), `WeaponsSystemTests` (SARH + ARH launch in envelope,
    radar-guided missile reports `Track` while seeking), `PilotTests` (a Theory pinning each kind →
    its Fox call, and that a Fox call is made *in addition to* the tactical call), and
    `BattleSmokeTests` (`Full_ModernBattle_Makes_All_Three_Fox_Calls` — the seeded battle calls Fox
    1, 2, and 3).
  - **Battle verification** (modern, seed 20261116, 20000 ticks): the new weapons change the outcome
    — now **Red wins** (Blue 0 / Red 1 surviving, 1 kill / 22 crashes, 00:06:35), converging cleanly
    with no exceptions. All three Fox calls appear in the battle.
- [x] **Pilot chatter / communications** (2026-11-18). Pilots now talk over the tactical net: radio
      calls are emitted as `SimEventType.Radio` sim events, data-driven, honest, and deterministic.
  - **`Radio`** (`AI/Radio.cs`, new): `RadioCallKind` (Bandit, Contact, MissileInbound, Break,
    WeaponsFree, WeaponsHeld, Rtb, Reform) + a `Phrases` table (plain data — a new call is a new
    enum value + a new phrase entry, not a new type) + `Phrase(kind, clock, missile)` (substitutes
    `{clock}` / `{missile}`) + `ClockPosition(ownHeading, ownPos, contactPos)` (12 = ahead, 3 =
    right, 6 = behind, 9 = left, relative to the pilot's own heading).
  - **`Pilot`** (`AI/Pilot.cs`): `Update` split into `Update` (dead check → capture `prevState` →
    `UpdateBody` → `RadioCall`) + `UpdateBody` (the original body, keeps its early returns). At most
    one call per tick, by priority: (1) transition into Evade → `MissileInbound` (with the inbound
    missile's type name) or `Break`; (2) a new enemy contact in the pilot's own picture → `Bandit`
    for the first contact the squadron reports, else `Contact` with the clock position (squadron
    dedup, below); (3) state transition → `WeaponsFree` (→Attack), `WeaponsHeld` (Attack→Reform),
    `Reform` (other→Reform), `Rtb` (→Rtb).
  - **Squadron dedup** (2026-11-18): contact call-outs are deduped at the squadron level
    (`Squadron.ReportedContacts`, grow-only). The first pilot to detect a contact makes the call;
    the rest of the squadron (who see the same contact via the data link) stay silent, so a contact
    is called out once, not once per pilot. Verified by A/B on the modern battle: contact calls drop
    3992 to 48 (total radio 4339 to 395) with the battle outcome unchanged.
  - **Honest sensing:** contacts come from `Aircraft.Contacts` (own sensors + data link); the clock
    is derived from the contact's *estimated* position; the missile name is a known weapon spec
    (intel); state calls are the pilot's own state. No god view.
  - **Determinism:** the calls use **no RNG** — they are a pure function of the (deterministic)
    state, so they never shift the sim's RNG sequence and the battle dynamics are unchanged.
    Verified by A/B: modern, seed 20261116, 20000 ticks → identical outcome with and without the
    feature (Blue wins, 1 surviving, 7 kills / 16 crashes).
  - **Surfaced:** the terminal HUD highlights radio calls in cyan (`IsoRenderer`); the TacView
    exporter emits them as `Message` events (no exporter change needed — it emits all events).
  - **Tests (24 new, core 217 → 241, suite 241 → 265):** `RadioTests` (phrase table + placeholder
    substitution + clock-position math, 15) and 9 new `PilotTests` (bandit on a new contact,
    contact-with-clock on a second, squadron dedup so one pilot calls out a shared contact,
    missile-inbound, weapons-free, weapons-held, RTB, honest-sensing clock follows the estimate not
    truth, and silence when nothing changes).
  - **Known trade-off (pre-existing, not introduced here):** the TacView exporter writes every
    `Message`/`Destroyed` event with a hardcoded `0` time prefix, so events appear at the start of a
    replay rather than at their actual times. Affects all events, not just radio; deferred.
- [x] **Full 21-maneuver wiring + game-loop fix** (2026-11-18). The CFM commit gave pilots 21
      maneuver *profiles*, but the selection logic only reached 8 of them. This closes the gap, plus
      a terminal game-loop bug:
  - **Game loop** (`Terminal/Program.cs`): `RunInteractive` truncated the fractional tick every
    frame (`(int)(elapsed * speed / Tick)`), so at 1× speed the sim ran at roughly half rate (a 50
    ms frame is half a tick, and the remainder was discarded). Now a fractional accumulator carries
    the remainder between frames (capped at 2000 ticks to avoid a spiral of death).
  - **Evade** (`Pilot.SelectEvadeManeuver`): full decision tree over aspect/range/speed/altitude —
    behind → lag-displacement roll; very close → break (guns defense when low); fast → high yo-yo
    (high) / flat scissors (low) / rolling scissors or pitchback (mid, by aspect); slow → low yo-yo
    (close) / unloaded extension (far), or a wings-level flat scissors when too low to dive (safety
    guard); mid range → scissors (side) or defensive split (ahead); far → defensive spiral.
  - **Attack** (`Pilot.SelectAttackManeuver`): sandwich when a wingman is attacking the same target
    (leader high, wingman low); high-side guns pass when the target is above; high-G barrel roll
    when fast, else barrel roll. `GunsDefense` moved from attack selection to the evade tree — it
    was unreachable in attack (entering `Attack` requires a weapon in envelope: guns → high-side
    pass, IR → combat spread).
  - **Engage**: high yo-yo to shed excess energy when closing from outside the envelope at high
    speed. **Reform**: 180° repositioning maneuver when the slot is behind (split S from high,
    immelmann from low, wingover at mid altitude). New public read-only `Pilot.ActiveManeuver` for
    tests/HUD.
  - **Tests (20 new, suite 221 → 241):** `PilotTests` now pins every one of the 21 `ManeuverKind`s
    to the tactical situation that triggers it (12 evade cases, 3 attack, sandwich, 3 reform, engage
    yo-yo).
  - **Battle verification** (modern, seed 20261116, 20000 ticks): baseline `b2b097f` = Blue wins, 4
    surviving, 4 kills / 8 crashes; after = Blue wins, 4 surviving, 1 kill / 11 crashes — total
    losses identical (12), all crashes "crashed into terrain" (no bugs); the safety guard makes the
    battle longer (14:28 vs 8:30) with the same final outcome.
  - **Docs:** README test counts (150 → 217 core, 221 → 241 suite); TODO Tests section PilotTests 8
    → 31.
- [x] **Combat flight maneuvers (CFMs)** (2026-11-18). Pilots now execute 21 named combat maneuvers
      instead of a single hard break. Three parts:
  - **Roll channel** (`Aircraft.cs`, `FlightModel.cs`, `BattleSimulation.cs`): a new roll axis —
    `Aircraft.RollAttitude` integrates from `Pilot.RollCommand` (a new command output, reset every
    tick), separate from the coordinated-turn `Bank`; `IEntity.Roll` is now `WrapAngle(Bank +
    RollAttitude)`. The flight model clamps the roll rate to `min(5, 1 + v/100)` rad/s, self-rights
    (`RollAttitude` decays `e^(-1.5·t)`) when the pilot stops rolling, and scales the climb command
    by `cos(RollAttitude)` (inverted flight flips the climb authority). Additive: at `RollAttitude =
    0` the existing physics is unchanged.
  - **Data-driven profiles** (`AI/Maneuvers.cs`, new): `ManeuverKind` (21 + None) +
    `ControlCommands` (turn/climb/roll/throttle/afterburner) + `Maneuvers.Commands(kind, aircraft,
    phase, reference, side)` — each maneuver is a timed profile (loops = climb sine-wave + heading
    change, yo-yos = dive/climb energy conversion, turns = bang-bang toward/away clamped to the 2.2
    rad/s limit, the 7 roll-based ones use the roll channel). No per-type classes; a new maneuver is
    data, not a subclass.
  - **Pilot wiring** (`AI/Pilot.cs`): `DoEvade` selects an evasion maneuver by situation (missile
    behind → lag-displacement roll; very close → break, or guns defense when low; fast → high yo-yo
    / pitchback / scissors by altitude and aspect; slow → low yo-yo / unloaded extension, or a
    wings-level turn when too low to dive; mid range → split or scissors; else → defensive spiral)
    with the old hard break as fallback; `DoAttack` runs a combat spread after a missile launch and
    a guns attack (sandwich when a wingman is on the same target, high-side pass, or barrel roll) at
    guns range; `DoEngage` sheds excess energy with a high yo-yo when closing from outside the
    envelope; `Reform` runs a 180° repositioning maneuver (split S / immelmann / wingover) when the
    slot is behind; `ClearManeuver()` on every state/order transition.
  - **Tests (47 new, suite 174 → 221):** 4 roll-channel tests in `FlightModelTests` (integrates,
    rate-limited by speed, self-rights, inverted flips climb), 42 profile-shape tests in new
    `ManeuverTests` (durations, turn clamp, determinism, toward/away direction, scissors
    alternation, power levels, roll channel, yo-yos, loops, situation-dependent profiles), 2
    pilot-execution tests in `PilotTests` (missile behind → lag-displacement roll; guns range →
    barrel-roll attack). The honest-aim test was updated (not the behavior): the true target moved
    to due west so the post-launch spread direction distinguishes the estimate from the truth.
  - **Battle dynamics:** expected outcome shifts, verified against a `5835fa8` worktree baseline —
    skirmish: 3 kills / 8 crashes / Red 1 surviving → 4 kills / 8 crashes / Red 0 (crash count
    unchanged, no new ground strikes); modern: Red wins (12 kills / 11 crashes) → Blue wins (15
    kills / 7 crashes) — better evasion → fewer crashes, more effective attacks → more kills. Both
    battles still complete deterministically.
- [x] **Moved the Fencer to JSON — full roster uniformity** (2026-11-18). The Fencer (the skirmish
      default + physics-test fixture) was the one aircraft defined in code
      (`AircraftModels.Fencer`); it now lives in `data/aircraft/fencer.json` with the exact same
      stats, so the whole roster is uniform JSON (13 files) and the `AircraftModels` code constant
      is gone. `Scenarios.Skirmish` now takes the model as a parameter (`Skirmish(AircraftModel
      fencer, int seed)`) — the core library stays location-agnostic and never resolves `data/`
      paths itself; the terminal app loads `fencer.json` (new `CreateSkirmishScenario`, reusing
      `LocateAircraftDataDir`) and the tests use a new shared `TestData` helper (`AircraftDataDir()`
      + cached `Fencer()`), which also absorbs the duplicated private `AircraftDataDir()` copies in
      `JsonLoadingTests`/`BattleSmokeTests`. All 16 `Skirmish(` call sites + 6 direct Fencer refs
      updated. `ModernBattle` is unchanged in behavior (it fields the same 12 types; the Fencer is
      simply not fielded there). Updated the count-pinning tests (12→13) and the "twelve/12"
      references in README/AGENTS.md. All 174 tests green; a headless skirmish run loads the Fencer
      from JSON and fights to completion.
- [x] **Expanded the modern roster 8 → 12** (2026-11-18). Added four data-driven modern airframes as
      JSON in `data/aircraft/` — **Rafale C** (France), **Gripen E** (Sweden), **MiG-29 Fulcrum**
      (Russia), **J-10C Vigorous Dragon** (China) — completing the geographic picture (the roster
      was 5 US / 1 EU / 1 RU / 1 CN; now adds France, Sweden, and a second airframe each for Russia
      and China). Names are designation-first so the derived squadron callsigns read cleanly
      (`Rafale`, `Gripen`, `MiG-29`, `J-10C`). `Scenarios.ModernBattle` re-balanced to 6 Blue / 6
      Red (24 aircraft). Updated the count-pinning tests (`JsonLoadingTests` 8→12,
      `BattleSmokeTests` 16→24 / 8→12) and the "eight" references in README/AGENTS.md + two code doc
      comments. All 174 tests green; a headless `--scenario modern` run fields all 24 and fights to
      a decisive result.
- [x] **Phase 8 — quick wins** (from the 2026-11-18 second review). All small, self-contained; each
      verified with a full `dotnet build` + `dotnet test`. All 147 tests green (143 + 4 new),
      including the Skirmish/ModernBattle canaries + determinism.
  - **N1 — SAM god-view fix** (`Ground/GroundUnit.cs`, `Weapons/WeaponsSystem.cs`):
    `SamSite.InEnvelope` now takes a `Vec3` *estimate* (range + altitude band); `SelectTarget` and
    `Update` gate/keep the target on the fire-control radar's `Contact.EstimatedPosition` (a target
    whose track is lost or that leaves the envelope *per the estimate* is dropped and re-selected);
    `TryLaunchSam` now takes a `Contact` and gates + aims the missile's initial velocity on
    `EstimatedPosition` — mirroring the honest air path (`TryLaunchMissile`). The SAM no longer
    reads the target's true state.
  - **N2 — no-god-view tests (4 new):** `WeaponsSystemTests`
    (`Missile_Launch_Gates_On_The_Contact_Estimate_Not_The_True_Position`,
    `Gun_Fire_Gates_On_The_Contact_Estimate_Not_The_True_Position`), `GroundTests`
    (`Sam_Launch_Gates_On_The_Contact_Estimate_Not_The_True_Position`), `PilotTests`
    (`The_Pilot_Aims_At_The_Contact_Estimate_Not_The_True_Position`). Each builds a contact whose
    *estimate* is in envelope while the *true* target is out (or in a different direction), so the
    test fails against god-view code. The SAM one was verified to fail when the true-position gate
    is temporarily reintroduced, then reverted.
  - **Determinism-test extension** (`BattleSmokeTests`, `ScaleBenchmarkTests`):
    `Same_Seed_Produces_Identical_Aircraft_Positions` → `Same_Seed_Produces_Identical_Battle_State`
    — now compares aircraft, missiles (pos/state/target/decoyed), ground units, ships, bullets, and
    the full event log (type/message/time). The 100-aircraft `Hundred_Aircraft_Is_Deterministic`
    extended the same way (missiles/bullets/events). Non-determinism in *any* subsystem is now
    caught.
  - **N3 — removed dead `BattleSimulation.ThreateningSam`** (no callers since X10).
  - **Housekeeping:** `AGENTS.md` line updated (repo on Gitea + CI, no longer "no git repo yet and
    no CI"); new CI workflow `.github/workflows/ci.yml` (`dotnet build` + `dotnet test` on push to
    `main` + PRs, .NET 10 SDK, `ubuntu-latest`).
- [x] **Phase 7 — close the Latent section (X10–X13).** The four remaining Latent items, together.
      All 143 tests green (141 + 2 new), including the Skirmish canary + determinism; a 20 000-tick
      headless battle still converges to a decisive outcome.
  - **X10 — honest MAW / RWR positions** (`ElectronicWarfareSuite.cs`, `Pilot.cs`): the suite now
    computes an *estimated* position for the inbound missile (`InboundMissileEstimate`) and the
    tracking ground emitter (`GroundRwrEstimate`) — a bearing + rough-range measurement with sensor
    error (MAW ±3.4° bearing, range err 100 + dist·0.05; RWR ±2.9°, 100 + dist·0.03), each smoothed
    into a `Track` (velocityGain 0.3) and reset when the tracked object disappears. The pilot's
    `DoEvade` now takes the MAW estimate (a `Vec3`) instead of the `Missile`, and SAM-avoidance uses
    the RWR estimate instead of the site's true position (only the missile's `LaunchRange` comes
    from intel). The `ew?.InboundMissileEstimate ?? threat.Pos` fallback only hits aircraft without
    an EW suite, which the built-in scenarios never create. The estimates draw on the sim RNG, so
    the battle outcome shifts — the canary (casualties) + determinism (same seed ⇒ identical) stay
    green.
  - **X11 — track persistence / coasting** (`SensorSystem.cs`, `GroundSensorSystem.cs`): `Track`
    gains a `Source` field (the sensor that last updated it; the missile seeker leaves it unset).
    Both sensor systems now coast tracks that were *not* updated this tick: a temporarily-masked
    target stays in the contact list for a 3 s window, predicted forward on its last velocity
    (quality decays `0.3·(1 − gap/window)` so a stale track loses any data-link tie to a fresher
    allied contact), then dropped. A destroyed (or vanished) target's track is dropped immediately —
    coasting it would leave a ghost contact the pilot could waste a missile on. Coasting is pure
    prediction (no RNG), so determinism is preserved. **2 new tests** in `SensorSystemTests`
    (`Masked_Target_Coasts_Then_Drops`, `Destroyed_Target_Drops_Immediately_No_Ghost`).
  - **X12 — one-tick jamming lag** (`BattleSimulation.cs`, `SensorSystem.cs`,
    `GroundSensorSystem.cs`): a comment in the tick-order note + at the jamming read sites explains
    the deliberate one-tick lag (sensors read the *previous* tick's jammer state, since the EW
    suites that set it run later) and why it must not be "fixed" by reordering the EW suites before
    the sensors (the RWR depends on the sensor picture, which depends on the jamming, which depends
    on the RWR — reordering would close a feedback loop). No behavior change.
  - **X13 — projectile terrain + map bounds** (`WeaponsSystem.cs`): `StepMissiles` and `StepBullets`
    now check terrain (`Pos.Z ≤ Terrain.HeightAt` → destroyed, "hit the ground") and map bounds
    (outside the area → destroyed, "left the battle area"), matching the aircraft's terrain handling
    (single endpoint `HeightAt`, not a ray-march). The one affected test
    (`Missile_Guidance_Turns_Toward_The_Target`) launched from the map corner, where the seeker's
    small position error drifted the missile out of bounds; it now launches from the map center
    (geometry unchanged).
- [x] **Phase 6 — terrain.** X1–X4 + sample heightmap maps, together, with the cheap data guards
      X5–X9 (X10–X13 were left open then; done in Phase 7):
  - **X1 — heightmap `[y][x]` convention** (`Terrain.cs`, `MapLoader.cs`):
    `HeightmapTerrain.HeightAt` now indexes `[y][x]` (first dim = row = y, second = column = x),
    matching `MapLoader`'s `heights[r,c] = Grid[r][c]` fill; the convention is documented on both. A
    `[y][x]` grid is no longer read rotated 90°.
  - **X2 — ground Z-sync** (`GroundUnit.cs`, `Scenario.cs`): new `GroundUnit.SyncToTerrain(sim)`
    snaps Z to `Terrain.HeightAt + AntennaHeight` (a new virtual property; `GroundRadar`/`SamSite`
    override it to their `Height`), called every tick for all live units (mobile or fixed) and at
    `Scenario.Build` so the Z is correct from the first sensor pass. On flat maps a ground unit's Z
    moves 0 → antenna height (100/50 m) — small and correct; the canary/determinism tests don't
    assert ground Z, so they stay green.
  - **X3 — AGL clutter** (`GroundSensorSystem.cs`): the clutter gate compares `a.Altitude -
    Terrain.HeightAt(a.Pos)` (AGL) against 30 m, so a target 30 m above a ridge is cluttered
    regardless of its MSL altitude.
  - **X4 — horizontal radar horizon** (`GroundSensorSystem.cs`): the horizon is compared against the
    horizontal (X-Y) range, not the 3-D slant; `RadarHorizon` is documented as a horizontal
    distance. (Residual: a radar on a mountain uses its antenna height, not MSL, for the horizon —
    conservative, pre-existing.)
  - **X5–X9 — data guards:** `Weather.SeaLevelDensity` clamps the kelvin denominator (X5);
    `HeightmapTerrain` ctor validates the grid + `cellSize > 0` (X6); `Math.Pow(Math.Max(0, Rcs),
    0.25)` in both sensor systems (X7); `GeoTransform` ctor validates `|originLat| < 90°` (X8);
    `MapLoader` throws descriptive `InvalidDataException`s for short bases and ragged/zero-column
    heightmap grids (X9).
  - **Sample maps:** `data/maps/ridge.json` (a north-south ridge, 10×10 grid @ 4 km cells, peak 1500
    m at x = 20 km) and `data/maps/hills.json` (an asymmetric hill, peak 1000 m at grid[7][3] — the
    transposed location is 0, so it doubles as the X1 regression test).
  - **Terminal:** new `--map <path|name>` flag — a bare name resolves to `data/maps/<name>.json` by
    walking up from the app base directory (so `--map ridge` works); `Scenario.WithArea(BattleArea)`
    is the override path (`BattleSimulation.Area` is init-only).
  - **Tests (10 new, suite now 141):** `TerrainTests` — X1 transposition (direct grid + the hills
    map), ridge orientation, X2 Z-sync (1100 m = 1000 m peak + 100 m antenna), X3 AGL clutter (10 m
    AGL over a ridge is cluttered; 100 m AGL is detected), X4 horizon (50 km in / 100 km out of the
    ~82 km horizon), X6 zero-`cellSize` throws, X9 short-base + ragged-grid throw, both sample maps
    load with the right peak, and a Skirmish-on-ridge 2000-tick smoke (asserts surviving aircraft,
    not `BattleOver`). All 141 tests green, including the Skirmish canary + determinism.
- [x] **Phase 5 — scale pass.** D2 + D3 + D4 (L7 was already done in Phase 3) together, with a
      100-aircraft benchmark test. Baseline (100 Fencers, 25 squadrons × 4, no ground/ships, 40 km
      flat modern map): **16.55 ms/tick** — sensors 13.60, datalink 2.98, pilots 1.31, ew 0.61,
      physics 0.10, weapons 0.03. After the pass: **3.61 ms/tick (~4.6×)** — sensors 1.98, datalink
      0.42, ew 0.18, pilots 0.39, physics 0.10, weapons 0.02.
  - **D2 — O(n²) LOS ray-march** (`SensorSystem`, `GroundSensorSystem`): a `FlatTerrain` fast path
    (exact — on a flat map a line between two airborne points is never occluded, so no marching) + a
    128-sample cap on the ray-march so a distant pair on a heightmap map can't force an unbounded
    number of samples. The O(N²) *pair* loop remains (it's the honest-sensing cost), but each pair
    is now O(1) instead of O(range/500 m).
  - **D3 — EW RWR O(N²)** (`BattleSimulation`, `ElectronicWarfareSuite`): the RWR is inverted into
    two "tracked id → first tracker" maps (air + ground) built once per tick after the sensors
    (`BuildRwrPictures`, tick step 3b); each suite's RWR is an O(1) lookup. A sensor-generation
    counter (`BumpSensorGeneration` at the end of each sensor update) makes the suite rebuild lazily
    when the sensors have run, so direct `ew.Update(sim)` calls (as in the unit tests) stay correct.
  - **D4 — linear-scan lookups** (`BattleSimulation`): `GetAircraft`/`GetGroundUnit`/`GetShip` now
    use lazily-rebuilt id dictionaries (rebuilt only when the list count changes —
    aircraft/ground/ships are added in setup and never removed, they die in place).
  - **DataLink** (part of the scale pass): each faction's shared picture is precomputed once per
    tick (`BuildFactionPicture`) instead of re-merging it for every data-linked airframe — O(N²·C) →
    O(N·C). The merge is an associative "best quality, first wins ties" reduction with the same
    contact key order, so every airframe's `Contacts` list is identical to before (determinism
    preserved).
  - **Tests (2 new, suite now 131):** `ScaleBenchmarkTests` — a 100-aircraft per-tick time budget
    (15 ms/tick over 2000 ticks after a 200-tick warmup; the pre-Phase-5 16.5 ms/tick would fail, so
    it guards the regression) and a 100-aircraft determinism check (same seed ⇒ identical
    positions/alive). All 131 tests green, including the Skirmish canary + determinism tests.
- [x] **Phase 4 — data-driven breadth.** Wired the eight `data/aircraft/*.json` files into a
      runnable multi-type, era-appropriate (Modern) battle:
  - **Core:** `AircraftModelLoader.LoadDirectory(dir)` loads every `*.json` in a directory keyed by
    model name (the eight shipped files are single objects, so this is the roster path —
    `LoadRoster` stays for a future array-format file). `Scenarios.ModernBattle(roster, seed)`
    fields all eight types in a balanced split (Blue: F-22 / F-35C / F-15EX / F-16; Red: Su-35 /
    J-20 / F/A-18F / Typhoon), two aircraft each = 16 total, spread along a diagonal toward the
    center, all `Engage`. Types missing from the roster are simply not fielded. The Skirmish's
    ground/ship setup was extracted into shared `StandardGroundUnits()`/`StandardShips()` helpers
    used by both scenarios (Skirmish behavior unchanged).
  - **Terminal:** `--scenario <name>` flag (`skirmish` default / `modern`); `modern` locates
    `data/aircraft` by walking up from the app base directory and builds `ModernBattle`.
  - **Tests (3 new, suite now 129):** `LoadDirectory` returns all eight with the exact JSON names;
    `ModernBattle` fields 8 types / 16 aircraft / 8 per faction with the correct models; a full
    `ModernBattle` smoke test (60k-tick cap) fights to a winner with casualties. The Skirmish canary
    stays green.
- [x] **Phase 3 — batch the Low items (L1–L19).** All 18 remaining (L18 was already done in Phase
      1), in five groups, each verified with a full `dotnet build` + `dotnet test` (126 green
      throughout):
  - **Terminal/CLI (L1–L4):** dangling `--ticks`/`--seed`/`--tacview` now fail loudly + unknown args
    fail (L1); renderer `cols` = `FrameWidth` (L2); `mapRows` derived from `Console.WindowHeight`
    via `SafeWindowHeight` (L3); `SpeedChange` accumulates from held keys and is applied as capped
    ×2/×0.5 steps (L4).
  - **Battle core (L5, L7, L8):** `RecordStartingAircraft()` + a wipeout condition that ignores
    factions that started with zero aircraft (L5); insertion-ordered `_pilotOrder`/`_ewOrder` lists
    the tick iterates (L7); `AllEntities` returns a materialized snapshot (L8).
  - **Pilot (L6, L10):** `EnterEngage` honors `SquadronOrder.TargetId` (adopt if a detected enemy,
    else fall back) (L6); stall-recovery comment corrected to match the model's forced dive (L10).
  - **Flight model (L11, L12):** induced drag uses the capped `clDrag = min(cl, ClAlpha·StallAoA)`
    (L11); speed-clamp lower bound is `Math.Min(40, MaxSpeed)` (L12).
  - **Weapons (L13–L16):** `LoadFactor` guarded for `dt = 0` (L13); `Travelled` accumulates at the
    design speed so the budget burns at the rate the data implies (L14); stale `SeekerTrack` reset
    on re-acquire after a long coast (L15); proximity fuse tests the missile's segment against the
    target's swept path via `Aircraft.PrevPos` (L16).
  - **Shared/data/docs (L9, L17, L19):** new `Movement.StepWithEdgeReversal` helper shared by
    `Ship`/`GroundUnit` (L9); `clAlpha`/`stallAoA` added to the aircraft JSON schema (default 6.0 /
    0.35, existing files unchanged) (L17); `Aircraft.Velocity` documented as air-relative (L19).
  - Behavior-affecting fixes (L11/L12/L14/L15/L16) kept the full suite green — the canary asserts
    *casualties* and is robust to the RNG reshuffle.
- [x] **Phase 2 — TacView export.** `TacViewExporter`
      (`src/AirCombat.Core/TacView/TacViewExporter.cs`) emits the **ACMI** format
      (`text/acmi/tacview` v2.2) — the only format TacView reads for replay (the TODO's
      "tacview.log" was a loose reference; the real one is TacView's app debug log). It's a pure
      **observer** of `BattleSimulation` (reads state, never mutates, never touches the sim RNG →
      determinism preserved). Per tick it writes a `#time` frame, a record for every live entity
      (hex id + `T=lon|lat|alt|roll|pitch|yaw` in **degrees** + `Type`/`Name`/`Color`/`Coalition` +
      kind-specific props: throttle/afterburner/fuel/AoA/radar for aircraft, `Parent` for missiles,
      radar for ground, fuel for ships), a `Destroyed` event for each object that died, and new sim
      events as `Message` events; the header carries `ReferenceTime`/`Theater` (map) and the first
      frame carries the weather. `--tacview <file>` in the terminal (both interactive +
      non-interactive loops) + the path in the summary. **6 parse tests** in `TacViewExporterTests`
      (header, one frame per tick, valid geo/attitude near the map origin, missile/ground/ship
      records, events, byte-identical determinism); suite now **126 tests**, all green. Verified a
      real 3000-tick export by hand (13 MB, well-formed). Known trade-off: writes every live entity
      every tick → large files for full battles (delta-encoding deferred).
- [x] **Phase 1 — subsystem unit tests.** Grew the suite from 3 files / 21 tests to **12 files / 120
      tests** (all green in ~10 s): `FlightModelTests` (17), `SensorSystemTests` (10),
      `ElectronicWarfareTests` (4), `WeaponsSystemTests` (10), `PilotTests` (8), `SquadronTests`
      (7), `GroundTests` (8), `JsonLoadingTests`, `Vec3MathUtilTests`, plus the existing
      `GeoTransformTests`/`EntityModelTests`/`BattleSmokeTests`. Assertions are directional/bounded
      so they pin intended behavior without brittleness. Along the way the tests surfaced and fixed
      **P1** (pilot `DoEngage` dropped its target → never fired) and **P2** (`MapLoader` couldn't
      parse its documented `"era": "Modern"` string), and documented **P3** (IR seeker convergence →
      ~0% hit rate; deferred to a Kalman-filter tracker). The full-battle canary now asserts
      *casualties* (kills or crashes) so it stays green across the RNG reshuffle any behavior change
      causes.
- [x] **Fixed the three High review findings (+ M3).** **H1:** single battle-wide id counter
      `BattleSimulation.NextId()` — aircraft/ground/ships (`Scenario`) and missiles/bullets
      (`WeaponsSystem`) all draw from it, so `IEntity.Id` is unique across kinds (new test
      `Entity_Ids_Are_Unique_Across_Kinds`). **H2:** swept proximity fuse — `StepMissiles` tests the
      missile's path segment (`PointToSegment`) against the target so a fast missile can't tunnel
      through between ticks. **H3:** honest aim/fire — added `Contact.EstimatedVelocity` + a
      constant-velocity `Track` (in `SensorSystem` and `GroundSensorSystem`); `InterceptPoint` leads
      from the contact's estimated position+velocity, and
      `TryLaunchMissile`/`FireGuns`/`SpawnBullet` gate/aim on the sensor estimate instead of the
      true target. **M3:** added the missing faction check to `FireGuns`. All 21 tests green; a full
      Skirmish still converges with kills.
- [x] **Tests for the entity model + battle.** `GeoTransformTests` (origin, N/E axes, alt offset,
      round-trip, 1 km ≈ 9e-3°), `EntityModelTests` (`IEntity` coverage per kind:
      aircraft/missile/ground/ship/bullet, attitude mapping, fuel fraction, `ToGeo`),
      `BattleSmokeTests` (determinism: same seed ⇒ identical positions; different seed ⇒ divergence;
      full Skirmish fights to a winner with kills; `AllEntities` population + valid geo). 20 tests,
      all green in ~12 s.
- [x] **Unified dynamic-object (entity) model.** `IEntity` contract (id, name, faction, kind, pos,
      velocity, roll/pitch/yaw/heading, airspeed, g, AoA, fuel, radar state, integrity, alive,
      `ToGeo`) implemented on **aircraft, missiles, ground units, ships and bullets**.
      `GeoTransform` (local meters ↔ WGS84) on `BattleArea`/`MapFile`. New types `Ship`, `Bullet`
      (real gun projectiles, swept hit), `GroundVehicle` (mobile ground unit).
      `BattleSimulation.AllEntities` view; terminal renders all kinds + prints the entity model.
      Fixed AoA units (CLα per radian) + stall-recovery to cut crash rate.
- [x] Engagement bug: leaders now intercept (Reform/Loiter → Engage for the leader), loiter/search
      fly a circle (jets can't hover), map-boundary check steers back to the area center, terrain
      crashes raise a `Crash` event. A full Skirmish now converges and produces kills + crashes.
- [x] Core wiring: `BattleSimulation` tick order (sensors → ground sensors → data link → EW → ground
      AI → pilots → physics → weapons); `SensorSystem` (stealth/jamming/weather/terrain-LOS);
      `DataLink` (faction-wide sharing); EW suite per aircraft (RWR air + ground, MAW,
      countermeasures, jammer); `Pilot` reads MAW from the EW suite + SAM-site avoidance.
- [x] Ground defenses: `GroundUnit`/`GroundRadar`/`SamSite`, `GroundSensorSystem` (radar horizon,
      terrain LOS, RCS, weather, jamming), SAM AI (target select, launch envelope, reload),
      `MissileTypes.Sam`, scenario deploys radars + SAM batteries.
- [x] Terminal app: `IsoRenderer` (auto-fit isometric, bases, ground units, SAM envelopes, aircraft,
      missiles, HUD, event log), `CommandHandler` (select/engage/move/hold/rtb/pause/speed),
      non-interactive mode with summary.
- [x] Flight model: sustained + instantaneous turn (rate/radius exposed, energy bleed), excess-power
      rate of climb, service ceiling.
- [x] 8 aircraft JSON files (F-35C, F-22, F-15EX, F-16, F/A-18F, Typhoon, Su-35, J-20) +
      `AircraftModelLoader`.
- [x] First full `dotnet build` passes (fixed namespace/type collisions, `Vec3` operators, `Weather`
      factories, `required`-property null bug).
