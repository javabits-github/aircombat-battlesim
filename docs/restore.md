# Restore procedure

> **The repo's off-site copy and how to get it back.** E3 (decision 5: the mirror is
> GitHub) — the review's adoption finding: one host, one author, no off-site copy. The
> mirror is kept in sync with `scripts/mirror.sh`; the restore drill below is its
> executable form and passes as of 2026-12-11 (`f9fc74f`, 236 commits, fast suite
> 1,149/0 from a fresh clone).

## The two hosts

| Role | Host | Remote |
|---|---|---|
| **Primary** | Gitea — `https://gitea.javabits.dedyn.io/javabits/aircombat-battlesim` | `origin` |
| **Mirror** | GitHub — `https://github.com/javabits-github/aircombat-battlesim` | `github` |

One-time setup on a fresh checkout of the primary:

```bash
git remote add github https://github.com/javabits-github/aircombat-battlesim.git
```

**Sync:** `scripts/mirror.sh` pushes `main` + all tags to the mirror remote (auth via
the git credential helper — the script never holds a token). Run it after pushing to
`origin`, or schedule it. The mirror also carries the historical Track branches
(`t2.*`–`t4.*`, `tier2-exit-verification`); all are merged into `main`, so `main`'s
history is the complete history — the extra branch pointers are preserved markers, and
`mirror.sh` deliberately syncs `main` + tags only.

**Nothing lives on a host that a clone doesn't carry:** the full git history, every
data JSON, the goldens and replay files — no LFS, no host-local state, no CI-only
secrets in the tree. **A clone is the whole project.**

## The drill (runnable)

```bash
scripts/restore-drill.sh github
```

What it does, in restore order:

1. **Fresh clone** of the mirror into a temp dir (never the repo).
2. **History completeness** — the clone's `main` matches the source's HEAD, commit
   counts agree, every local tag is present. Fails loudly if the mirror is behind
   (run `scripts/mirror.sh` first).
3. **Build + fast tests** green from the clone — the code is whole.
4. The drill passes → the mirror can stand in for the origin.

## Restore scenarios

### 1. The primary host is lost → promote the mirror

```bash
git clone https://github.com/javabits-github/aircombat-battlesim.git aircombat
cd aircombat
bash scripts/restore-drill.sh origin   # after re-pointing; or verify by hand:
                                       # dotnet build + dotnet test --filter "Category!=Slow"
```

Then stand up a new home for the repo (any git host — or simply keep GitHub as the
primary): create the repo, `git remote set-url origin <new-url>`, push `main` + tags
(`git push origin main && git push origin --tags`). Contributors re-point with
`git remote set-url origin <new-url>`.

### 2. Both hosts are lost → any clone

Any developer's or CI's clone carries the full history (scenario 1's steps, cloned
from wherever a clone survives). The drill's steps 2–3 are the manual verification.

### 3. The mirror is lost (primary intact) → re-push

Recreate the GitHub repo, re-add the remote (one-time setup above), run
`scripts/mirror.sh`. No data loss — the primary is authoritative.

### 4. A bad push needs undoing

Both hosts hold the pre-push history: fetch from the other host and reset to its ref
(`git fetch github && git reset --hard github/main`, or the reverse). Golden
discipline applies: any behavioral difference must pass the full suite before the
reset is pushed anywhere.

## Tags

No tags exist yet — the first is `v0.1.0` (the E1 release act: `release.yml` verifies
the built binary's version against the tag; `scripts/create-release.sh` cuts the page).
`mirror.sh` pushes `--tags`, so the first tag mirrors with the next sync.