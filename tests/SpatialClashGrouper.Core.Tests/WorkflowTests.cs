using System;
using System.Collections.Generic;
using System.Linq;
using SpatialClashGrouper.Core;
using Xunit;

namespace SpatialClashGrouper.Core.Tests;

public sealed class WorkflowTests
{
    internal static DocumentSnapshot Snapshot(string identity = "doc", string revision = "v1") => new(identity, revision, new[]
    {
        new TestSnapshot("t1", "Structure / MEP", new[] { new ClashPoint("a", 0, 0, 0), new ClashPoint("b", 0.5, 0, 0), new ClashPoint("c", 100, 0, 0), new ClashPoint("invalid", double.NaN, 0, 0) }, 7, Array.Empty<string>())
    });
    private static GroupingSettings Settings => new(1, 1, 4, ProximityMode.XYZ);
    private static GroupingPreview Preview(DocumentSnapshot? snapshot = null) => new PreviewBuilder().Build(snapshot ?? Snapshot(), Settings);

    [Fact] public void PreviewCountsAreCompleteAndNamesUseCoordinatesAndCount()
    {
        var preview = Preview();
        var total = Assert.Single(preview.Tests);
        Assert.Equal(1, total.GroupCount); Assert.Equal(2, total.GroupedCount); Assert.Equal(1, total.SingletonCount);
        Assert.Equal(1, total.InvalidCount); Assert.Equal(7, total.ProtectedCount);
        Assert.Equal("SCG X=0.25 Y=0.00 Z=0.00 m | 2 clashes", Assert.Single(preview.Groups).Name);
    }
    [Fact] public void NamesAreInvariantAndCollisionsGetStableSuffixes()
    {
        var baseline = Preview(); var test = baseline.Snapshot.Tests[0];
        var snapshot = new DocumentSnapshot("doc", "v1", new[] { new TestSnapshot(test.Id, test.Name, test.Eligible, 0,
            new[] { baseline.Groups[0].Name.ToUpperInvariant(), baseline.Groups[0].Name + " (2)" }) });
        var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal(baseline.Groups[0].Name + " (3)", Preview(snapshot).Groups[0].Name);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = originalCulture; }
    }
    [Fact] public void SeparateTestsNeverMergeEvenWithIdenticalResultIds()
    {
        var first = Snapshot().Tests[0];
        var snapshot = new DocumentSnapshot("doc", "v1", new[] { first, new TestSnapshot("t2", "Second", first.Eligible, 0, Array.Empty<string>()) });
        var preview = Preview(snapshot);
        Assert.Equal(2, preview.Groups.Count); Assert.Equal(new[] { "t1", "t2" }, preview.Groups.Select(g => g.TestId));
    }
    [Fact] public void XYNamesDoNotImplyHeightFiltering()
    {
        var preview = new PreviewBuilder().Build(Snapshot(), new GroupingSettings(1, 1, 4, ProximityMode.XY));
        Assert.DoesNotContain(" Z=", preview.Groups[0].Name);
    }
    [Fact] public void RoundingCollisionsBetweenNewGroupsHaveDeterministicSuffixes()
    {
        var points = new[] { new ClashPoint("a", 0, 0, 0), new ClashPoint("b", 0, 0, 0),
            new ClashPoint("c", 0.001, 0, 0), new ClashPoint("d", 0.001, 0, 0) };
        var snapshot = new DocumentSnapshot("doc", "v1", new[] { new TestSnapshot("t", "test", points.Reverse(), 0, Array.Empty<string>()) });
        var result = new PreviewBuilder().Build(snapshot, new GroupingSettings(1, 1, 0.0001, ProximityMode.XY));
        Assert.Equal(2, result.Groups.Count);
        Assert.Equal(result.Groups[0].Name + " (2)", result.Groups[1].Name);
    }
    [Fact] public void PreviewCancellationIsObservedWithNoSelectedTests()
    {
        using var cancellation = new System.Threading.CancellationTokenSource(); cancellation.Cancel();
        var snapshot = new DocumentSnapshot("doc", "v1", Array.Empty<TestSnapshot>());
        Assert.Throws<OperationCanceledException>(() => new PreviewBuilder().Build(snapshot, Settings, cancellation.Token));
    }
    [Fact] public void RegroupPolicyIsPassedToRecovery()
    {
        var preview = new PreviewBuilder().Build(Snapshot(), new GroupingSettings(1, 1, 4, ProximityMode.XYZ, false));
        var fake = new FakeDocument(); new ApplyCoordinator().Apply(fake, preview);
        Assert.False(fake.ProtectionRequested);
    }
    [Fact] public void SnapshotsCopyCallerOwnedCollections()
    {
        var input = new List<ClashPoint> { new("a", 0, 0, 0) };
        var names = new List<string> { "Existing" };
        var test = new TestSnapshot("t", "test", input, 0, names);
        input.Clear(); names.Clear();
        Assert.Single(test.Eligible); Assert.Single(test.ExistingNames);
    }
    [Theory] [InlineData("other", "v1")] [InlineData("doc", "changed")]
    public void StalePreviewIsRejectedBeforeAnyEdit(string identity, string revision)
    {
        var fake = new FakeDocument { Current = Snapshot(identity, revision) };
        Assert.Throws<InvalidOperationException>(() => new ApplyCoordinator().Apply(fake, Preview()));
        Assert.Equal(new[] { "capture" }, fake.Calls);
    }
    [Fact] public void ApplyUsesExactPreviewMembershipAndOneBatch()
    {
        var fake = new FakeDocument(); new ApplyCoordinator().Apply(fake, Preview());
        Assert.Equal(new[] { "capture", "backup", "begin", "group:t1", "move:a", "move:b", "verify-groups", "verify", "commit", "dispose-batch", "dispose-backup" }, fake.Calls);
        Assert.True(fake.ProtectionRequested);
    }
    [Fact] public void NoGroupsMeansNoMutationOrRecoveryAllocation()
    {
        var snapshot = new DocumentSnapshot("doc", "v1", new[] { new TestSnapshot("t1", "test", Array.Empty<ClashPoint>(), 0, Array.Empty<string>()) });
        var fake = new FakeDocument { Current = snapshot };
        new ApplyCoordinator().Apply(fake, Preview(snapshot));
        Assert.Equal(new[] { "capture" }, fake.Calls);
    }
    [Theory] [InlineData("move")] [InlineData("verify")] [InlineData("verify-groups")] [InlineData("group")]
    public void FailureRestoresVerifiesAndCommitsRecovery(string failure)
    {
        var fake = new FakeDocument { Failure = failure };
        var error = Assert.Throws<ApplyFailedException>(() => new ApplyCoordinator().Apply(fake, Preview()));
        Assert.True(error.Restored);
        Assert.Contains("restore", fake.Calls); Assert.Contains("verify-restored", fake.Calls);
        Assert.Equal(1, fake.Calls.Count(c => c == "commit"));
    }
    [Theory] [InlineData(true, false)] [InlineData(false, true)]
    public void RecoveryFailureIsExplicitAndStillCommitsRequiredBatch(bool failRestore, bool failVerifyRestore)
    {
        var fake = new FakeDocument { Failure = "move", FailRestore = failRestore, FailVerifyRestore = failVerifyRestore };
        var error = Assert.Throws<ApplyFailedException>(() => new ApplyCoordinator().Apply(fake, Preview()));
        Assert.False(error.Restored); Assert.IsType<AggregateException>(error.InnerException);
        Assert.Contains("commit", fake.Calls);
    }
    [Fact] public void CommitFailureNeverClaimsSuccessfulRecovery()
    {
        var fake = new FakeDocument { Failure = "commit" };
        Assert.False(Assert.Throws<ApplyFailedException>(() => new ApplyCoordinator().Apply(fake, Preview())).Restored);
        Assert.Contains("dispose-batch", fake.Calls); Assert.Contains("dispose-backup", fake.Calls);
    }
    [Theory] [InlineData("backup")] [InlineData("begin")]
    public void PreWriteFailuresDoNotMoveResults(string failure)
    {
        var fake = new FakeDocument { Failure = failure };
        Assert.Throws<InvalidOperationException>(() => new ApplyCoordinator().Apply(fake, Preview()));
        Assert.DoesNotContain(fake.Calls, c => c.StartsWith("move:", StringComparison.Ordinal));
    }
    [Fact] public void NativeIndexTrackerMatchesActualRemovalsInRandomOrder()
    {
        var random = new Random(11);
        var live = Enumerable.Range(0, 1000).ToList();
        var order = new SourceOrderIndex(live.Count);
        foreach (var original in live.OrderBy(_ => random.Next()).ToArray())
        {
            int current = order.GetCurrentIndex(original);
            Assert.Equal(live.IndexOf(original), current);
            live.RemoveAt(current); order.Remove(original);
            Assert.Throws<InvalidOperationException>(() => order.GetCurrentIndex(original));
        }
    }
    [Fact] public void NativeIndexTrackerRejectsInvalidIndices()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SourceOrderIndex(-1));
        var index = new SourceOrderIndex(0);
        Assert.Throws<ArgumentOutOfRangeException>(() => index.GetCurrentIndex(0));
    }

    private sealed class FakeDocument : IGroupingDocument
    {
        public DocumentSnapshot Current { get; set; } = Snapshot();
        public List<string> Calls { get; } = new();
        public string? Failure { get; set; }
        public bool FailRestore { get; set; }
        public bool FailVerifyRestore { get; set; }
        public bool ProtectionRequested { get; private set; }
        private void Record(string call, string? failure = null)
        {
            Calls.Add(call);
            if (Failure == (failure ?? call)) throw new InvalidOperationException("Injected " + call);
        }
        public DocumentSnapshot Capture(IReadOnlyCollection<string> testIds, bool protectExistingGroups) { Record("capture"); return Current; }
        public IRecoveryPoint CreateRecoveryPoint(IReadOnlyCollection<string> testIds, bool protectExistingGroups)
        { Record("backup"); ProtectionRequested = protectExistingGroups; return new Recovery(this); }
        public IEditBatch BeginBatch(string name) { Record("begin"); return new Batch(this); }
        public string CreateGroup(string testId, string name) { Record("group:" + testId, "group"); return "new-group"; }
        public void MoveResult(string testId, string resultId, string groupId) => Record("move:" + resultId, "move");
        public void VerifyGroups(IReadOnlyList<ProposedGroup> groups) => Record("verify-groups");
        private sealed class Batch(FakeDocument owner) : IEditBatch
        {
            public void Commit() => owner.Record("commit");
            public void Dispose() => owner.Record("dispose-batch");
        }
        private sealed class Recovery(FakeDocument owner) : IRecoveryPoint
        {
            public void VerifyPreservation() => owner.Record("verify");
            public void Restore() { owner.Record("restore"); if (owner.FailRestore) throw new InvalidOperationException("Injected recovery failure"); }
            public void VerifyRestored() { owner.Record("verify-restored"); if (owner.FailVerifyRestore) throw new InvalidOperationException("Injected recovery verification failure"); }
            public void Dispose() => owner.Record("dispose-backup");
        }
    }
}
