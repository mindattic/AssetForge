---
layer: release
status: living
---
# AssetForge — Release charter

> The one finish line this repo is working toward. Every open ticket sits under the epic below, and the epic is part
> of the milestone (MAT-T319 rule; written by MAT-T476).

## 1. What this is
The shared art pipeline: background cleanup, portrait framing and mesh normalisation, as one library and one CLI
every MindAttic project calls.

## 2. The milestone: AssetForge 1.0 {#milestone}
- **Milestone:** MS-164, "AssetForge 1.0: the one art pipeline"
- **Published means:** an internal tool installed at `<Release folder>\AssetForge`; not published as a package.
- **The natural stopping point:** the engine is built (E1-E3); 1.0 makes it installed, licence-clean and documented
  so projects can depend on it. That is the whole product.

## 3. Done when (acceptance checks)
1. build — `AssetForge.slnx` builds clean on main.
2. exists — `<Release folder>\AssetForge\assetforge.exe`.
3. signoff — the owner runs clean, crop and mesh normalize on real art and accepts the output.

## 4. Epics, in priority order
| Priority | Epic (ticket) | What it delivers | Features |
|---|---|---|---|
| 900 | AF-T17 Every project's art through one pipeline | Installed, licence-clean, documented, covering what projects re-solve | AF-T18 Installed (990), AF-T25 One clean-up and crop step (985), AF-T20 Safe to distribute (980), AF-T22 Polish and release 1.0 (970) |

## 5. Out of scope (not before this milestone)
Permanent exclusions are in `SPEC.md` §2.2. Consumer adoption is each consumer repo's own story.

## 6. Current verified state
Built and tested: background cleanup, crop framing, static and skinned mesh normalisation, the CLI (E1-E3 in SPEC.md,
commits c209afd to fddafad).

## 7. Decision record
- 2026-11-30 — MAT-T476 consolidation: 0 open before (the repo was not in the ticket database); built work recorded
  as 3 closed epics, 6 stories; 1 open epic with 3 features and 5 tasks; one milestone, the finished product.
