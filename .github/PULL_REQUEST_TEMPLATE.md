## What

<!-- One paragraph: the change and why. -->

## Definition of done (repo convention — see CONTRIBUTING.md)

- [ ] `dotnet build` warning-free (`TreatWarningsAsErrors` is on)
- [ ] `dotnet test --filter "Category!=Slow"` green
- [ ] Full suite green (or the Slow impact explained)
- [ ] **Golden discipline:** behavior-preserving → `ModernBattle_Hashes_To_The_Golden`
      unchanged; behavior-changing → re-pinned **in this commit** with rationale, bands
      re-derived ±20%, `OutcomeDistributionTests` pins updated
- [ ] `CHANGELOG.md` entry
- [ ] Docs updated where relevant (`docs/validation.md`, roadmap, `adding-content.md`)
- [ ] No `pk` data edits; no anchor edits that merely bless a failure