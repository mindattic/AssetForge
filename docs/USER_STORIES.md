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
| AF-T35 | 2026-12-03 | fix | closed | Use the Release folder: one flat Release deploy, no C:\Apps or Debug/Release paths (MAT-T550) | 014ca9e |
| AF-T36 | 2026-12-03 | chore | open | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | — |
| AF-T37 | 2026-12-03 | chore | closed | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | children done |
| AF-T38 | 2026-12-16 | feature | open | Download/unzip free (CC0/CC-BY/royalty-free) asset bundles, index in library.db with licences, search, usage and credits | — |
| AF-T39 | 2026-12-16 | chore | open | Where a non-epic ticket filed without a parent is seated and flagged, so none enters the plan unseated; move its children to where they really belong | — |
| AF-T40 | 2026-12-16 | feature | closed | Asset library catalog: R:\Assets\library.db SQLite + FTS5 schema (sources, packs, files, usages, licences, files_fts) with open/create and typed read/write API, tests written | ce42517 |
| AF-T41 | 2026-12-16 | feature | closed | Asset library licence gate: LicencePolicy classifies licence text/ids (CC0/PD, CC-BY tracked, OFL, royalty-free commercial e.g. Sonniss GDC accepted; NC/ND/SA/unknown/copyrighted rejected; non-redistributable flagged) and detects a pack's licence from its LICENSE files, tests written | d570e9a |
| AF-T42 | 2026-12-16 | feature | closed | Asset library probes: file kind from extension/folder, audio duration/channels/sample rate (wav, ogg, flac, mp3, aiff), image dimensions (ImageSharp Identify), mesh triangle count (existing AssimpNet), tests written | 79b5de7 |
| AF-T43 | 2026-12-16 | feature | closed | Asset library Unity probe: list a .unitypackage's assets (tar.gz GUID folders with pathname) and flag .prefab files (packed or loose) that contain a ParticleSystem as vfx-prefab, tests written | 83ce870 |
| AF-T44 | 2026-12-16 | feature | closed | Asset library indexer: walk R:\Assets\<source>\<pack>, run probes, derive tags from names/folders/metadata, sha256 hash with duplicate_of dedupe, incremental by size+mtime, licence per pack via LicencePolicy (unknown => quarantined), tests written | 8d8b555 |
| AF-T45 | 2026-12-16 | feature | closed | Asset library usage tracking, credits writer and audit: record which files each game uses, write a game's credits list with every required attribution, and audit quarantined/unknown/non-redistributable files, tests written | 695ce90 |
| AF-T46 | 2026-12-16 | feature | closed | Asset library CLI: assetforge library index/search/show/use/credits/audit with JSON output and --root/--db options, plus the docs/overview.md Library section | ab7e100 |
| AF-T47 | 2026-12-16 | feature | closed | Asset library fetch infrastructure: IFetchAdapter registry and `assetforge library fetch <source> [--dry-run] [--pack x] [--max-gb N]`, resumable HTTP downloads (Range + .part), per-host polite rate limit and User-Agent, robots.txt check, free-space guard, safe unzip into R:\Assets\<source>\<pack>, fetch state in packs, index after each pack, tests written | d3140eb |
| AF-T48 | 2026-12-16 | feature | open | Asset library: index the existing R:\Assets content as-is (nothing moved or deleted), with a sources registry giving each existing folder its real licence; personal-use downloads (Humble Bundle books/OSTs etc.) stay quarantined; run the index and report counts | — |
| AF-T49 | 2026-12-16 | feature | closed | Asset library Sonniss source: register Sonniss GDC Game Audio Bundles (royalty-free, commercial OK, not redistributable) and import local bundle zips, starting with C:\Users\ryand\Downloads\Sonniss.com-GDC2026-GameAudioBundle1of5.zip, into R:\Assets\Sonniss\<year>-<part>\, indexed as sfx | 390bd8a |
| AF-T50 | 2026-12-16 | feature | open | Asset library Sonniss download: fetch every Sonniss GDC Game Audio Bundle 2015-2026 (all parts) from sonniss.com's official links only, resumable, into R:\Assets\Sonniss\<year>\<part>, skipping parts already imported | — |
| AF-T51 | 2026-12-16 | feature | open | Asset library Kenney adapter: fetch all Kenney packs (CC0) incl. the Particle Pack, each into R:\Assets\Kenney\<pack>, licence cc0 from each pack's License.txt, indexed | — |
| AF-T52 | 2026-12-16 | feature | open | Asset library Quaternius adapter: fetch Quaternius's CC0 model packs (characters, animated, nature, props) into R:\Assets\Quaternius\<pack>, licence cc0, meshes indexed with tri counts | — |
| AF-T53 | 2026-12-16 | feature | open | Asset library Poly Haven adapter: fetch CC0 textures, HDRIs and models via the official api.polyhaven.com (one resolution, default 2k) into R:\Assets\PolyHaven\<type>\<asset>, with tags from the API's categories/tags | — |
| AF-T54 | 2026-12-16 | feature | closed | Asset library ambientCG adapter: fetch CC0 PBR materials, HDRIs and decals via the official ambientcg.com API v2 (default 2K-JPG zip) into R:\Assets\ambientCG\<asset>, tags from the API | 4094a5a |
| AF-T55 | 2026-12-16 | feature | open | Asset library OpenGameArt adapter: fetch curated OpenGameArt CC0 and CC-BY collections into R:\Assets\OpenGameArt\<collection>\<entry>, per-entry licence and author attribution recorded (SA/GPL/NC entries skipped) | — |
| AF-T56 | 2026-12-16 | feature | closed | Asset library GitHub VFX adapter: fetch Brackeys' VFX bundle and other CC0/MIT-for-assets Unity particle-prefab repos from GitHub (official API zipball), licence from GitHub's licence API + LICENSE file, particle prefabs indexed as vfx-prefab | a824c56 |
| AF-T57 | 2026-12-16 | feature | open | Asset library Freesound adapter: fetch CC0 sounds via the official Freesound API v2 using the owner's API key; with no key configured the task stops and asks the owner for one | — |
| AF-T58 | 2026-12-16 | feature | open | Asset library itch.io adapter: fetch a curated list of free CC0 asset packs from itch.io (sfx, vfx/particles, sprites, UI, fonts) into R:\Assets\itch\<creator>-<pack>, licence verified per pack | — |
| AF-T59 | 2026-12-16 | feature | open | Research list: docs/research/unity-asset-store-free-vfx.md naming Unity Asset Store FREE particle-system VFX packs (Unity Particle Pack, Cartoon FX Remaster Free, Hovl Studio free packs, etc.) with publisher, URL, prefab count and licence notes, for the owner to add to My Assets | — |
| AF-T60 | 2026-12-16 | feature | closed | Asset library Unity Asset Store importer: `assetforge library fetch unity-asset-store` reads .unitypackage files from the Unity Asset Store cache (%APPDATA%\Unity\Asset Store-5.x\<publisher>\<category>\<pack>.unitypackage), extracts each into R:\Assets\UnityAssetStore\<publisher>\<pack>, licence unity-asset-store-eula (not redistributable), particle prefabs indexed as vfx-prefab | f5c526c |
| AF-T61 | 2026-12-16 | feature | open | Curated/by-request fetch from free SFX sites whose terms allow game use; Epidemic Sound rejected | — |
| AF-T62 | 2026-12-16 | feature | open | Owner 2026-12-16: 'Asset.Forge and Asset.Trove ... its not specific to MindAttic; its specific to Assets as they relate to video games'. (1) Rename the AssetForge repo and product to Asset.Forge: folder D:\Projects\MindAttic\Asset.Forge, solution, namespaces, CLI name, Release folder, the orchestrator and tickets repo registry, docs and AGENTS.md. Update consumers: MindAttic.MeshViewer, GridGame.Unity/Studio, SpaceGod.Unreal, Convergence.Game docs and memory. (2) Create the Asset.Trove repo for the asset library: move LibraryDb and the AF-T40 catalog code, AF-T38 (the free-asset hunt into R:\Assets, licences, library.db, usages, credits for both Convergence games) and its tests. Asset.Forge keeps the shaping tools (clean, crop, cut, mesh normalize). Asset.Trove's CLI: trove search/credits/usage. Never delete anything in R:\Assets. No backcompat shims. | — |
| AF-T63 | 2026-12-17 | feature | closed | App icon in assets\ (part of MAT-T703): an anvil with a spark | MAT-T704 |
| AF-T64 | 2026-12-17 | feature | closed | The app's exe carries its own icon (ApplicationIcon on its assets icon), so the taskbar, window and MindAttic Apps shortcut stop showing the stock icon; part of MAT-T703 | 12f8297 |
| AF-T65 | 2026-12-18 | fix | closed | The MindAttic Apps shortcut ran assetforge.exe with no args, which printed usage and exited 1 at once; deploy writes console.bat (help, then a prompt in the deploy folder) and the shortcut opens it (MAT-T715) | e78a93e |
| AF-T66 | 2026-12-22 | fix | closed | LibraryDb.Open reports a brand-new catalog as deleted and recreated (WAL makes the file non-empty before the version check), and deletes any SQLite file of another schema version, so a wrong --db path would wipe another app's database | 1d47d6d |
| AF-T67 | 2026-12-22 | fix | closed | The library indexer hashes and catalogues .git internals and __MACOSX zip leftovers (CAB-3025: a 1.8 GB git pack file); folders and files whose name starts with a dot, and __MACOSX, are left out | 8998b87 |
| AF-T68 | 2026-12-22 | fix | closed | MeshProbe imports in-process, so a model that crashes native Assimp (23 known in R:\Assets\Free, MV-T93) kills 'assetforge library index' and loses its open batch, and the next run hits the same file: count triangles in a child process with a timeout and leave a crasher's count empty | 12ebc4d |
| AF-T69 | 2026-12-22 | fix | closed | Assimp writes a debug dna.txt into the current folder for every .blend it imports, so 'assetforge library index' litters the folder it is run from: the mesh worker runs in the temp folder | d447e9e |
| AF-T70 | 2026-12-22 | fix | closed | A stopped library index lost up to 500 files of work: it now also saves every 10 seconds, so a rerun carries on | 60e6087 |
| AF-T71 | 2026-12-22 | fix | closed | The library index hashes files with 4 MB sequential reads, not 4 KB ones, so a busy hard disk no longer slows it to 1-2 MB/s | 0bb0099 |
| AF-T72 | 2026-12-22 | fix | closed | Sounds from a sound-effect or music collection take their kind from the collection, not from the 60 second rule | 19ee563 |
| AF-T73 | 2026-12-22 | fix | closed | A library index run reads files before it opens its transaction, so other library commands work while it runs | 6ba4672 |
| AF-T74 | 2026-12-23 | chore | open | Fetch the whole ambientCG library (about 54 GB) into R:\Assets with library fetch ambientcg | — |
| AF-T75 | 2026-12-23 | fix | closed | A model whose triangle count timed out on a busy disk is saved without a count and never tried again; one timeout makes the next ones time out too, because the new worker's start-up counts against the next file's minute | 388d7fc |
| AF-T76 | 2026-12-23 | fix | closed | Indexing one pack walks every folder of the store and compares every file in the catalog, so a fetched pack takes minutes on a busy disk | 9f20519 |
| AF-T77 | 2026-12-23 | fix | closed | Poly Haven fetch gets nothing: its file host cannot serve robots.txt (521), and failed packs are only reported when the whole run ends | 6387070 |
| AF-T78 | 2026-12-23 | feature | open | Asset library: catalogue Unity VFX Graph files (.vfx) and Godot particle scenes (.tscn) as visual effects; they are classed as other today | — |
