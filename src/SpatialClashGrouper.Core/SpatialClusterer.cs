using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SpatialClashGrouper.Core
{
    public sealed class SpatialClusterer
    {
        public ClusteringResult Cluster(IEnumerable<ClashPoint> source, GroupingSettings settings,
            CancellationToken cancellationToken = default)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            cancellationToken.ThrowIfCancellationRequested();
            var all = source.ToArray();
            if (all.Any(p => p == null)) throw new ArgumentException("Null clash point.", nameof(source));
            if (all.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != all.Length)
                throw new ArgumentException("Clash IDs must be unique within a test.", nameof(source));
            var invalid = all.Where(p => !p.IsFinite).OrderBy(p => p.Id, StringComparer.Ordinal).ToList();
            var points = all.Where(p => p.IsFinite).OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z)
                .ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
            var index = new SpatialHash(points, settings, cancellationToken);
            var assigned = new bool[points.Length];
            var rejectedAt = new int[points.Length];
            var groups = new List<SpatialGroup>();
            var singletons = new List<ClashPoint>();
            for (int seed = 0; seed < points.Length; seed++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (assigned[seed]) continue;
                int generation = seed + 1;
                var members = new List<ClashPoint> { points[seed] };
                var bounds = new Bounds(points[seed]);
                var frontier = new Queue<int>();
                assigned[seed] = true;
                index.Remove(seed);
                frontier.Enqueue(seed);
                while (frontier.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var anchor = points[frontier.Dequeue()];
                    var candidates = index.Nearby(anchor, rejectedAt, generation, cancellationToken);
                    // Global point order, not dictionary iteration order, determines every decision.
                    candidates.Sort();
                    foreach (int candidate in candidates)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (assigned[candidate] || rejectedAt[candidate] == generation) continue;
                        var point = points[candidate];
                        var expanded = bounds.Extend(point);
                        if (expanded.Extent(settings.Mode) > settings.MaximumExtent)
                        {
                            // Bounds only grow, so this candidate cannot fit this group later.
                            rejectedAt[candidate] = generation;
                            continue;
                        }
                        bounds = expanded;
                        assigned[candidate] = true;
                        index.Remove(candidate);
                        frontier.Enqueue(candidate);
                        members.Add(point);
                    }
                }
                if (members.Count == 1) singletons.Add(members[0]);
                else groups.Add(new SpatialGroup(members, settings.Mode));
            }
            return new ClusteringResult(groups, singletons, invalid);
        }

        private static bool IsNear(ClashPoint a, ClashPoint b, GroupingSettings settings) =>
            Numeric.Norm(a.X - b.X, a.Y - b.Y) <= settings.Horizontal &&
            (settings.Mode == ProximityMode.XY || Math.Abs(a.Z - b.Z) <= settings.Vertical);

        private sealed class SpatialHash
        {
            private readonly Dictionary<Cell, LinkedList<int>> cells = new Dictionary<Cell, LinkedList<int>>();
            private readonly LinkedListNode<int>[] nodes;
            private readonly Cell[] pointCells;
            private readonly GroupingSettings settings;
            private readonly ClashPoint[] points;
            public SpatialHash(ClashPoint[] points, GroupingSettings settings, CancellationToken token)
            {
                this.settings = settings;
                this.points = points;
                nodes = new LinkedListNode<int>[points.Length];
                pointCells = new Cell[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
                    var cell = CellFor(points[i]);
                    pointCells[i] = cell;
                    if (!cells.TryGetValue(cell, out var bucket)) cells.Add(cell, bucket = new LinkedList<int>());
                    nodes[i] = bucket.AddLast(i);
                }
            }
            public void Remove(int index)
            {
                var cell = pointCells[index];
                var bucket = cells[cell];
                bucket.Remove(nodes[index]);
                if (bucket.Count == 0) cells.Remove(cell);
            }
            public List<int> Nearby(ClashPoint point, int[] rejectedAt, int generation, CancellationToken token)
            {
                var result = new List<int>();
                var cell = CellFor(point);
                // A second cell guards rounded threshold subtraction at cell boundaries
                // (for example -double.Epsilon and 1 at a proximity of 1).
                int zRadius = settings.Mode == ProximityMode.XYZ ? 2 : 0;
                int scanned = 0;
                for (int x = -2; x <= 2; x++)
                    for (int y = -2; y <= 2; y++)
                        for (int z = -zRadius; z <= zRadius; z++)
                            if (cells.TryGetValue(new Cell(cell.X + x, cell.Y + y, cell.Z + z), out var bucket))
                                foreach (var index in bucket)
                                {
                                    if ((scanned++ & 1023) == 0) token.ThrowIfCancellationRequested();
                                    if (rejectedAt[index] != generation && IsNear(point, points[index], settings)) result.Add(index);
                                }
                return result;
            }
            private Cell CellFor(ClashPoint point) => new Cell(Coordinate(point.X, settings.Horizontal),
                Coordinate(point.Y, settings.Horizontal), settings.Mode == ProximityMode.XYZ ? Coordinate(point.Z, settings.Vertical) : 0);
            private static long Coordinate(double value, double width)
            {
                var quotient = Math.Floor(value / width);
                // Retain ample precision for adjacent cell arithmetic; never silently overflow a key.
                if (!Numeric.IsFinite(quotient) || Math.Abs(quotient) >= 1125899906842624d)
                    throw new ArgumentOutOfRangeException(nameof(value), "Coordinates are too large relative to the proximity. Increase the proximity or use a local origin.");
                return (long)quotient;
            }
        }

        private readonly struct Cell : IEquatable<Cell>
        {
            public Cell(long x, long y, long z) { X = x; Y = y; Z = z; }
            public long X { get; }
            public long Y { get; }
            public long Z { get; }
            public bool Equals(Cell other) => X == other.X && Y == other.Y && Z == other.Z;
            public override bool Equals(object? obj) => obj is Cell other && Equals(other);
            public override int GetHashCode() { unchecked { return ((X.GetHashCode() * 397) ^ Y.GetHashCode()) * 397 ^ Z.GetHashCode(); } }
        }
    }
}
