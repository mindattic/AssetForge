# Code ledger: AssetForge

Every tracked source file and the ticket in this repo's tree that accounts for it (MAT-T484; method:
`mindattic-agent-standard/docs/build-up.md`). Regenerate with
`tickets ledger AssetForge`. Rows marked `assigned`
are written by agents and kept on regeneration; a folder row (ending in `/`) covers every file under it.

**Accounted: 18 of 18 files (100%).** Unseated: 0. Unaccounted: 0.

## Assigned

| Path | Ticket | How | Note |
|---|---|---|---|
| `Directory.Build.props` | AF-T30 | assigned | One build policy for library, CLI and tests (built membrane, R17); history named AF-T6, which it does not describe |
| `MindAttic.AssetForge.Cli/Program.cs` | AF-T16 | assigned | The assetforge clean, crop and mesh normalize command line |
| `MindAttic.AssetForge.Tests/BackgroundCleanerTests.cs` | AF-T3 | assigned | Proves Auto, BorderOnly and Skip cleanup (AF-T4, AF-T5) |
| `MindAttic.AssetForge.Tests/GltfMeshNormalizerTests.cs` | AF-T13 | assigned | Proves animations survive the glTF path |
| `MindAttic.AssetForge.Tests/MeshNormalizerTests.cs` | AF-T9 | assigned | Proves recenter, scale, yaw, axis and file round trip (AF-T10, AF-T11) |
| `MindAttic.AssetForge.Tests/PortraitCropperTests.cs` | AF-T7 | assigned | Proves face and figure crops |
| `MindAttic.AssetForge/Background/BackgroundCleaner.cs` | AF-T3 | assigned | Color-to-alpha cleanup, Auto, BorderOnly and Skip (AF-T4, AF-T5); the alpha bounds moved out under AF-T31 (R68) |
| `MindAttic.AssetForge/Background/ToleranceCleaner.cs` | AF-T26 | assigned | Edge-connected flood fill with a calculated tolerance, the port of GridGame.Studio's remove_bg.py (F4.4) |
| `MindAttic.AssetForge/Crop/PortraitCropper.cs` | AF-T7 | assigned | Face and figure crop boxes; history named AF-T6's feature, read |
| `MindAttic.AssetForge/Crop/PortraitFramer.cs` | AF-T26 | assigned | Cut and centre a figure on a square canvas, the port of GridGame.Studio's fit_canvas and figure_box (F4.4) |
| `MindAttic.AssetForge/Imaging/AlphaBounds.cs` | AF-T31 | assigned | The one owner of the alpha bounds and trim, called by cleanup (AF-T3) and framing (AF-T6) |
| `MindAttic.AssetForge/Mesh/AssimpGltfWriter.cs` | AF-T11 | assigned | SharpGLTF writer replacing Assimp's malformed gltf2 exporter |
| `MindAttic.AssetForge/Mesh/AssimpMeshNormalizer.cs` | AF-T9 | assigned | Assimp path: import, bake the shared transform into vertices, write glTF (F2.1); moved out of MeshNormalizer.cs under AF-T32 (R68) |
| `MindAttic.AssetForge/Mesh/EngineProfile.cs` | AF-T28 | assigned | Engine profiles: root pivot and engine units per metre, built-in or from JSON (AF-T27) |
| `MindAttic.AssetForge/Mesh/GltfMeshNormalizer.cs` | AF-T12 | assigned | glTF path: measure bounds, apply the shared transform above the scene roots (F2.2); its copy of the transform removed under AF-T32 (R68) |
| `MindAttic.AssetForge/Mesh/MeshNormalizer.cs` | AF-T32 | assigned | The options and the dispatch both mesh paths share (E2 AF-T8) |
| `MindAttic.AssetForge/Mesh/NormalizeTransform.cs` | AF-T32 | assigned | The one normalise transform (extent, recenter, scale, yaw) both paths apply (E2 AF-T8) |
| `run.bat` | AF-T19 | assigned | The shared run menu launcher (Write-RunBat, generated) |
| `run.ps1` | AF-T19 | assigned | The shared run menu: Redeploy installs the CLI to R:\MindAttic\Apps\AssetForge |

## Every file

| Path | Status | Ticket | From | Other tickets in its history |
|---|---|---|---|---|
| `Directory.Build.props` | accounted | AF-T30 | assigned |  |
| `MindAttic.AssetForge.Cli/Program.cs` | accounted | AF-T16 | assigned |  |
| `MindAttic.AssetForge.Tests/BackgroundCleanerTests.cs` | accounted | AF-T3 | assigned |  |
| `MindAttic.AssetForge.Tests/GltfMeshNormalizerTests.cs` | accounted | AF-T13 | assigned |  |
| `MindAttic.AssetForge.Tests/MeshNormalizerTests.cs` | accounted | AF-T9 | assigned |  |
| `MindAttic.AssetForge.Tests/PortraitCropperTests.cs` | accounted | AF-T7 | assigned |  |
| `MindAttic.AssetForge/Background/BackgroundCleaner.cs` | accounted | AF-T3 | assigned |  |
| `MindAttic.AssetForge/Background/ToleranceCleaner.cs` | accounted | AF-T26 | assigned |  |
| `MindAttic.AssetForge/Crop/PortraitCropper.cs` | accounted | AF-T7 | assigned |  |
| `MindAttic.AssetForge/Crop/PortraitFramer.cs` | accounted | AF-T26 | assigned |  |
| `MindAttic.AssetForge/Imaging/AlphaBounds.cs` | accounted | AF-T31 | assigned |  |
| `MindAttic.AssetForge/Mesh/AssimpGltfWriter.cs` | accounted | AF-T11 | assigned |  |
| `MindAttic.AssetForge/Mesh/AssimpMeshNormalizer.cs` | accounted | AF-T9 | assigned |  |
| `MindAttic.AssetForge/Mesh/EngineProfile.cs` | accounted | AF-T28 | assigned |  |
| `MindAttic.AssetForge/Mesh/GltfMeshNormalizer.cs` | accounted | AF-T12 | assigned |  |
| `MindAttic.AssetForge/Mesh/MeshNormalizer.cs` | accounted | AF-T32 | assigned |  |
| `MindAttic.AssetForge/Mesh/NormalizeTransform.cs` | accounted | AF-T32 | assigned |  |
| `run.ps1` | accounted | AF-T19 | assigned |  |
