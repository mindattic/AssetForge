# AssetForge

Shared art-pipeline tooling for MindAttic projects: background cleanup, portrait framing and mesh normalisation. One
engine and one command line, called by every project's own import scripts instead of each repo re-solving the same
steps.

## Scope

In `docs/ECOSYSTEM.md` (the workspace's source) AssetForge owns the **art pipeline** platform concern: every project's
image cleanup, crop framing and mesh normalisation goes through it instead of being re-solved per repo. The complete
product is written down in [`SPEC.md`](SPEC.md); the current finish line is [`RELEASE.md`](RELEASE.md).

## Install

The CLI is installed by the shared run menu (`run.bat`, or `run.ps1`; MAT-T279):

- `run.bat`, then `2` (Redeploy), or `.\run.ps1 -Redeploy`, builds Release and installs it
  (what `/release` does) at `<Release folder>\AssetForge\assetforge.exe` (`R:\Apps\AssetForge` here): self-contained,
  single file. **This is the copy projects call.** It needs no .NET install.
- `.\run.ps1 -RunDebug` (not on the menu) builds Debug and runs it from the repo's `bin` folder, for trying a change;
  Debug is never deployed.
- `.\run.ps1 -Redeploy -DryRun` prints what would be built without building.

Call it by its full path, `<Release folder>\AssetForge\assetforge.exe`, or put that folder on `PATH`. Every
command prints one line of JSON on success and `assetforge: <message>` on stderr with exit code 1 on failure.

## Packages

- `MindAttic.AssetForge`: the library.
  - Background cleanup: Color-to-Alpha un-mixing with border-versus-enclosed blob erasure (`BackgroundCleaner`), and
    edge-connected flood fill with a calculated tolerance (`ToleranceCleaner`).
  - Portrait framing: face and figure crop boxes (`PortraitCropper`), and cutting and centring a figure on a square
    transparent canvas (`PortraitFramer`). The figure's alpha bounds have one owner, `Imaging/AlphaBounds`.
  - Mesh normalisation: recenter, rescale to a target length and yaw, with engine profiles. Anything AssimpNet reads
    (fbx, obj, ...) and glTF in; glTF 2.0 out (binary `.glb` when the output path ends in `.glb`, else `.gltf`). Both mesh paths apply one transform (`NormalizeTransform`).
  - Asset library catalog (AF-T40): `Library/LibraryDb` opens `R:\Assets\library.db` (the root is `LibraryOptions`)
    with SQLite tables for licences, sources, packs, files and per-game usages, and an FTS5 index over each file's path
    words and tags kept in step by triggers. Typed upserts and reads, and `Search(words, filter)` with kind, maximum
    seconds, licence and quarantine filters, ranked by bm25 with the licence in force (the pack's, else the source's)
    joined. No migrations: a catalog of another schema version is recreated and `RecreatedReason` says so.
  - Asset library (`Library/`, AF-T38): a SQLite catalog of the free game assets under `R:\Assets` (`LibraryDb`).
    - Licence gate (`LicencePolicy`, `LicenceDetector`, AF-T41): CC0, public domain, CC-BY, OFL, MIT, Sonniss GDC and the
      Unity Asset Store EULA are usable (the last two never redistributable); NC, ND, SA, GPL, personal-use and
      all-rights-reserved are rejected; no licence text, or texts that disagree, is unknown and never used.
    - Probes (`Library/Probes/`, AF-T42): kind from extension, path words and length; length, channels and sample rate from
      WAV, AIFF, FLAC, Ogg and MP3 headers (no ffmpeg); image size without decoding; mesh triangle count (Assimp, up to
      256 MB). What cannot be read stays empty. Images and meshes here are downloads, not owner-made art: only headers are
      read, but Assimp and ImageSharp do parse them, so fetch only from the sources the licence gate accepts.
    - Unity probe (`PrefabProbe`, `UnityPackageProbe`, AF-T43): lists a `.unitypackage` without extracting it and marks
      prefabs holding a particle system or a VFX Graph effect as `vfx-prefab` (a binary prefab is unknown). `Extract`
      writes only into a new folder, skips paths that would leave it and stops at a byte limit.
    - Indexer (`LibraryIndexer`, `Tagger`, AF-T44): walks `<root>\<source>\<pack>\` (loose files of a source are its pack
      `_root`), reads only files whose size or write time changed, tags them, links byte-for-byte duplicates and
      quarantines every file without an accepted licence, with the reason. It writes only the catalog, never the store. A
      file gone from disk leaves the catalog unless a game uses it.
    - Usages (`LibraryDb.Use`, `Credits`, `Audit`, AF-T45): a game's use of a file is recorded per cue and refused for a
      quarantined file; credits list every pack that needs attribution and thank the rest; the audit names used files that
      are not allowed, not redistributable, gone from disk, or the same content under two cues.
- `MindAttic.AssetForge.Cli` (`assetforge`): the command line over the library.

## Commands

```
assetforge clean <input.png> <output.png> [--fuzz 3] [--hole-area 2] [--mode Auto|BorderOnly|Skip] [--border-width 12] [--dilate 2]
assetforge crop  <input.png> [--kind Face|Figure]
assetforge cut   <input> <output.png> [--method Tolerance|Unmix] [--canvas 1024] [--tolerance N] [--feather N] [--hole-area 0.005]
assetforge mesh normalize <input> <output.glb> [--engine gltf|unity|unreal|godot|<profile.json>] [--pivot Center|Base]
                          [--yaw 0] [--target-length 1] [--axis LargestDimension|X|Y|Z] [--no-recenter] [--no-scale]
```

### clean

Removes a flat background by Color-to-Alpha un-mixing and trims the result to the figure. An image that already has
partial alpha is only trimmed. Prints
`{"knockout":true,"originalWidth":1104,"originalHeight":1104,"trimmedWidth":804,"trimmedHeight":1009}`.

### crop

Prints the square crop box (`--kind Face`, the default: head and upper body; `--kind Figure`: the whole figure padded
4%) in source pixels, for example `{"left":190,"top":0,"right":613,"bottom":423,"imageWidth":804,"imageHeight":1009}`.
A Figure box can extend past the image edges (negative left or top) when the figure fills the image.

### cut

The one clean-up-and-frame step (AF-T26): removes the background, trims to the figure and centres it on a transparent
square canvas (1024 by default, GridGame's portrait rule GG-T352).

- `--method Tolerance` (the default) is GridGame.Studio's `tools/remove_bg.py`: the background colour is the median of
  the border pixels; the tolerance is calculated from the distance histogram (or `--tolerance`); only background
  connected to the image edge is erased, plus enclosed pockets of near-pure background at least `--hole-area` percent of
  the image; the edge is feathered over `--feather` (default tolerance / 2, at least 6) and defringed.
- `--method Unmix` uses `clean`'s Color-to-Alpha un-mixing instead (`--hole-area` default 2).
- Framing is GridGame.Studio's `fit_canvas`: an image already the canvas size is kept pixel for pixel (placement
  included); any other is cut to its figure, scaled down only if larger than the canvas, and centred.

Prints the cut's measurements, the canvas and the figure's box as canvas fractions, for example
`{"cut":{"method":"Tolerance","background":[238,236,230],"tolerance":10,"feather":6,"enclosedPockets":0,"erased":0.6942},"canvas":1024,"figure":{"x":0.1074,"y":0.0068,"w":0.7852,"h":0.9854},"outputPath":"..."}`.

### mesh normalize

Recenters the mesh on its pivot, scales the chosen extent (`--axis`) to `--target-length` and turns it `--yaw` degrees
about the vertical, then writes glTF 2.0. Prints `{"normalized":true,"outputPath":"...","engine":"gltf","pivot":"Center","targetLengthMetres":1}`;
`outputPath` is the file written, exactly the path given.

- **Engine profiles** (`--engine`, AF-T28): the output is always glTF (metres, +Y up, front +Z), and each engine's own
  glTF importer converts axes from there, so a profile never rotates the mesh. It sets where the root sits and what
  unit `--target-length` is in:

  | Profile | Root (`--pivot`) | `--target-length` unit |
  |---|---|---|
  | `gltf` (default) | `Center`: the bounding box's centre | metres |
  | `unity` | `Base`: the centre of the bottom face, standing on the ground | metres (1 unit) |
  | `godot` | `Base` | metres |
  | `unreal` | `Base` | centimetres (1 unit), divided by 100 into the glTF's metres |

  A project with other conventions passes its own profile file: `--engine my-engine.json` with
  `{"name": "my-engine", "unitsPerMetre": 100, "pivot": "Base"}`. `--pivot` overrides the profile's root. Facing a
  purchased pack the right way is the per-pack `--yaw` (Kenney's packs commonly need 180).
- **Skinned and animated glTF** is read and written natively (SharpGLTF): the transform is applied above the scene's
  root nodes, so skins and clips play unchanged. A skinned mesh node at the scene root follows its joints instead.

### library

The asset library (AF-T38): find a free game asset by what it is, use only what its licence allows, and credit it.

- **Store**: `<root>\<source>\<pack>\...`, unzipped; the root is `R:\Assets` unless `--root` names another. Commands never
  change it.
- **Catalog**: `<root>\library.db` (`--db` for another file), SQLite: `licences`, `sources`, `packs`, `files` (kind,
  format, size, hash, length, dimensions, triangles, tags, quarantine reason), `usages` (game, cue, file) and a
  full-text index. A catalog of another schema version is recreated empty; a file that is not a catalog is refused.
- **Known sources** (AF-T48): `Library/Data/known-sources.json` says which source each folder already in the store came
  from, whether the folder is one pack or holds packs, and its licence as checked by hand. A licence there that forbids
  use, or `unknown`, holds whatever the folder's own files say (a repo's MIT file often covers only its code); otherwise
  the pack's own files come first. A folder it does not list is `<source>\<pack>` and needs a licence file of its own.
- **Fetching** (AF-T47): `library fetch <source>` downloads a source's packs into `<source>\<pack>` and indexes each;
  `--dry-run` only lists them with their licences, `library sources` lists the sources. `sonniss` (AF-T49)
  imports GDC bundles already on disk (`--from <zip or folder>`): a part's zip is one pack, and so is the folder of a year's
  torrent (AF-T50). `kenney` (AF-T51) imports the `kenney_*.zip` files you downloaded (from your Downloads folder unless
  `--from` names another) and the pack folders of the unpacked All-in-1 bundle; kenney.nl bars programs, so it never opens
  the site. What is imported is copied and stays where it was.
  `ambientcg` (AF-T54) takes materials, decals and HDRIs in 2K from its API, one pack per asset; name one with `--pack`
  or cap the run with `--max-gb`. `polyhaven` (AF-T53) takes textures, HDRIs and models in 2K from Poly Haven's API
  (powered by Poly Haven), and `unityassetstore` (AF-T60) unpacks the packages in Unity's Asset Store cache on this PC, one
  pack each. `opengameart` (AF-T55) takes the CC0 and CC-BY entries of OpenGameArt collections, one pack each under the
  licence and credit its own page states, 10 s between requests; `--from` names another collection, entry or list file. The
  site bars Claude's clients, so a person starts it. `githubvfx` (AF-T56) takes the visual effect repositories listed in
  `github-vfx-repos.json`, each checked by hand and pinned to a commit. A pack the store already holds in a registered folder is not fetched again. Each fetched pack gets a `SOURCE.txt` with its page, licence and tags. It obeys robots.txt (one a host cannot serve
  stops the run, unless the source's published terms allow the downloads, as Poly Haven's do), logs a pack that fails at once, waits 2 s between requests to a host, resumes broken downloads, refuses packs the licence
  gate does not accept and zips with unsafe entries, keeps 50 GB of the drive free, and stops at `--max-gb`. Unfinished
  work is in `<source>\.fetch`. It only adds folders: a newer version of a pack is reported, not fetched over the old one.
- **Licence gate**: a pack's licence is what its own licence, readme, credits or SOURCE files say, else its source's. Accepted: CC0,
  public domain, CC-BY, OFL, MIT, Sonniss GDC, Unity Asset Store EULA. Everything else, and a CC-BY, OFL or MIT pack whose
  author is not named, is quarantined: left out of searches and refused by `use`.

```
assetforge library index   [--pack <source>/<pack>]
assetforge library sources
assetforge library fetch   <source> --pack <pack> --max-gb 20 [--dry-run]
assetforge library search  "sword swing" --kind sfx --max-seconds 2 --licence cc0 --limit 20 [--include-quarantined]
assetforge library show    1234
assetforge library use     my-game Kenney/impact-sounds/Audio/hit.ogg sword-hit
assetforge library credits my-game --out credits.md [--format md|txt]
assetforge library audit
```

- `index` prints counts: `{"packs":1,"added":16,"updated":0,"unchanged":0,"removed":0,"missingInUse":0,"unreadable":0,"quarantined":0,"duplicates":0}`.
- `index` counts triangles in a child process, because some damaged models crash the native importer. A model that crashes
  it, or takes over a minute, is named on stderr and catalogued without a count (AF-T68); one that took
  too long is tried again by the next run (AF-T75).
- `search` finds files whose path words or tags start with every word given. `--kind` is one of `sfx`, `music`,
  `vfx-prefab`, `vfx-texture`, `sprite`, `mesh`, `texture`, `material`, `font`, `icon`, `shader`, `anim`, `other`.
- `show` and `use` take a file's id, its full path, or its path under the root. `use` replaces the file a cue had, and warns
  when the file must stay in a private repo.
- `credits` prints the text in its JSON, or writes it to `--out`. `audit` exits 1 when a game uses a file it may not.

## Consumers

- GridGame.Unity's portrait art (`Assets/Convergence/Resources/Portraits`), through GridGame.Studio's import tools,
  which are to call `assetforge cut` instead of their own `remove_bg.py` and `portrait_cut.py` copies (GGS-T72).
- SpaceGod.Unreal's purchased-mesh imports call `assetforge mesh normalize --engine unreal` (US-T1087).

Each consumer's adoption is a story in its own repo that requires AssetForge's E4 (AF-T17).

## Known limitation

`BackgroundMode.Auto`'s small-enclosed-blob erasure can still misfire on art with fine internal line work
(crosshatching, panel cracks) that are a similar stroke width to the subject's own outline: the lines can fragment one
large pale region into many small, individually "small enough" pockets. There is no general automatic fix for this
that doesn't risk bridging real background through the outline itself (tried and reverted; see git history); per-file
review and a `BorderOnly`/`Skip` mode override remains the intended answer for images that hit this.

## Licences

Every package the installed CLI ships, checked against the package's own nuspec in the NuGet cache (AF-T21). All
allow Release builds and redistribution; none needs a paid licence.

| Package | Version | Licence | Notes |
|---|---|---|---|
| `SixLabors.ImageSharp` | 2.1.13 | Apache-2.0 | Pinned on purpose: 2.1.x is the last Apache-2.0 line; 3.x and later use the Six Labors Split License, which needs a paid licence for many commercial uses (SPEC 2.2). Known advisories NU1902/NU1903 are accepted for owner-made art only (`Directory.Build.props`). |
| `AssimpNet` | 5.0.0-beta1 | MIT (wrapper) | Ships the native Open Asset Import Library (`assimp.dll` and the Linux and macOS builds), BSD-3-Clause; both notices are in the package's `License.txt`, which a redistributed binary should carry. |
| `SharpGLTF.Toolkit`, `SharpGLTF.Runtime`, `SharpGLTF.Core` | 1.0.7 | MIT | |
| `Microsoft.Data.Sqlite`, `Microsoft.Data.Sqlite.Core` | 10.0.16 | MIT | The asset library catalog. Brings `SQLitePCLRaw.bundle_e_sqlite3` 2.1.14 (Apache-2.0), whose bundled native SQLite (public domain) has FTS5 built in. 10.0.x because 11.x targets net10.0 only and the library also builds for net9.0. |
| .NET runtime and `System.Text.Json` | 10 | MIT | The Release install is self-contained, so the runtime ships with it. |

Do not move `SixLabors.ImageSharp` to 3.x or later: that is a commercial-licence dependency the SPEC rules out.
