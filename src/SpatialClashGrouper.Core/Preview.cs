using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace SpatialClashGrouper.Core
{
    public sealed class TestSnapshot
    {
        public TestSnapshot(string id, string name, IEnumerable<ClashPoint> eligible, int protectedCount, IEnumerable<string> existingNames)
        {
            Id = id; Name = name; Eligible = Array.AsReadOnly(eligible.ToArray());
            ProtectedCount = protectedCount; ExistingNames = Array.AsReadOnly(existingNames.ToArray());
        }
        public string Id { get; }
        public string Name { get; }
        public IReadOnlyList<ClashPoint> Eligible { get; }
        public int ProtectedCount { get; }
        public IReadOnlyList<string> ExistingNames { get; }
    }

    public sealed class DocumentSnapshot
    {
        public DocumentSnapshot(string identity, string revision, IEnumerable<TestSnapshot> tests)
        { Identity = identity; Revision = revision; Tests = Array.AsReadOnly(tests.ToArray()); }
        public string Identity { get; }
        public string Revision { get; }
        public IReadOnlyList<TestSnapshot> Tests { get; }
    }

    public sealed class ProposedGroup
    {
        internal ProposedGroup(string testId, string testName, string name, SpatialGroup group)
        { TestId = testId; TestName = testName; Name = name; Group = group; }
        public string TestId { get; }
        public string TestName { get; }
        public string Name { get; }
        public SpatialGroup Group { get; }
        public int Count => Group.Members.Count;
        public double X => Group.X;
        public double Y => Group.Y;
        public double Z => Group.Z;
        public double Extent => Group.Extent;
    }

    public sealed class TestPreview
    {
        internal TestPreview(TestSnapshot test, ClusteringResult result)
        { TestId = test.Id; TestName = test.Name; GroupCount = result.Groups.Count; GroupedCount = result.Groups.Sum(g => g.Members.Count);
            SingletonCount = result.Singletons.Count; InvalidCount = result.Invalid.Count; ProtectedCount = test.ProtectedCount; }
        public string TestId { get; }
        public string TestName { get; }
        public int GroupCount { get; }
        public int GroupedCount { get; }
        public int SingletonCount { get; }
        public int InvalidCount { get; }
        public int ProtectedCount { get; }
    }

    public sealed class GroupingPreview
    {
        internal GroupingPreview(DocumentSnapshot snapshot, GroupingSettings settings, List<ProposedGroup> groups, List<TestPreview> tests)
        { Snapshot = snapshot; Settings = settings; Groups = groups.AsReadOnly(); Tests = tests.AsReadOnly(); }
        public DocumentSnapshot Snapshot { get; }
        public GroupingSettings Settings { get; }
        public IReadOnlyList<ProposedGroup> Groups { get; }
        public IReadOnlyList<TestPreview> Tests { get; }
    }

    public sealed class PreviewBuilder
    {
        public GroupingPreview Build(DocumentSnapshot snapshot, GroupingSettings settings, CancellationToken token = default)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            token.ThrowIfCancellationRequested();
            var groups = new List<ProposedGroup>();
            var summaries = new List<TestPreview>();
            foreach (var test in snapshot.Tests.OrderBy(t => t.Id, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                var result = new SpatialClusterer().Cluster(test.Eligible, settings, token);
                summaries.Add(new TestPreview(test, result));
                var names = new HashSet<string>(test.ExistingNames, StringComparer.OrdinalIgnoreCase);
                foreach (var group in result.Groups)
                {
                    token.ThrowIfCancellationRequested();
                    var stem = string.Format(CultureInfo.InvariantCulture, "SCG X={0:F2} Y={1:F2}{2} m | {3} clashes", group.X, group.Y,
                        settings.Mode == ProximityMode.XYZ ? string.Format(CultureInfo.InvariantCulture, " Z={0:F2}", group.Z) : "", group.Members.Count);
                    var name = stem;
                    int suffix = 2;
                    while (!names.Add(name)) name = stem + " (" + (suffix++).ToString(CultureInfo.InvariantCulture) + ")";
                    groups.Add(new ProposedGroup(test.Id, test.Name, name, group));
                }
            }
            return new GroupingPreview(snapshot, settings, groups, summaries);
        }
    }
}
