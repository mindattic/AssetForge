---
codex: 1
project: AssetForge
code: AF
layer: stories
status: living
updated: 2026-11-30
---
<!-- GENERATED from MindAttic.Tickets/data/Tickets.db by `tickets db render`. Do not edit: this file is rewritten from the database; change stories and tickets with the tickets CLI. -->

# AssetForge — User Stories
> ✅ done (shipped & tested) · 🟡 partial · ⬜ planned. Every ✅ cites the test.

## Priority backlog
_Nothing recorded yet._

## Tickets
> Permanent log of every change and fix — this repo's ticket system. Rows are append-only: never
> delete or reword one; only move its Status (open → closed / wont-do) and fill in Ref. Status is
> a word, not a glyph, so tickets don't count toward the story index. Keep this section last.

| ID | Date | Type | Status | Summary | Ref |
|---|---|---|---|---|---|
| AF-T1 | 2026-11-30 | docs | closed | Start the permanent ticket log in the ticket database | — |
| AF-T2 | 2026-11-30 | feature | closed | Portraits and sprites come out with clean alpha and consistent framing | built: c209afd |
| AF-T3 | 2026-11-30 | feature | closed | Background removed from art, with a per-file override where line work defeats the heuristic | built: c209afd |
| AF-T4 | 2026-11-30 | feature | closed | As a project pipeline, I want a background removed with clean alpha (Color-to-Alpha un-mixing, border vs enclosed blob erasure), so that art drops into a game as is | built: BackgroundCleaner.cs, c209afd |
| AF-T5 | 2026-11-30 | feature | closed | As an artist, I want Auto, BorderOnly or Skip per file, so that fine internal line work is never erased | built: BackgroundMode, docs/overview.md Known limitation |
| AF-T6 | 2026-11-30 | feature | closed | Face and figure crops framed the same way across projects | built: c209afd |
| AF-T7 | 2026-11-30 | feature | closed | As a project pipeline, I want a face or figure crop rectangle for a portrait, so that every portrait is framed alike | built: PortraitCropper.cs |
| AF-T8 | 2026-11-30 | feature | closed | Any mesh comes out centred, scaled and facing forward as real glTF 2.0 | built: 6d03cc9 |
| AF-T9 | 2026-11-30 | feature | closed | Reparent, recenter, rescale and yaw any mesh Assimp reads, exported as binary glTF | built: 6d03cc9 |
| AF-T10 | 2026-11-30 | feature | closed | As a game pipeline, I want a mesh recentred, scaled to a target length and yawed, so that the runtime fix-up is not needed | built: MeshNormalizer.cs, 6d03cc9, 7e20da9 |
| AF-T11 | 2026-11-30 | feature | closed | As a game pipeline, I want the exported file to be valid glTF 2.0 with correct accessors and extension, so that engines import it | built: 3619b33, c338d4f, fddafad |
| AF-T12 | 2026-11-30 | feature | closed | Rigged and animated meshes normalised without breaking skinning | built: aa9f6a6 |
| AF-T13 | 2026-11-30 | feature | closed | As a game pipeline, I want skinned and animated glTF normalised natively, so that rigs and clips survive | built: GltfMeshNormalizer.cs, aa9f6a6 |
| AF-T14 | 2026-11-30 | feature | closed | Every pipeline step reachable from one command line | built: Program.cs |
| AF-T15 | 2026-11-30 | feature | closed | clean, crop and mesh normalize as one CLI over the library | built: MindAttic.AssetForge.Cli |
| AF-T16 | 2026-11-30 | feature | closed | As a project script, I want assetforge clean, crop and mesh normalize, so that no project re-implements them | built: Program.cs |
| AF-T17 | 2026-11-30 | feature | open | AssetForge is installed, licence-clean and documented so every project calls it instead of re-solving art steps | — |
| AF-T18 | 2026-11-30 | feature | closed | The assetforge CLI is installed from R: through the standard run menu | children done |
| AF-T19 | 2026-11-30 | chore | closed | Adopt the shared run.ps1/run.bat (Agency Write-RunPs1/Write-RunBat) so Redeploy installs the CLI to R:\MindAttic\Apps\AssetForge\{Debug,Release}; document the path in docs/overview.md | 694dd37 |
| AF-T20 | 2026-11-30 | feature | closed | Every dependency is under a licence that allows Release builds and distribution | children done |
| AF-T21 | 2026-11-30 | docs | closed | Confirm and record the licences of ImageSharp 2.1.13 (pinned to the Apache-2.0 era, e4b5a29), AssimpNet 5.0.0-beta1 and SharpGLTF 1.0.7; replace the stale v4 commercial-licence note in docs/overview.md | f232525 |
| AF-T22 | 2026-11-30 | feature | open | Docs current and the owner has run every step on real art | — |
| AF-T23 | 2026-11-30 | docs | closed | docs/overview.md names current consumers (GridGame.Unity, not GridGameGaiden), the R: install, licences and the known limitation; AGENTS.md purpose line updated | 10acdf5 |
| AF-T24 | 2026-11-30 | chore | open | Owner hands-on: run assetforge clean, crop and mesh normalize on real project art and accept the results | — |
| AF-T25 | 2026-11-30 | feature | closed | Every image clean-up and crop a project re-solves today (GridGame.Studio tools/remove_bg.py, tools/portrait_cut.py) is one AssetForge step | children done |
| AF-T26 | 2026-11-30 | feature | closed | As a project pipeline, I want one AssetForge step that removes a background (edge-connected flood fill with calculated tolerance, colour-to-alpha unmixing), trims whitespace and cuts and centres a portrait into its frame, so that GridGame.Studio's remove_bg.py and portrait_cut.py and any other project call AssetForge instead of keeping their own copies | f4b6b0c |
| AF-T27 | 2026-11-30 | feature | closed | One AssetForge step reparents, rescales and re-yaws meshes for any engine, so no project keeps its own import fix-ups | children done |
| AF-T28 | 2026-11-30 | feature | closed | As a game's import pipeline, I want AssetForge to reparent, rescale and re-yaw a mesh to my engine's conventions, so that I keep no mesh fix-up code of my own | 17cbc52 |
| AF-T29 | 2026-11-30 | feature | wont-do | MS-164 check #2 (exists) fails: assetforge installed at R:\MindAttic\Apps\AssetForge\Release | AF-T19 |
| AF-T30 | 2026-12-01 | feature | closed | Built membrane (R17): one Directory.Build.props gives the library, the CLI and the tests one language, warning and licence policy | c209afd, e4b5a29; comb MAT-T484 |
| AF-T31 | 2026-12-01 | chore | closed | Abstract and rebuild alpha bounds: AlphaBoundingBox moves out of BackgroundCleaner into a shared image helper that cleanup and portrait framing both call | 4c1e944 |
| AF-T32 | 2026-12-01 | chore | closed | Abstract and rebuild mesh normalisation: the bounds measure and translate-scale-rotate transform, written twice, computed once for the Assimp and glTF paths | 15f3bc7 |
| AF-T33 | 2026-12-01 | feature | closed | Membrane of E4: the R: install, clean-up and crop, engine mesh profiles, licence record and docs meet in one run from a scratch folder, before the owner signs off | 48ae226 |
| AF-T34 | 2026-12-01 | feature | closed | Membrane of F4.3: every command in the 1.0 docs runs as written against the installed CLI; the owner's sign-off requires it | 07c30e0 |
