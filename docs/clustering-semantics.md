# Clustering Semantics

## Inputs and Units

The core receives immutable `ClashPoint` values with stable IDs and X/Y/Z in metres. The Navisworks adapter reads leaf `ClashResult.Center` values, not a parent group's representative centre. The SDK says a group's centre is the centre of its most severe child, which is not an appropriate substitute for individual clash positions.

Both coordinates and user thresholds are normalized with `UnitConversion.ScaleFactor` using document units or the selected input units. No source-model unit or UI display-unit assumption is hard-coded. Changing input units reinterprets the text values. Naming and preview coordinates remain metres.

All settings must be positive and finite. The vertical setting is unused in XY; the interface disables it. Nonfinite points are reported as invalid and left unchanged, including a nonfinite Z in XY mode. Coordinates whose cell quotient is outside (-2^50, 2^50) fail with an actionable error to avoid integer overflow and loss of adjacent-cell precision.

## Membership Predicate

For accepted member `a` and candidate `b`:

```text
horizontalDistance = sqrt((a.X-b.X)^2 + (a.Y-b.Y)^2)
XY:  horizontalDistance <= Horizontal
XYZ: horizontalDistance <= Horizontal AND abs(a.Z-b.Z) <= Vertical
```

The implementation uses a scaled norm to avoid squaring overflow and underflow. Boundaries are inclusive with no user-visible fuzzy tolerance.

This is anisotropic, cylindrical XYZ proximity. It is not a 3D spherical distance or an ellipsoid. XY intentionally allows clashes on different levels to group if their horizontal locations coincide; use XYZ to separate levels.

A group's extent is the Euclidean diagonal of its axis-aligned bounding box in XY or XYZ. Each admitted candidate must keep this diagonal at or below `MaximumExtent`. Bounding-box midpoint coordinates label the group; they are not a moving-centroid membership criterion.

## Algorithm

1. Validate IDs; separate invalid centres.
2. Sort points by X, Y, Z, and ordinal ID.
3. Insert sorted points into a spatial hash with horizontal-sized X/Y cells and vertical-sized Z cells (one Z plane for XY).
4. Pick the next unassigned point as a seed and remove it from the unassigned hash.
5. Process accepted members through a FIFO frontier. Query nearby unassigned cells, then sort candidate point indices globally.
6. Admit a candidate if it meets the proximity predicate to this frontier member and the enlarged bounding box meets the extent cap. Remove it from the index and enqueue it.
7. If a candidate fails the extent cap, mark it rejected for this group. Bounds only grow, so it cannot become admissible later. Proximity failures may still become admissible relative to another frontier member.
8. Finish the group when the frontier is empty. Keep singleton groups as unchanged native results.

Queries inspect a conservative two-cell neighborhood in each active dimension (25 cells in XY, 125 in XYZ). The guard cell handles floating-point boundary rounding, such as `-double.Epsilon` and `1` having a computed difference of `1` while falling into cells -1 and +1 for a cell size of 1. The exact distance predicate removes false positives.

Linked-list buckets support constant-time removal of assigned entries, avoiding a repeated all-points scan for large coincident populations. Dictionary iteration order never determines membership. Region growth is greedy: it does not promise a minimum number of groups, a globally optimal partition, or independence from the selected deterministic ordering rule.

## Complexity

Sorting costs O(n log n); storage is O(n), plus output membership. Neighbor work depends on point density and how many candidates fail the extent cap. Sparse data and coincident data that fit a single group behave well; adversarial dense neighborhoods can still approach O(n^2). The implementation does not materialize a global pairwise distance matrix.

The native adapter uses a Fenwick-tree `SourceOrderIndex` per source parent to map original child positions to current indices after removals in O(log n), rather than repeatedly searching a large `SavedItemCollection`. Newly created groups are appended to their test, original source groups are retained, and only original leaf results are removed from source parents; those invariants keep the index valid.

## Determinism and Naming

Identical snapshots and settings produce identical membership, group order, names, and collision suffixes even if the caller shuffles input points or test order. Leaf members in the preview are sorted by ordinal ID. Existing names reserve a case-insensitive namespace. Display rounding is invariant-culture two-decimal metre coordinates; rounding collisions receive `(2)`, `(3)`, etc.

New native group GUIDs are newly generated document identities and are not part of the deterministic clustering contract. Updating clash tests may change their results, IDs, and coordinates; such updates are not considered the same snapshot.
