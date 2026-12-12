# Contributing

Short version: build clean, test green, respect the golden, log the work.

## Setup

```
dotnet build            # the whole solution (AirCombat.slnx) — must be warning-free
dotnet test             # the full xunit suite
dotnet test --filter "Category!=Slow"   # the fast loop (~1 min); CI's fast job runs this
AIRCOMBAT_MATRIX_SEEDS=20 dotnet test --filter "Category=Slow&Category!=Nightly"   # CI's PR canaries job
dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 20000
```

## The definition of done (every change)

- Code + tests + docs + a `CHANGELOG.md` entry.
- `dotnet build` warning-free — `Directory.Build.props` sets `TreatWarningsAsErrors`
  repo-wide, so a new warning fails the build. Fix it or suppress it consciously
  (a documented `#pragma`); never widen the setting.
- `dotnet test --filter "Category!=Slow"` green, and the PR gate green before merge
  (CI's `canaries` job: the Slow canaries + the 20-seed validation subset — run it locally
  as `AIRCOMBAT_MATRIX_SEEDS=20 dotnet test --filter "Category=Slow&Category!=Nightly"`).
  The full 100-seed baseline runs nightly and at the epoch boundary (J5).
- **Golden discipline.** The sim is deterministic and pinned by a fingerprint
  (`DeterminismTests.ModernBattle_Hashes_To_The_Golden`):
  - *Behavior-preserving change* (refactor, tooling, docs): the golden must stay
    **byte-identical**. A moved golden here means the change leaked behavior — fix it.
  - *Behavior-changing change* (physics, AI, weapons, data): re-pin the golden **in the
    same commit** with the rationale, re-derive the `ValidationBands` (±20%), re-derive
    both `MatrixPins` tables (20- and 100-seed; they fail on purpose when a validation gap
    closes), and update `docs/validation.md`.
- No `pk` edits in missile JSON to hide a gate/flyout mismatch, and no external-anchor
  edits that merely bless a failure — a failing anchor is a documented model gap
  (the convention in `docs/validation.md` and the Tier-4 exit work).

## Rules the core keeps

- **Zero NuGet dependencies** in `AirCombat.Core` — the convention extends to build
  tooling (the SDK's built-in analyzers are the bar). Front-ends may add dependencies;
  the core may not.
- **No async, no wall clock** — seeded RNG + a fixed 0.1 s tick is the determinism
  contract. `BattleSimulation` is synchronous by design.
- **Honest sensing** — pilots act only on their contact picture; no god view anywhere.
- **Data-driven** — new aircraft/missiles/maps are JSON in `data/`, not new classes.
  See [`docs/adding-content.md`](docs/adding-content.md).

## Where things are tracked

- `TODO.md` — open work + the post-review follow-up tracker.
- `docs/review-followup-plan.md` — the post-review implementation plan (tracks A–D),
  with sizing and the decision points.
- `docs/validation.md` — the canonical engagements, the external anchors, the measured
  baselines, and the known model gaps.
- `CHANGELOG.md` — the completed-work log, newest first.

## Commit style

Descriptive and honest: say what changed *and why*, name the mechanism, note the
measured effect when one exists (the `git log` is the house style — see the Tier-4
exit and T4.x series for examples). One coherent unit per commit; a behavior change
and its golden re-pin land together.