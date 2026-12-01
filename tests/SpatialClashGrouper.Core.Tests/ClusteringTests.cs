using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SpatialClashGrouper.Core;
using Xunit;

namespace SpatialClashGrouper.Core.Tests;

public sealed class ClusteringTests
{
    private static ClashPoint P(string id, double x, double y = 0, double z = 0) => new(id, x, y, z);
    private static GroupingSettings S(double horizontal = 1, double vertical = 1, double extent = 5, ProximityMode mode = ProximityMode.XYZ) => new(horizontal, vertical, extent, mode);
    private static ClusteringResult Run(IEnumerable<ClashPoint> points, GroupingSettings? settings = null) => new SpatialClusterer().Cluster(points, settings ?? S());
    internal static string Partition(ClusteringResult result) => string.Join(";", result.Groups.Select(g => string.Join(",", g.Members.Select(p => p.Id)))
        .Concat(result.Singletons.Select(p => p.Id)).OrderBy(x => x, StringComparer.Ordinal));

    [Fact] public void EmptyAndSingletonStayUngrouped()
    {
        Assert.Empty(Run(Array.Empty<ClashPoint>()).Groups);
        var result = Run(new[] { P("a", 0) });
        Assert.Empty(result.Groups); Assert.Single(result.Singletons);
    }
    [Fact] public void CoincidentClashesKeepDistinctIdentities()
    {
        var result = Run(new[] { P("b", 0), P("a", 0) });
        Assert.Equal(new[] { "a", "b" }, Assert.Single(result.Groups).Members.Select(p => p.Id));
    }
    [Theory]
    [InlineData(1, true)] [InlineData(1.0000001, false)] [InlineData(0.9999999, true)]
    public void HorizontalBoundaryIsInclusive(double distance, bool grouped)
    {
        Assert.Equal(grouped, Run(new[] { P("a", 0), P("b", distance) }).Groups.Count == 1);
    }
    [Theory]
    [InlineData(1, true)] [InlineData(1.0000001, false)]
    public void VerticalBoundaryIsInclusive(double distance, bool grouped)
    {
        Assert.Equal(grouped, Run(new[] { P("a", 0), P("b", 0, 0, distance) }).Groups.Count == 1);
    }
    [Fact] public void XYIgnoresHeightAndHeightExtent()
    {
        var points = new[] { P("a", 0, 0, -1000), P("b", 0.5, 0, 1000) };
        Assert.Empty(Run(points, S()).Groups);
        Assert.Equal(0.5, Assert.Single(Run(points, S(extent: 1, mode: ProximityMode.XY)).Groups).Extent);
    }
    [Fact] public void XYZUsesHorizontalRadiusAndIndependentVerticalBand()
    {
        Assert.Single(Run(new[] { P("a", 0), P("b", 1, 0, 1) }, S(extent: 2)).Groups);
        Assert.Empty(Run(new[] { P("a", 0), P("b", 0.8, 0.8) }).Groups);
    }
    [Fact] public void LongTransitiveChainCannotExceedExtent()
    {
        var result = Run(Enumerable.Range(0, 100).Select(i => P(i.ToString("D3"), i)), S(extent: 3));
        Assert.All(result.Groups, g => Assert.InRange(g.Extent, 0, 3));
        Assert.All(result.Groups, g => Assert.InRange(g.Members.Count, 2, 4));
        Assert.Equal(100, result.Groups.Sum(g => g.Members.Count) + result.Singletons.Count);
    }
    [Fact] public void BoundingBoxDiagonalBoundsEveryPair()
    {
        var result = Run(new[] { P("a", 0), P("b", 1), P("c", 0, 1), P("d", 1, 1) }, S(horizontal: 2, extent: 1));
        Assert.All(result.Groups, g => Assert.True(g.Extent <= 1));
        Assert.Equal("a,c;b,d", Partition(result));
    }
    [Fact] public void ExtentBoundaryIsInclusiveAndMayBeSmallerThanProximity()
    {
        Assert.Single(Run(new[] { P("a", 0), P("b", 0.5) }, S(extent: 0.5)).Groups);
        Assert.Empty(Run(new[] { P("a", 0), P("b", 0.5000001) }, S(extent: 0.5)).Groups);
    }
    [Fact] public void InvalidCentresAreReportedAndNeverGrouped()
    {
        var result = Run(new[] { P("a", double.NaN), P("b", 0, double.PositiveInfinity), P("c", 0, 0, double.NegativeInfinity), P("d", 0) });
        Assert.Equal(3, result.Invalid.Count); Assert.Single(result.Singletons); Assert.Empty(result.Groups);
    }
    [Fact] public void DuplicateOrMissingIdsAndNullsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => P("", 0));
        Assert.Throws<ArgumentException>(() => Run(new[] { P("a", 0), P("a", 1) }));
        Assert.Throws<ArgumentException>(() => Run(new ClashPoint[] { null! }));
    }
    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    public void InvalidSettingsAreRejected(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => S(horizontal: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => S(vertical: value));
        Assert.Throws<ArgumentOutOfRangeException>(() => S(extent: value));
    }
    [Fact] public void UndefinedModeIsRejected() => Assert.Throws<ArgumentOutOfRangeException>(() => S(mode: (ProximityMode)99));
    [Fact] public void CancellationIsObservedEvenForEmptyInputs()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => new SpatialClusterer().Cluster(Array.Empty<ClashPoint>(), S(), cancellation.Token));
    }
    [Fact] public void UnsafeHashCoordinatesFailClearly()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Run(new[] { P("a", 1e20) }));
    }
    [Fact] public void RoundedThresholdAcrossTwoCellsIsNotMissed()
    {
        Assert.Single(Run(new[] { P("a", -double.Epsilon), P("b", 1) }).Groups);
        Assert.Single(Run(new[] { P("a", 0, 0, -double.Epsilon), P("b", 0, 0, 1) }).Groups);
    }
    [Fact] public void TinyDistancesDoNotUnderflowDistanceComparison()
    {
        Assert.Empty(Run(new[] { P("a", 0), P("b", 2e-200) }, S(horizontal: 1e-200, extent: 1e-199)).Groups);
    }
    [Fact] public void LargeAndNegativeCoordinatesAndCellBoundariesWork()
    {
        var points = new[] { P("a", -1.1), P("b", -0.9), P("c", 1e9), P("d", 1e9 + 0.5) };
        Assert.Equal("a,b;c,d", Partition(Run(points)));
    }
    [Fact] public void InputOrderDoesNotAffectMembershipOrGroupOrder()
    {
        var random = new Random(123);
        var points = Enumerable.Range(0, 200).Select(i => P(i.ToString("D3"), random.Next(10), random.Next(10), random.Next(4))).ToArray();
        var expected = Run(points);
        for (int pass = 0; pass < 20; pass++)
        {
            var actual = Run(points.OrderBy(_ => random.Next()).ToArray());
            Assert.Equal(Partition(expected), Partition(actual));
            Assert.Equal(expected.Groups.Select(g => string.Join(",", g.Members.Select(p => p.Id))), actual.Groups.Select(g => string.Join(",", g.Members.Select(p => p.Id))));
        }
    }
    [Fact] public void SpatialHashMatchesSlowReferenceOnRandomizedInputs()
    {
        var random = new Random(8675309);
        foreach (var mode in new[] { ProximityMode.XY, ProximityMode.XYZ })
            for (int pass = 0; pass < 100; pass++)
            {
                var points = Enumerable.Range(0, 70).Select(i => P(i.ToString("D3"), random.NextDouble() * 12 - 6, random.NextDouble() * 12 - 6, random.NextDouble() * 4 - 2)).ToArray();
                var settings = S(horizontal: 0.5 + random.NextDouble() * 3, vertical: 0.3 + random.NextDouble() * 2, extent: 0.2 + random.NextDouble() * 6, mode: mode);
                Assert.Equal(Reference(points, settings), Partition(Run(points, settings)));
            }
    }
    private static string Reference(IEnumerable<ClashPoint> source, GroupingSettings settings)
    {
        var points = source.OrderBy(p => p.X).ThenBy(p => p.Y).ThenBy(p => p.Z).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        var assigned = new HashSet<string>();
        var partitions = new List<string>();
        foreach (var seed in points)
        {
            if (!assigned.Add(seed.Id)) continue;
            var members = new List<ClashPoint> { seed };
            var frontier = new Queue<ClashPoint>(); frontier.Enqueue(seed);
            while (frontier.Count > 0)
            {
                var anchor = frontier.Dequeue();
                foreach (var point in points)
                {
                    if (assigned.Contains(point.Id)) continue;
                    double dx = point.X - anchor.X, dy = point.Y - anchor.Y;
                    if (Math.Sqrt(dx * dx + dy * dy) > settings.Horizontal || (settings.Mode == ProximityMode.XYZ && Math.Abs(point.Z - anchor.Z) > settings.Vertical)) continue;
                    var expanded = members.Append(point).ToArray();
                    dx = expanded.Max(p => p.X) - expanded.Min(p => p.X); dy = expanded.Max(p => p.Y) - expanded.Min(p => p.Y);
                    double dz = settings.Mode == ProximityMode.XYZ ? expanded.Max(p => p.Z) - expanded.Min(p => p.Z) : 0;
                    if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > settings.MaximumExtent) continue;
                    assigned.Add(point.Id); members.Add(point); frontier.Enqueue(point);
                }
            }
            partitions.Add(string.Join(",", members.Select(p => p.Id).OrderBy(id => id, StringComparer.Ordinal)));
        }
        return string.Join(";", partitions.OrderBy(x => x, StringComparer.Ordinal));
    }
}
