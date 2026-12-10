---
name: Bug report
about: Something in the sim or a front-end behaves wrong
title: ""
labels: bug
assignees: ""
---

**What happened**

**Repro** — a command, scenario, and **seed**: the sim is deterministic, so seed +
command reproduces a battle exactly (e.g.
`dotnet run --project src/AirCombat.Terminal -- --non-interactive --ticks 20000 --seed 1000`).

**Expected**

**Environment** — OS, `dotnet --version`, commit (`git log --oneline -1`).