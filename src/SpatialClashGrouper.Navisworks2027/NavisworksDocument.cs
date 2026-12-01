using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.Clash;
using SpatialClashGrouper.Core;
using NwApplication = Autodesk.Navisworks.Api.Application;

namespace SpatialClashGrouper.Navisworks2027
{
    internal sealed class NavisworksDocument : IGroupingDocument
    {
        private readonly Document document;
        private readonly int threadId = Thread.CurrentThread.ManagedThreadId;
        private readonly string identity = Guid.NewGuid().ToString("D");
        private readonly Dictionary<string, Location> sources = new Dictionary<string, Location>(StringComparer.Ordinal);
        private readonly Dictionary<string, ClashResultGroup> destinations = new Dictionary<string, ClashResultGroup>(StringComparer.Ordinal);
        private readonly Dictionary<string, ClashTest> activeTests = new Dictionary<string, ClashTest>(StringComparer.Ordinal);
        private DocumentClashTests Data => document.GetClash().TestsData;
        public NavisworksDocument(Document document)
        {
            this.document = document;
            if (typeof(Document).Assembly.GetName().Version?.Major != 24 || typeof(ClashTest).Assembly.GetName().Version?.Major != 24)
                throw new NotSupportedException("This build requires the Navisworks 2027 API (assembly version 24).");
        }
        public IReadOnlyList<TestChoice> Tests()
        {
            EnsureHost();
            return Data.Value.TestsRoot.Children.OfType<ClashTest>()
                .Select(t => new TestChoice(t.Guid.ToString("D"), t.DisplayName, CountResults(t))).ToArray();
        }
        public DocumentSnapshot Capture(IReadOnlyCollection<string> testIds, bool protectExistingGroups)
        {
            EnsureHost();
            var selected = ResolveTests(testIds);
            var snapshots = new List<TestSnapshot>();
            double scale = UnitConversion.ScaleFactor(document.Units, Units.Meters);
            if (scale <= 0 || double.IsInfinity(scale) || double.IsNaN(scale)) throw new InvalidOperationException("Unsupported document units.");
            foreach (var test in selected)
            {
                var points = new List<ClashPoint>();
                var names = new List<string>();
                int protectedCount = 0;
                Collect(test, false, protectExistingGroups, scale, points, names, ref protectedCount);
                snapshots.Add(new TestSnapshot(test.Guid.ToString("D"), test.DisplayName, points, protectedCount, names));
            }
            var revision = StateFingerprint.Hash(writer =>
            {
                writer.Write(document.CurrentFileName ?? "");
                writer.Write((int)document.Units);
                foreach (var test in selected) StateFingerprint.Tree(writer, test);
            });
            return new DocumentSnapshot(identity, revision, snapshots);
        }
        public IRecoveryPoint CreateRecoveryPoint(IReadOnlyCollection<string> testIds, bool protectExistingGroups)
        {
            EnsureHost();
            if (document.IsActiveTransaction) throw new InvalidOperationException("Finish the active document transaction before grouping.");
            sources.Clear(); destinations.Clear(); activeTests.Clear();
            var tests = ResolveTests(testIds);
            foreach (var test in tests)
            {
                activeTests.Add(test.Guid.ToString("D"), test);
                IndexSources(test, test.Guid.ToString("D"));
            }
            return new RecoveryPoint(this, tests, protectExistingGroups);
        }
        public IEditBatch BeginBatch(string name)
        {
            EnsureHost();
            return new EditBatch(document.BeginTransaction(name));
        }
        public string CreateGroup(string testId, string name)
        {
            EnsureHost();
            var test = activeTests[testId];
            int index = test.Children.Count;
            using (var template = new ClashResultGroup { DisplayName = name, Guid = Guid.NewGuid() })
                Data.TestsInsertCopy(test, index, template);
            var native = (ClashResultGroup)test.Children[index];
            var id = native.Guid.ToString("D");
            destinations.Add(id, native);
            return id;
        }
        public void MoveResult(string testId, string resultId, string groupId)
        {
            EnsureHost();
            var source = sources[testId + "/" + resultId];
            if (source.TestId != testId) throw new InvalidOperationException("A result cannot cross test boundaries.");
            int index = source.Order.GetCurrentIndex(source.OriginalIndex);
            if (source.Parent.Children[index].Guid.ToString("D") != resultId)
                throw new InvalidOperationException("Source membership changed during apply.");
            var destination = destinations[groupId];
            Data.TestsMove(source.Parent, index, destination, destination.Children.Count);
            source.Order.Remove(source.OriginalIndex);
        }
        public void VerifyGroups(IReadOnlyList<ProposedGroup> groups)
        {
            EnsureHost();
            var created = destinations.Values.ToDictionary(g => g.Parent.Guid.ToString("D") + "/" + g.DisplayName, StringComparer.Ordinal);
            foreach (var proposed in groups)
            {
                if (!created.TryGetValue(proposed.TestId + "/" + proposed.Name, out var native))
                    throw new InvalidOperationException("A proposed group was not created with its previewed name and test.");
                var actual = native.Children.Select(item => item.Guid.ToString("D")).OrderBy(id => id, StringComparer.Ordinal);
                var expected = proposed.Group.Members.Select(p => p.Id).OrderBy(id => id, StringComparer.Ordinal);
                if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
                    throw new InvalidOperationException("Native group membership does not match the preview.");
            }
        }
        private void IndexSources(GroupItem parent, string testId)
        {
            var order = new SourceOrderIndex(parent.Children.Count);
            for (int i = 0; i < parent.Children.Count; i++)
            {
                var item = parent.Children[i];
                if (item is ClashResult result)
                    sources.Add(testId + "/" + result.Guid.ToString("D"), new Location(testId, parent, i, order));
                else if (item is GroupItem group) IndexSources(group, testId);
            }
        }
        private List<ClashTest> ResolveTests(IEnumerable<string> ids)
        {
            var available = Data.Value.TestsRoot.Children.OfType<ClashTest>().ToDictionary(t => t.Guid.ToString("D"), StringComparer.Ordinal);
            return ids.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => available.TryGetValue(id, out var test) ? test : throw new InvalidOperationException("A selected test no longer exists.")).ToList();
        }
        private static void Collect(GroupItem parent, bool inGroup, bool protect, double scale, List<ClashPoint> points, List<string> names, ref int protectedCount)
        {
            foreach (SavedItem item in parent.Children)
            {
                names.Add(item.DisplayName);
                if (item.Guid == Guid.Empty) throw new InvalidOperationException("A clash item has no stable GUID; grouping is not safe.");
                if (item is ClashResult result)
                {
                    if (protect && inGroup) protectedCount++;
                    else
                    {
                        var center = result.Center;
                        points.Add(new ClashPoint(result.Guid.ToString("D"), center.X * scale, center.Y * scale, center.Z * scale));
                    }
                }
                else if (item is ClashResultGroup group) Collect(group, true, protect, scale, points, names, ref protectedCount);
                else throw new InvalidOperationException("An unsupported item was found inside a clash test.");
            }
        }
        private static int CountResults(GroupItem parent) => parent.Children.Sum(item => item is ClashResult ? 1 : item is GroupItem group ? CountResults(group) : 0);
        private void EnsureHost()
        {
            if (Thread.CurrentThread.ManagedThreadId != threadId) throw new InvalidOperationException("Navisworks API access must remain on its owning thread.");
            if (document.IsDisposed || !ReferenceEquals(NwApplication.ActiveDocument, document))
                throw new InvalidOperationException("The active document changed. Reopen Spatial Clash Grouper.");
        }
        private sealed class Location
        {
            public Location(string testId, GroupItem parent, int index, SourceOrderIndex order)
            { TestId = testId; Parent = parent; OriginalIndex = index; Order = order; }
            public string TestId { get; }
            public GroupItem Parent { get; }
            public int OriginalIndex { get; }
            public SourceOrderIndex Order { get; }
        }
        private sealed class EditBatch : IEditBatch
        {
            private readonly Transaction transaction;
            public EditBatch(Transaction transaction) { this.transaction = transaction; }
            public void Commit() => transaction.Commit();
            public void Dispose() => transaction.Dispose();
        }
        private sealed class RecoveryPoint : IRecoveryPoint
        {
            private readonly NavisworksDocument owner;
            private readonly List<ClashTest> backups = new List<ClashTest>();
            private readonly Dictionary<string, string> metadata = new Dictionary<string, string>(StringComparer.Ordinal);
            private readonly Dictionary<string, string> protectedGroups = new Dictionary<string, string>(StringComparer.Ordinal);
            private readonly DocumentSnapshot original;
            private readonly string[] testIds;
            private readonly bool protect;
            public RecoveryPoint(NavisworksDocument owner, List<ClashTest> tests, bool protect)
            {
                this.owner = owner; this.protect = protect;
                testIds = tests.Select(t => t.Guid.ToString("D")).ToArray();
                original = owner.Capture(testIds, protect);
                try
                {
                    foreach (var test in tests)
                    {
                        backups.Add((ClashTest)test.CreateCopy());
                        CollectMetadata(test, test.Guid.ToString("D"), metadata);
                        if (protect)
                            foreach (var group in test.Children.OfType<ClashResultGroup>())
                                protectedGroups.Add(test.Guid.ToString("D") + "/" + group.Guid.ToString("D"), StateFingerprint.Hash(w => StateFingerprint.Tree(w, group)));
                    }
                }
                catch { Dispose(); throw; }
            }
            public void VerifyPreservation()
            {
                var current = new Dictionary<string, string>(StringComparer.Ordinal);
                var groups = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var test in owner.ResolveTests(testIds))
                {
                    CollectMetadata(test, test.Guid.ToString("D"), current);
                    if (protect)
                        foreach (var group in test.Children.OfType<ClashResultGroup>())
                            groups.Add(test.Guid.ToString("D") + "/" + group.Guid.ToString("D"), StateFingerprint.Hash(w => StateFingerprint.Tree(w, group)));
                }
                if (metadata.Count != current.Count || metadata.Any(pair => !current.TryGetValue(pair.Key, out var value) || pair.Value != value))
                    throw new InvalidOperationException("Result identity or metadata changed while grouping.");
                if (protectedGroups.Any(pair => !groups.TryGetValue(pair.Key, out var value) || pair.Value != value))
                    throw new InvalidOperationException("A protected group changed while grouping.");
            }
            private static void CollectMetadata(GroupItem parent, string testId, Dictionary<string, string> target)
            {
                foreach (SavedItem item in parent.Children)
                    if (item is ClashResult result) target.Add(testId + "/" + result.Guid.ToString("D"), StateFingerprint.MetadataHash(result));
                    else if (item is GroupItem group) CollectMetadata(group, testId, target);
            }
            public void Restore()
            {
                owner.EnsureHost();
                var root = owner.Data.Value.TestsRoot;
                var failures = new List<Exception>();
                foreach (var backup in backups)
                {
                    try
                    {
                        int index = root.Children.Select((item, i) => new { item, i }).Single(x => x.item.Guid == backup.Guid).i;
                        owner.Data.TestsReplaceWithCopy(root, index, backup);
                    }
                    catch (Exception error) { failures.Add(error); }
                }
                if (failures.Count > 0) throw new AggregateException("One or more tests could not be restored.", failures);
            }
            public void VerifyRestored()
            {
                var restored = owner.Capture(testIds, protect);
                if (restored.Revision != original.Revision) throw new InvalidOperationException("The recovery copy does not match the original test state.");
            }
            public void Dispose() { foreach (var backup in backups) backup.Dispose(); }
        }
    }

    internal sealed class TestChoice
    {
        public TestChoice(string id, string name, int count) { Id = id; Name = name; Count = count; }
        public string Id { get; }
        public string Name { get; }
        public int Count { get; }
        public override string ToString() => Name + " (" + Count + " clashes)";
    }
}
