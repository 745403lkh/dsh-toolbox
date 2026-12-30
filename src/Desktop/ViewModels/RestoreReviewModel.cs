using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WpfShell
{
    internal enum ReviewKind { Add, Replace, Same, Enable, Disable, Reorder, Field }
    internal enum ReviewFilter { Changes, Add, Replace, Same, Plugins, Fields }

    internal sealed record ReviewItem(ReviewKind Kind, string Name, string Detail)
    {
        internal static ReviewItem File(ReviewKind kind, string path) => new(kind, Path.GetFileName(path), path);
        internal ReviewFilter Group => Kind switch
        {
            ReviewKind.Add => ReviewFilter.Add,
            ReviewKind.Replace => ReviewFilter.Replace,
            ReviewKind.Same => ReviewFilter.Same,
            ReviewKind.Field => ReviewFilter.Fields,
            _ => ReviewFilter.Plugins
        };
    }

    // The filtered list is for inspection only. Restore always uses the complete reviewed plan.
    internal sealed class RestoreReviewModel
    {
        private readonly ReviewItem[] rows;
        private readonly Dictionary<ReviewFilter, int> counts;
        internal int FileChanges => Count(ReviewFilter.Add) + Count(ReviewFilter.Replace);
        internal int Count(ReviewFilter filter) => filter == ReviewFilter.Changes ? FileChanges : counts.GetValueOrDefault(filter);

        internal RestoreReviewModel(IEnumerable<ReviewItem> items)
        {
            rows = items.ToArray();
            counts = rows.GroupBy(x => x.Group).ToDictionary(g => g.Key, g => g.Count());
        }

        internal ReviewItem[] Filter(ReviewFilter filter, string query)
        {
            string term = query?.Trim() ?? "";
            return rows.Where(x => (filter == ReviewFilter.Changes
                    ? x.Kind is ReviewKind.Add or ReviewKind.Replace : x.Group == filter)
                && (term.Length == 0 || x.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || x.Detail.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        }
    }
}
