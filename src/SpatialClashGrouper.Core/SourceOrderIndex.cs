using System;

namespace SpatialClashGrouper.Core
{
    // Tracks shifting native child indices without rescanning a large collection per move.
    public sealed class SourceOrderIndex
    {
        private readonly int[] tree;
        private readonly bool[] removed;
        public SourceOrderIndex(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            tree = new int[count + 1]; removed = new bool[count];
            for (int i = 1; i <= count; i++) tree[i] = i & -i;
        }
        public int GetCurrentIndex(int originalIndex)
        {
            Check(originalIndex);
            int sum = 0;
            for (int i = originalIndex + 1; i > 0; i -= i & -i) sum += tree[i];
            return sum - 1;
        }
        public void Remove(int originalIndex)
        {
            Check(originalIndex);
            removed[originalIndex] = true;
            for (int i = originalIndex + 1; i < tree.Length; i += i & -i) tree[i]--;
        }
        private void Check(int index)
        {
            if (index < 0 || index >= removed.Length) throw new ArgumentOutOfRangeException(nameof(index));
            if (removed[index]) throw new InvalidOperationException("The original child was already moved.");
        }
    }
}
