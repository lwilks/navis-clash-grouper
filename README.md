# Spatial Clash Grouper

A C# add-in for **Autodesk Navisworks Manage 2027**, with deterministic, distance-based spatial grouping of existing Clash Detective results and a mutation-free preview.

**Download:** [v0.1.0 for Navisworks Manage 2027 (Windows x64)](https://github.com/lwilks/navis-clash-grouper/releases/tag/v0.1.0). The binary ZIP includes both add-in DLLs and installation instructions; no build is required.

**Verification:** The standalone tests passed on .NET Framework 4.8 and .NET 10. The maintainer confirmed production use and signed off on the [in-host acceptance checklist](docs/verification.md). Test on a disposable model copy before applying groups to your own project.

## Screenshot

![Spatial Clash Grouper in Navisworks Manage 2027 showing proximity settings and a preview of proposed clash groups](docs/images/spatial-clash-grouper.png)

## Features

- Select one or multiple existing Clash Detective tests; each test is clustered independently.
- Configure horizontal proximity, vertical proximity, maximum extent, XY/XYZ mode, and protection of existing groups.
- Input distances in metres, millimetres, feet, or inches. Document coordinates are converted through the installed SDK's `UnitConversion.ScaleFactor`.
- Preview native group names, memberships, clash counts, spatial centres, extents, and per-test protected/singleton/invalid counts before applying.
- Create native `ClashResultGroup` objects and move existing results with `TestsMove`; do not recreate clashes or set group statuses/assignments.
- Revalidate selected test state immediately before applying; verify actual group membership and result identities/scalar metadata afterward.
- Take full test copies before editing and attempt explicit, verified recovery on failure. Batch writes into a single native undo transaction where undo is enabled.
- Keep all Navisworks calls on its owning thread; run only the plain-data clustering calculation on a worker thread.

## Grouping Rules

All internal coordinates and generated names use **metres**. Input distance values use the selected input unit and your Windows decimal separator. Thousands separators are rejected. Changing the unit reinterprets the entered numbers; it does not convert their text values.

- **XY:** XY Euclidean distance must be at most the horizontal proximity. Z is ignored for both proximity and extent.
- **XYZ:** the same horizontal radius, plus absolute Z separation at most the vertical proximity. This is a horizontal-radius/vertical-band rule, **not** a spherical 3D radius.
- **Maximum extent:** the diagonal of the group's axis-aligned bounding box in the active dimensions, not a radius. It conservatively bounds all pairwise distances, preventing long transitive chains.
- Seed and candidate order is fixed by X, Y, Z, then ordinal clash GUID. Grouping is reproducible for identical IDs, coordinates, and settings, independent of input enumeration order.
- Singletons and invalid/nonfinite centres stay unchanged. Missing or duplicate eligible IDs, unsupported items, and unsafe hash-coordinate ranges fail clearly rather than silently changing membership.
- Existing groups are protected by default. Disabling protection makes their results eligible, but retains original groups, including emptied groups, to avoid deleting their comments or other group-level data. Aggregate group statuses/assignments may naturally change as membership changes.
- Names use the bounding-box midpoint and clash count, for example `SCG X=125.40 Y=82.00 Z=9.60 m | 24 clashes`. Case-insensitive collisions receive stable numeric suffixes.

See `docs/clustering-semantics.md` for algorithm details and complexity limits.

## Build and Test

Prerequisites: Windows, the .NET 10 SDK, .NET Framework 4.8 runtime, and Navisworks Manage 2027. The full SDK belongs at `<NavisworksInstallDir>\api`. NuGet restore uses this repository's `NuGet.Config`, not a modification of your user configuration.

```powershell
# Metadata-only checks; does not start Navisworks or modify a document.
powershell.exe -NoProfile -File .\scripts\Verify-Sdk.ps1

# Build the x64 net48 plug-in and the API-independent netstandard2.0 core.
dotnet build SpatialClashGrouper.sln -c Release

# Standalone tests need no Autodesk installation or license.
dotnet test .\tests\SpatialClashGrouper.Core.Tests -c Release

# Build, test, check the SDK, and stage a package; does not install it.
powershell.exe -NoProfile -File .\scripts\Build-Package.ps1
```

For a different installation location:

```powershell
dotnet build SpatialClashGrouper.sln -c Release '-p:NavisworksInstallDir=D:\Autodesk\Navisworks Manage 2027'
```

The SDK verifier intentionally uses Windows PowerShell 5.1 reflection-only loading; use `powershell.exe`, not `pwsh`. The test suite runs on both .NET 10 and .NET Framework 4.8, including the same runtime family as the add-in. Autodesk DLL references have copy-local disabled and are not redistributed.

## Install and Run

Close Navisworks first. Review the planned installation:

```powershell
powershell.exe -NoProfile -File .\scripts\Install-Plugin.ps1 -WhatIf
```

Then run the same command without `-WhatIf` from an elevated PowerShell, and confirm the installation. It copies only these application-owned DLLs, following the SDK's installation/deployment guide:

```text
<NavisworksInstallDir>/Plugins/SpatialClashGrouper.SCG/SpatialClashGrouper.SCG.dll
<NavisworksInstallDir>/Dependencies/SpatialClashGrouper.Core.dll
```

Start Navisworks Manage 2027, open a model copy with existing clash tests, and select **Add-Ins > Spatial Clash Grouper**. The plugin identifier is `SpatialClashGrouper.SCGR`. The folder name matches the assembly name, as required by the SDK. No ribbon customization or `.addin` manifest is required.

Select tests, configure distances, generate and review the preview, then apply. Preview grids are virtualized; selecting a proposed group shows its original clash GUIDs and centres on the Members tab. Changing settings or receiving document transaction/unit events invalidates the preview.

To uninstall, close Navisworks and remove the plugin directory and the `SpatialClashGrouper.Core.dll` dependency installed by this project. Do not remove Autodesk or other add-ins' files.

## Safety and Limitations

- Save a separate backup first. The add-in never automatically saves, runs clash tests, changes clash statuses/assignments, or rewrites saved viewpoints.
- SDK transactions do **not** support rollback. Recovery explicitly replaces selected tests with pre-edit copies, then commits the required transaction. Recovery is best effort; if it fails or cannot be verified, the error explicitly warns about possible partial modification. Do not overwrite the original file in that case.
- Undo is native Navisworks Undo, not a private undo stack. The confirmation warns when undo is disabled. Commit failures are reported as an uncertain document state, not successful recovery.
- Post-apply verification checks membership, result GUIDs, public scalar fields, comments/authors, assignment identities, centres, external-link scalar fields, and saved-viewpoint/redline **presence flags**. It does not claim byte-for-byte verification of opaque saved-viewpoint/redline content. Original native objects are moved without viewpoint setters; full fidelity must be checked in Navisworks.
- Reading/hashing document state and allocating recovery copies must happen on the host thread and can pause the interface on very large tests. Clustering is cancelable; snapshot reads and apply are deliberately not advertised as cancelable. No document writes occur until Apply.
- Large dense neighborhoods can still approach quadratic work. Hashing avoids a global all-pairs search but is not a worst-case linear-time guarantee. Full selected-test recovery copies require additional native memory.

## Layout

- `src/SpatialClashGrouper.Core`: immutable snapshots, deterministic spatial hash clustering, naming/preview, source-index tracking, and testable apply/recovery orchestration; no Autodesk references.
- `src/SpatialClashGrouper.Navisworks2027`: WPF interface, add-in entry point, unit conversion, API adapter, native moves, state fingerprints, and recovery copies.
- `tests/SpatialClashGrouper.Core.Tests`: algorithm/reference comparisons, workflow fault injection, deterministic naming, native-index tracking, and scale fixtures.
- `docs/sdk-compatibility.md`: SDK evidence and remaining runtime checks.
- `docs/verification.md`: in-host acceptance checklist and automated test scope.
- `artifacts/`: generated SDK report, test results, staged package, and manifest (ignored by source control).

## License

Spatial Clash Grouper is licensed under the [MIT License](LICENSE). Autodesk Navisworks and its SDK are separate proprietary products and are not distributed with this project. This is an independent add-in, not an Autodesk product.
