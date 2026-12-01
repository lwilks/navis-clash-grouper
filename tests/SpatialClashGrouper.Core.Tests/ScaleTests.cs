using System;
using System.Diagnostics;
using System.Linq;
using SpatialClashGrouper.Core;
using Xunit;
using Xunit.Abstractions;

namespace SpatialClashGrouper.Core.Tests;

public sealed class ScaleTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("sparse", 100000)]
    [InlineData("coincident", 100000)]
    [InlineData("chain", 100000)]
    [InlineData("dense", 10000)]
    public void LargeFixturesKeepEveryResultExactlyOnce(string fixture, int count)
    {
        var random = new Random(90210);
        var points = Enumerable.Range(0, count).Select(i => fixture switch
        {
            "coincident" => new ClashPoint(i.ToString("D6"), 0, 0, 0),
            "chain" => new ClashPoint(i.ToString("D6"), i * 0.9, 0, 0),
            "dense" => new ClashPoint(i.ToString("D6"), random.NextDouble() * 4, random.NextDouble() * 4, random.NextDouble() * 4),
            _ => new ClashPoint(i.ToString("D6"), i * 10, 0, 0)
        }).ToArray();
        var startBytes = GC.GetAllocatedBytesForCurrentThread();
        var timer = Stopwatch.StartNew();
        var result = new SpatialClusterer().Cluster(points, new GroupingSettings(1, 1, 6, ProximityMode.XYZ));
        timer.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - startBytes;
        var membership = result.Groups.SelectMany(g => g.Members).Concat(result.Singletons).ToArray();
        Assert.Equal(count, membership.Length);
        Assert.Equal(count, membership.Select(p => p.Id).Distinct().Count());
        Assert.All(result.Groups, g => Assert.InRange(g.Extent, 0, 6));
        if (fixture == "coincident") Assert.Equal(count, Assert.Single(result.Groups).Members.Count);
        if (fixture == "sparse") Assert.Empty(result.Groups);
        output.WriteLine($"{fixture}: {count:N0} clashes, {timer.Elapsed.TotalMilliseconds:F0} ms, {allocated / 1048576d:F1} MiB managed allocations, {result.Groups.Count:N0} groups");
    }
}
