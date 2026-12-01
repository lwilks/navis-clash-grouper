using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Autodesk.Navisworks.Api;
using Autodesk.Navisworks.Api.Clash;

namespace SpatialClashGrouper.Navisworks2027
{
    internal static class StateFingerprint
    {
        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> ScalarCache = new ConcurrentDictionary<Type, PropertyInfo[]>();

        public static string Hash(Action<BinaryWriter> write)
        {
            using (var hash = SHA256.Create())
            {
                using (var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write))
                using (var writer = new BinaryWriter(stream)) write(writer);
                return BitConverter.ToString(hash.Hash!).Replace("-", "");
            }
        }

        public static void Tree(BinaryWriter writer, SavedItem item)
        {
            writer.Write(item.GetType().FullName ?? "");
            writer.Write(item.Guid.ToString("D"));
            Metadata(writer, item);
            if (item is GroupItem group)
            {
                writer.Write(group.Children.Count);
                foreach (SavedItem child in group.Children) Tree(writer, child);
            }
        }

        public static string MetadataHash(SavedItem item) => Hash(writer => Metadata(writer, item));

        private static void Metadata(BinaryWriter writer, SavedItem item)
        {
            ScalarProperties(writer, item);
            foreach (Comment comment in item.Comments)
            {
                writer.Write("comment");
                ScalarProperties(writer, comment);
                ScalarProperties(writer, comment.Author);
            }
            writer.Write("end-comments");
            if (item is IClashResult result)
            {
                ScalarProperties(writer, result.Center);
                ScalarProperties(writer, result.AssignedTo);
                ScalarProperties(writer, result.ApprovedBy);
                ScalarProperties(writer, result.ResolvedBy);
                ScalarProperties(writer, result.ExternalLink);
            }
            if (item is ClashTest test) ScalarProperties(writer, test.DefaultAssignee);
        }

        private static bool IsScalar(Type type) => type.IsEnum || type.IsPrimitive || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTime);

        // The stable public scalar metadata is captured without accessing internal native handles.
        private static void ScalarProperties(BinaryWriter writer, object? value)
        {
            if (value == null) { writer.Write("null"); return; }
            var properties = ScalarCache.GetOrAdd(value.GetType(), type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.Name != "IsReadOnly" && p.Name != "IsDisposed")
                .Where(p => IsScalar(Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType))
                .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray());
            foreach (var property in properties)
            {
                writer.Write(property.Name);
                var data = property.GetValue(value, null);
                writer.Write(data != null);
                if (data is double number) writer.Write(number);
                else if (data is DateTime date) writer.Write(date.ToBinary());
                else if (data != null) writer.Write(Convert.ToString(data, CultureInfo.InvariantCulture) ?? "");
            }
        }
    }
}
