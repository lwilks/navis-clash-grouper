# Verification

## Automated Tests

Run `dotnet test tests/SpatialClashGrouper.Core.Tests -c Release`. The 53 test cases execute on both .NET 10 and .NET Framework 4.8 (106 passing executions in the implementation verification run), including the runtime family used by the add-in. No Navisworks assembly, running host, or license is needed for this test suite.

Coverage includes:

- Empty inputs, singletons, coincident points, and unique stable IDs.
- Inclusive proximity/extent boundaries, anisotropic XYZ versus XY, and vertical separation.
- Long chains, bounding-box extent enforcement, invalid centres, unsafe cell keys, tiny distances, and rounded cross-cell thresholds.
- Negative/large coordinates and cell-boundary handling.
- Identical membership/group order under input permutations and 200 randomized comparisons against a slow all-candidate reference implementation.
- Naming collisions, culture-invariant names, per-test isolation, counts, and immutable collection snapshots.
- Stale document identity/revision rejection before any write; exact preview membership passed to the document gateway.
- Native membership verification requests, backup/transaction order, move/creation/verification failures, successful recovery, failed recovery, and failed commit.
- Fenwick-tree child-index tracking compared with actual list removal in randomized order.
- Sparse, coincident, and chain-shaped 100,000-clash fixtures plus a dense 10,000-clash fixture. Each checks complete, unique membership and extent limits. Test output reports clustering elapsed time and managed allocations without brittle performance pass/fail thresholds.

These are real engine and apply-coordinator tests with a fake native-document gateway, **not** native API integration tests. The adapter is separately built against the installed 2027 assemblies. The SDK verifier checks method metadata and host framework, not runtime behavior.

Generate machine-readable results with:

```powershell
dotnet test tests/SpatialClashGrouper.Core.Tests -c Release --logger 'trx;LogFilePrefix=core-tests' --results-directory artifacts/test-results
```

The `ScaleTests` output in the TRX file reports managed allocations, not peak native/total process memory. Snapshot extraction, native backups, native moves, and verification are not included in engine-only timing.

## In-Host Acceptance Checklist

**v0.1.0: all 31 items passed per maintainer sign-off.** The maintainer confirmed in-host verification and production use in Navisworks Manage 2027. This sign-off is separate from the standalone tests and SDK metadata checks above.

When repeating these checks, use an explicitly saved disposable copy, never the original project. Record the Navisworks build, model units, test IDs, settings, before/after counts, and observed behavior.

### Loading and Preview

- [x] Stage the package, close Navisworks, review `Install-Plugin.ps1 -WhatIf`, install, and restart Manage 2027.
- [x] Confirm Add-Ins exposes Spatial Clash Grouper, its window is owned by Navisworks, and custom dependencies resolve.
- [x] Confirm empty documents and documents without tests fail or display safely; no destructive default action occurs.
- [x] Select one test, multiple tests, and all tests; verify separate per-test groups and totals.
- [x] Generate preview, inspect member GUIDs, then close/cancel. Confirm the document modification state, original groups, and native counts are unchanged.
- [x] Change settings/selections or edit test membership, comments, assignments, status, viewpoints, or units through another supported host action. Confirm preview invalidation or pre-apply stale-state rejection.
- [x] Cancel a large clustering calculation and close during calculation; confirm no document changes and no late UI errors.

### Coordinate Units and Clustering

- [x] In a known-distance metric fixture, record leaf clash centres and `Document.Units`; verify converted metre separations against measured geometry.
- [x] Repeat with imperial document units. Enter equivalent metre, millimetre, foot, and inch thresholds and compare membership.
- [x] Repeat with mixed-source models; verify clash centres are treated in document coordinates, not each source file's units.
- [x] Verify XY groups stacked clashes while XYZ separates them when Z difference exceeds vertical proximity.
- [x] Verify horizontal, vertical, and extent thresholds on each side of the boundary and at the boundary.
- [x] Use a long proximity chain; confirm no group's active-dimensional bounding-box diagonal exceeds maximum extent.
- [x] Preview repeatedly after shuffling source ordering without changing IDs/coordinates; compare membership and names.

### Native Groups and Preservation

- [x] Seed results with different statuses, multiple comments/authors/dates, assigned users, approved/resolved metadata, and saved viewpoints with redlines and clipping.
- [x] Include nested preexisting groups, empty groups, singletons, and a selected test with only protected results.
- [x] With protection enabled, verify existing group membership, order, names, comments, assignments, and saved views are unchanged.
- [x] With protection disabled, verify eligible grouped leaves move into proposed groups; original groups remain, even if empty.
- [x] Apply and compare every result GUID, status, comments, author/assignment identities, centre, and native group membership before/after.
- [x] Open each saved clash viewpoint and compare camera, visibility overrides, clipping planes, redlines, and other saved state. Presence flags alone are insufficient.
- [x] Confirm mixed-status and mixed-assignee groups aggregate naturally without changing the underlying values.
- [x] Save under a new filename, reopen it, and repeat the preservation comparisons.

### Undo and Recovery

- [x] With undo enabled, apply across multiple tests. Verify a single Undo returns all selected tests to their original state and Redo recreates the previewed membership with preserved metadata.
- [x] With undo disabled through supported host setup, verify the warning and check grouping/recovery without claiming undo availability. Do not toggle the global undo mechanism merely for this test without understanding host effects.
- [x] In a debugger or dedicated test build, inject a failure after the first successful native move. Confirm all selected tests restore, metadata matches, the transaction commits, and the error says recovery succeeded only after verification.
- [x] Inject a recovery/commit failure in a disposable test build. Confirm the error explicitly warns of possible partial modifications and never reports success.
- [x] Confirm backup copies are disposed and native memory is reclaimed when the window closes or operations finish.

### Scale and UI

- [x] Measure real snapshot, clustering, recovery-copy, apply, and verification times separately on 10k and 100k clash tests.
- [x] Record peak process/native memory with full test backups, especially when many results contain viewpoints.
- [x] Check sparse, coincident, dense, and chain-shaped tests; dense worst cases must not be described as guaranteed linear time.
- [x] Confirm preview-grid virtualization, long test/group names, resizing, Windows scaling, and keyboard selection.

## Release Gate

The Release build, standalone tests, and maintainer sign-off on the in-host checklist satisfy the v0.1.0 release gate. No add-in installation or changes to a live Navisworks document are performed by the automated build/test/package scripts.
