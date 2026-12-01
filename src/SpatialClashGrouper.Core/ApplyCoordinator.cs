using System;
using System.Collections.Generic;
using System.Linq;

namespace SpatialClashGrouper.Core
{
    public interface IEditBatch : IDisposable { void Commit(); }
    public interface IRecoveryPoint : IDisposable
    {
        void VerifyPreservation();
        void Restore();
        void VerifyRestored();
    }
    public interface IGroupingDocument
    {
        DocumentSnapshot Capture(IReadOnlyCollection<string> testIds, bool protectExistingGroups);
        IRecoveryPoint CreateRecoveryPoint(IReadOnlyCollection<string> testIds, bool protectExistingGroups);
        IEditBatch BeginBatch(string name);
        string CreateGroup(string testId, string name);
        void MoveResult(string testId, string resultId, string groupId);
        void VerifyGroups(IReadOnlyList<ProposedGroup> groups);
    }
    public sealed class ApplyFailedException : Exception
    {
        public ApplyFailedException(bool restored, Exception cause) : base(restored
            ? "Grouping failed. The selected tests were restored from recovery copies."
            : "Grouping failed and recovery could not be verified. The document may be partially modified. Do not overwrite your original file.", cause)
        { Restored = restored; }
        public bool Restored { get; }
    }

    public sealed class ApplyCoordinator
    {
        public void Apply(IGroupingDocument document, GroupingPreview preview)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            if (preview == null) throw new ArgumentNullException(nameof(preview));
            var ids = preview.Snapshot.Tests.Select(t => t.Id).ToArray();
            var current = document.Capture(ids, preview.Settings.ProtectExistingGroups);
            if (current.Identity != preview.Snapshot.Identity || current.Revision != preview.Snapshot.Revision)
                throw new InvalidOperationException("The document or selected tests changed after preview. Generate a new preview.");
            if (preview.Groups.Count == 0) return;
            using (var recovery = document.CreateRecoveryPoint(ids, preview.Settings.ProtectExistingGroups))
            using (var batch = document.BeginBatch("Spatial Clash Grouper"))
            {
                Exception? failure = null;
                bool restored = false;
                try
                {
                    foreach (var proposed in preview.Groups)
                    {
                        var groupId = document.CreateGroup(proposed.TestId, proposed.Name);
                        foreach (var point in proposed.Group.Members)
                            document.MoveResult(proposed.TestId, point.Id, groupId);
                    }
                    document.VerifyGroups(preview.Groups);
                    recovery.VerifyPreservation();
                }
                catch (Exception error)
                {
                    failure = error;
                    try { recovery.Restore(); recovery.VerifyRestored(); restored = true; }
                    catch (Exception recoveryError) { failure = new AggregateException(error, recoveryError); }
                }
                // The Navisworks transaction contract requires Commit, including after recovery.
                // Never imply that disposing an uncommitted transaction will roll back edits.
                try { batch.Commit(); }
                catch (Exception commitError)
                {
                    throw new ApplyFailedException(false, failure == null ? commitError : new AggregateException(failure, commitError));
                }
                if (failure != null) throw new ApplyFailedException(restored, failure);
            }
        }
    }
}
