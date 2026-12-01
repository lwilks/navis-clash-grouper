# Navisworks 2027 SDK Compatibility

## Inspected Installation

- Product: Autodesk Navisworks Manage 2027.
- Installation: `C:\Program Files\Autodesk\Navisworks Manage 2027`.
- SDK: `api\NET\documentation\NET API.chm` and `api\NET\examples\PlugIns\ClashDetective` beneath the installation.
- API and Clash assembly identity: **24.0.0.0**.
- API and Clash file version inspected: **24.0.1453.24**.
- `Roamer.exe.config` host runtime: **.NET Framework 4.8**.
- SDK Clash Detective sample project also targets Framework 4.8.

`powershell.exe -NoProfile -File scripts/Verify-Sdk.ps1` records current assembly identities, file versions, SHA-256 hashes, SDK-help hash, and required method signatures in `artifacts/sdk-compatibility.json`. Reflection-only loading inspects metadata without starting or initializing Navisworks. A clean Release build additionally compiles the adapter against the installed assemblies; all references are copy-local false.

## Verified Documentation Contracts

The following topics were inspected in the supplied 2027 CHM, extracted to a temporary directory outside the repository:

| SDK topic | Finding | Implementation |
| --- | --- | --- |
| `ClashResult.Center` | Centre of the individual clash | Read leaf results only |
| `IClashResult.Center` | A group's centre represents its most severe result | Do not cluster using group centres |
| `Document.Units` | Applies to document geometry, properties, transforms, viewpoints | Normalize API coordinates from this unit |
| `UnitConversion.ScaleFactor` | Converts between two linear units | Normalize thresholds and coordinates to metres |
| `DocumentClashTests.TestsInsertCopy` | Adds a suitable saved-item copy under a test/group | Insert empty native groups and retrieve their document-owned instances |
| `DocumentClashTests.TestsMove` | Moves an existing saved item between native parents | Reparent original clash objects without reconstructing them |
| `ClashResultGroup.Status` | Reading gives most-severe status; setting changes all child statuses | Never set group status |
| `ClashResultGroup.AssignedTo` | Mixed values aggregate; setting changes all child assignments | Never set group assignment |
| `Transaction` | Commit mandatory; no rollback; committed edits recorded as one undo operation | Explicit recovery copies, required commit, native undo batching |
| `SavedItem.CreateCopy` / `TestsReplaceWithCopy` | Copy saved items and replace a test with a copy | Recovery strategy also used by the SDK sample |
| `TestsViewpointForResult` | Computes a viewpoint for a result | Not treated as an opaque saved-viewpoint serializer |
| `ClashResult.HasSavedViewpoint` / `HasRedlines` | Presence flags; redlines require a saved viewpoint | Verify presence but do not claim full payload comparison |
| Developer Guide / Plug-ins / Installation and Deployment | Assembly-named plugin subfolder; custom dependencies in installation Dependencies folder | Staged package and opt-in installer follow that layout |

Relevant extracted CHM filenames include `P_Autodesk_Navisworks_Api_Document_Units.htm`, `M_Autodesk_Navisworks_Api_Clash_DocumentClashTests_TestsMove_4_cceff0ad.htm`, `P_Autodesk_Navisworks_Api_Clash_ClashResultGroup_Status.htm`, `P_Autodesk_Navisworks_Api_Clash_ClashResultGroup_AssignedTo.htm`, and `T_Autodesk_Navisworks_Api_Transaction.htm`. Autodesk documentation is not copied into this repository or package.

## Sample Evidence

`SimpleUI\AddGroup.cs` inserts a `ClashResultGroup` using `TestsInsertCopy`, retrieves the inserted native group, and calls `TestsMove` to move selected results into it. This is the add-in's primary document-mutation pattern.

`ClashGrouper\ClashGrouperUtils.cs` demonstrates `BeginTransaction`, a pre-edit test copy, explicit test restoration on cancellation, and mandatory `Commit`. Its group-by-cluster algorithm uses random cluster centres and multiple attempts, so it was not reused: this project's clustering must be deterministic and extent-bounded.

## In-Host Verification

Metadata inspection and compilation establish API availability, not operational fidelity. For v0.1.0, the maintainer confirmed production use and signed off on the separate [in-host acceptance checklist](verification.md), which covers:

- Known-distance tests in metric, imperial, and mixed-source models to corroborate the documented coordinate-unit contract.
- Native `TestsMove` behavior and preservation of statuses, comments, assignees, saved cameras, redlines, clipping, and other opaque viewpoint state.
- Native Undo/Redo for multi-test batches, undo-disabled documents, and explicit test-copy recovery after partial writes.
- WPF add-in loading, host threading, document events, save/reopen, and deployment dependency resolution.

The adapter's runtime verification compares leaf GUIDs and scalar metadata, comments and assignee identities, centres, external-link scalar metadata, and viewpoint/redline presence. It also compares protected group trees and actual proposed-group membership. It does not serialize or reconstruct saved viewpoint payloads. Viewpoint fidelity is covered by the maintainer's in-host sign-off, not by the adapter's automated comparisons.
