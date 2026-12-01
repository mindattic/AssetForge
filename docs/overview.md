# AssetForge

**Work in progress.** Shared art-pipeline tooling for MindAttic projects — background/whitespace cleanup,
portrait crop framing, and mesh reparent/rescale/reyaw normalization. One engine, consumed by every
project's own CLI wrapper instead of re-solved per repo.

## Scope

In `docs/ECOSYSTEM.md` (the workspace's source) AssetForge owns the **art pipeline** platform concern: every project's
image cleanup, crop framing and mesh normalisation goes through it instead of being re-solved per repo. The complete
product is written down in [`SPEC.md`](SPEC.md); the current finish line is [`RELEASE.md`](RELEASE.md).

## Install

The CLI is installed by the shared run menu (`run.bat`, or `run.ps1`; MAT-T279):

- `run.bat`, then `1` (Redeploy), or `.\run.ps1 -Redeploy`, builds and installs both configurations:
  - `R:\MindAttic\Apps\AssetForge\Release\assetforge.exe`: self-contained, single file. **This is the copy projects
    call.** It needs no .NET install.
  - `R:\MindAttic\Apps\AssetForge\Debug\assetforge.exe`: framework-dependent, for trying a change.
- `.\run.ps1 -Redeploy -DryRun` prints what would be built without building.

Call it by its full path, `R:\MindAttic\Apps\AssetForge\Release\assetforge.exe`, or put that folder on `PATH`.
## Packages

- `MindAttic.AssetForge` — the library.
  - Background cleanup (Color-to-Alpha un-mixing, border-vs-enclosed blob erasure).
  - Portrait crop framing (`face_crop`/`figure_crop` heuristics).
  - Mesh normalization (reparent/recenter, rescale to a target length, yaw) — generalizes
    `UnitySolarSystem`'s `ShipModels.Normalise()` runtime fix-up into an offline step; imports anything
    AssimpNet reads (fbx, obj, ...), exports binary glTF (`.glb`).
- `MindAttic.AssetForge.Cli` (`assetforge`) — command-line wrapper over the library:

  ```
  assetforge clean <input.png> <output.png> [--fuzz 3] [--hole-area 2] [--mode Auto|BorderOnly|Skip] [--border-width 12] [--dilate 2]
  assetforge crop  <input.png> [--kind Face|Figure]
  assetforge cut   <input> <output.png> [--method Tolerance|Unmix] [--canvas 1024] [--tolerance N] [--feather N] [--hole-area 0.005]
  assetforge mesh normalize <input> <output.glb> [--engine gltf|unity|unreal|godot|<profile.json>] [--pivot Center|Base] [--yaw 0] [--target-length 1] [--axis LargestDimension|X|Y|Z] [--no-recenter] [--no-scale]
  ```

## Status

First consumer: GridGameGaiden's new-portrait import pipeline. Mesh normalization is built and tested
(including against a real `UnitySolarSystem` ship FBX, read-only — nothing in that repo has been changed
yet) but not yet wired into any game's actual loading code or asset set.

## Known limitation

`BackgroundMode.Auto`'s small-enclosed-blob erasure can still misfire on art with fine internal line work
(crosshatching, panel cracks) that are a similar stroke width to the subject's own outline — the lines
can fragment one large pale region into many small, individually "small enough" pockets. There is no
general automatic fix for this that doesn't risk bridging real background through the outline itself
(tried and reverted — see git history); per-file review and a `BorderOnly`/`Skip` mode override remains
the intended answer for images that hit this.

## Licences

Every package the installed CLI ships, checked against the package's own nuspec in the NuGet cache (AF-T21). All
allow Release builds and redistribution; none needs a paid licence.

| Package | Version | Licence | Notes |
|---|---|---|---|
| `SixLabors.ImageSharp` | 2.1.13 | Apache-2.0 | Pinned on purpose: 2.1.x is the last Apache-2.0 line; 3.x and later use the Six Labors Split License, which needs a paid licence for many commercial uses (SPEC 2.2). Known advisories NU1902/NU1903 are accepted for owner-made art only (`Directory.Build.props`). |
| `AssimpNet` | 5.0.0-beta1 | MIT (wrapper) | Ships the native Open Asset Import Library (`assimp.dll` and the Linux and macOS builds), BSD-3-Clause; both notices are in the package's `License.txt`, which a redistributed binary should carry. |
| `SharpGLTF.Toolkit`, `SharpGLTF.Runtime`, `SharpGLTF.Core` | 1.0.7 | MIT | |
| .NET runtime and `System.Text.Json` | 10 | MIT | The Release install is self-contained, so the runtime ships with it. |

Do not move `SixLabors.ImageSharp` to 3.x or later: that is a commercial-licence dependency the SPEC rules out.
