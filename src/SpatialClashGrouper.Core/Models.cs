using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace SpatialClashGrouper.Core
{
    public enum ProximityMode { XY, XYZ }

    public sealed class GroupingSettings
    {
        public GroupingSettings(double horizontal, double vertical, double maximumExtent,
            ProximityMode mode, bool protectExistingGroups = true)
        {
            if (!Numeric.IsPositiveFinite(horizontal)) throw new ArgumentOutOfRangeException(nameof(horizontal));
            if (!Numeric.IsPositiveFinite(vertical)) throw new ArgumentOutOfRangeException(nameof(vertical));
            if (!Numeric.IsPositiveFinite(maximumExtent)) throw new ArgumentOutOfRangeException(nameof(maximumExtent));
            if (!Enum.IsDefined(typeof(ProximityMode), mode)) throw new ArgumentOutOfRangeException(nameof(mode));
            Horizontal = horizontal;
            Vertical = vertical;
            MaximumExtent = maximumExtent;
            Mode = mode;
            ProtectExistingGroups = protectExistingGroups;
        }
        // All distances and coordinates in the engine are metres.
        public double Horizontal { get; }
        public double Vertical { get; }
        public double MaximumExtent { get; }
        public ProximityMode Mode { get; }
        public bool ProtectExistingGroups { get; }
    }

    public sealed class ClashPoint
    {
        public ClashPoint(string id, double x, double y, double z)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A stable clash ID is required.", nameof(id));
            Id = id; X = x; Y = y; Z = z;
        }
        public string Id { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public bool IsFinite => Numeric.IsFinite(X) && Numeric.IsFinite(Y) && Numeric.IsFinite(Z);
    }

    public sealed class SpatialGroup
    {
        internal SpatialGroup(IEnumerable<ClashPoint> points, ProximityMode mode)
        {
            var members = points.OrderBy(p => p.Id, StringComparer.Ordinal).ToArray();
            Members = Array.AsReadOnly(members);
            var bounds = new Bounds(members[0]);
            foreach (var point in members.Skip(1)) bounds = bounds.Extend(point);
            // Bounds midpoint is stable and does not overflow like a naive coordinate sum.
            X = bounds.MinX / 2 + bounds.MaxX / 2;
            Y = bounds.MinY / 2 + bounds.MaxY / 2;
            Z = bounds.MinZ / 2 + bounds.MaxZ / 2;
            Extent = bounds.Extent(mode);
        }
        public IReadOnlyList<ClashPoint> Members { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double Extent { get; }
    }

    public sealed class ClusteringResult
    {
        internal ClusteringResult(List<SpatialGroup> groups, List<ClashPoint> singletons, List<ClashPoint> invalid)
        {
            Groups = groups.AsReadOnly(); Singletons = singletons.AsReadOnly(); Invalid = invalid.AsReadOnly();
        }
        public IReadOnlyList<SpatialGroup> Groups { get; }
        public IReadOnlyList<ClashPoint> Singletons { get; }
        public IReadOnlyList<ClashPoint> Invalid { get; }
    }

    internal static class Numeric
    {
        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        public static bool IsPositiveFinite(double value) => value > 0 && IsFinite(value);
        public static double Norm(double x, double y, double z = 0)
        {
            x = Math.Abs(x); y = Math.Abs(y); z = Math.Abs(z);
            var scale = Math.Max(x, Math.Max(y, z));
            if (scale == 0 || double.IsInfinity(scale)) return scale;
            return scale * Math.Sqrt((x / scale) * (x / scale) + (y / scale) * (y / scale) + (z / scale) * (z / scale));
        }
    }

    internal readonly struct Bounds
    {
        public Bounds(ClashPoint point) : this(point.X, point.Y, point.Z, point.X, point.Y, point.Z) { }
        private Bounds(double minX, double minY, double minZ, double maxX, double maxY, double maxZ)
        { MinX = minX; MinY = minY; MinZ = minZ; MaxX = maxX; MaxY = maxY; MaxZ = maxZ; }
        public double MinX { get; }
        public double MinY { get; }
        public double MinZ { get; }
        public double MaxX { get; }
        public double MaxY { get; }
        public double MaxZ { get; }
        public Bounds Extend(ClashPoint p) => new Bounds(Math.Min(MinX, p.X), Math.Min(MinY, p.Y), Math.Min(MinZ, p.Z),
            Math.Max(MaxX, p.X), Math.Max(MaxY, p.Y), Math.Max(MaxZ, p.Z));
        public double Extent(ProximityMode mode) => Numeric.Norm(MaxX - MinX, MaxY - MinY, mode == ProximityMode.XYZ ? MaxZ - MinZ : 0);
    }
}
