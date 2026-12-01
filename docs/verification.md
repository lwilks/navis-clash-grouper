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

**Not yet executed. Do not treat this build as production-validated until these checks pass.**

Use an explicitly saved disposable copy, never the original project. Record Navisworks product/build, model units, test IDs, settings, before/after counts, screenshots or reports, and observed behavior.

### Loading and Preview

- [ ] Stage the package, close Navisworks, review `Install-Plugin.ps1 -WhatIf`, install, and restart Manage 2027.
- [ ] Confirm Add-Ins exposes Spatial Clash Grouper, its window is owned by Navisworks, and custom dependencies resolve.
- [ ] Confirm empty documents and documents without tests fail or display safely; no destructive default action occurs.
- [ ] Select one test, multiple tests, and all tests; verify separate per-test groups and totals.
- [ ] Generate preview, inspect member GUIDs, then close/cancel. Confirm the document modification state, original groups, and native counts are unchanged.
- [ ] Change settings/selections or edit test membership, comments, assignments, status, viewpoints, or units through another supported host action. Confirm preview invalidation or pre-apply stale-state rejection.
- [ ] Cancel a large clustering calculation and close during calculation; confirm no document changes and no late UI errors.

### Coordinate Units and Clustering

- [ ] In a known-distance metric fixture, record leaf clash centres and `Document.Units`; verify converted metre separations against measured geometry.
- [ ] Repeat with imperial document units. Enter equivalent metre, millimetre, foot, and inch thresholds and compare membership.
- [ ] Repeat with mixed-source models; verify clash centres are treated in document coordinates, not each source file's units.
- [ ] Verify XY groups stacked clashes while XYZ separates them when Z difference exceeds vertical proximity.
- [ ] Verify horizontal, vertical, and extent thresholds on each side of the boundary and at the boundary.
- [ ] Use a long proximity chain; confirm no group's active-dimensional bounding-box diagonal exceeds maximum extent.
- [ ] Preview repeatedly after shuffling source ordering without changing IDs/coordinates; compare membership and names.

### Native Groups and Preservation

- [ ] Seed results with different statuses, multiple comments/authors/dates, assigned users, approved/resolved metadata, and saved viewpoints with redlines and clipping.
- [ ] Include nested preexisting groups, empty groups, singletons, and a selected test with only protected results.
- [ ] With protection enabled, verify existing group membership, order, names, comments, assignments, and saved views are unchanged.
- [ ] With protection disabled, verify eligible grouped leaves move into proposed groups; original groups remain, even if empty.
- [ ] Apply and compare every result GUID, status, comments, author/assignment identities, centre, and native group membership before/after.
- [ ] Open each saved clash viewpoint and compare camera, visibility overrides, clipping planes, redlines, and other saved state. Presence flags alone are insufficient.
- [ ] Confirm mixed-status and mixed-assignee groups aggregate naturally without changing the underlying values.
- [ ] Save under a new filename, reopen it, and repeat the preservation comparisons.

### Undo and Recovery

- [ ] With undo enabled, apply across multiple tests. Verify a single Undo returns all selected tests to their original state and Redo recreates the previewed membership with preserved metadata.
- [ ] With undo disabled through supported host setup, verify the warning and check grouping/recovery without claiming undo availability. Do not toggle the global undo mechanism merely for this test without understanding host effects.
- [ ] In a debugger or dedicated test build, inject a failure after the first successful native move. Confirm all selected tests restore, metadata matches, the transaction commits, and the error says recovery succeeded only after verification.
- [ ] Inject a recovery/commit failure in a disposable test build. Confirm the error explicitly warns of possible partial modifications and never reports success.
- [ ] Confirm backup copies are disposed and native memory is reclaimed when the window closes or operations finish.

### Scale and UI

- [ ] Measure real snapshot, clustering, recovery-copy, apply, and verification times separately on 10k and 100k clash tests.
- [ ] Record peak process/native memory with full test backups, especially when many results contain viewpoints.
- [ ] Check sparse, coincident, dense, and chain-shaped tests; dense worst cases must not be described as guaranteed linear time.
- [ ] Confirm preview-grid virtualization, long test/group names, resizing, Windows scaling, and keyboard selection.

## Release Gate

Passing standalone tests and a successful SDK build are necessary but insufficient. Do not claim complete saved-viewpoint preservation, coordinate-fixture validation, or host Undo/Redo until the corresponding in-host checks have evidence. No add-in installation or changes to a live Navisworks document are performed by the automated build/test/package scripts.
