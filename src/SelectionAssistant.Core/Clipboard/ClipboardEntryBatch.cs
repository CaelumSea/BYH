namespace SelectionAssistant.Core.Clipboard;

/// <summary>
/// Pure batch mutations over a <see cref="ClipboardEntry"/> list for multi-select
/// operations in the history window. Callers (<c>ClipboardHistoryService</c>) hold
/// their lock, call once, and persist once when the returned count is non-zero.
/// Semantics mirror the single-entry methods on the service:
/// - annotation tags (<see cref="AddEntryTags"/> / <see cref="RemoveEntryTags"/>)
///   work for BOTH text and image entries; newest tag is prepended; duplicates and
///   the per-entry cap are skipped;
/// - group override (<see cref="SetGroupOverride"/>) skips image entries and keeps
///   <see cref="ClipboardEntry.IsSensitive"/> in lockstep with the effective group.
/// </summary>
public static class ClipboardEntryBatch
{
    /// <summary>Adds <paramref name="tag"/> (trimmed) to every selected entry that
    /// does not already carry it and is below <paramref name="maxTagsPerEntry"/>.
    /// Returns the number of entries actually modified.</summary>
    public static int AddEntryTags(
        List<ClipboardEntry> entries,
        IReadOnlyCollection<Guid> ids,
        string? tag,
        int maxTagsPerEntry)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(ids);

        string trimmed = tag?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || ids.Count == 0)
        {
            return 0;
        }

        var wanted = new HashSet<Guid>(ids);
        int changed = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            ClipboardEntry current = entries[i];
            if (!wanted.Contains(current.Id) ||
                current.EntryTags.Count >= maxTagsPerEntry ||
                current.EntryTags.Any(t => string.Equals(t, trimmed, StringComparison.Ordinal)))
            {
                continue;
            }

            var next = new List<string>(current.EntryTags.Count + 1) { trimmed };
            next.AddRange(current.EntryTags);
            entries[i] = current with { EntryTags = next };
            changed++;
        }

        return changed;
    }

    /// <summary>Removes <paramref name="tag"/> (trimmed, ordinal) from every
    /// selected entry that carries it. Returns the number of entries modified.</summary>
    public static int RemoveEntryTags(
        List<ClipboardEntry> entries,
        IReadOnlyCollection<Guid> ids,
        string? tag)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(ids);

        string trimmed = tag?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || ids.Count == 0)
        {
            return 0;
        }

        var wanted = new HashSet<Guid>(ids);
        int changed = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            ClipboardEntry current = entries[i];
            if (!wanted.Contains(current.Id) ||
                !current.EntryTags.Any(t => string.Equals(t, trimmed, StringComparison.Ordinal)))
            {
                continue;
            }

            List<string> next = current.EntryTags
                .Where(t => !string.Equals(t, trimmed, StringComparison.Ordinal))
                .ToList();
            entries[i] = current with { EntryTags = next };
            changed++;
        }

        return changed;
    }

    /// <summary>Sets <see cref="ClipboardEntry.GroupOverride"/> (null = revert to
    /// auto) on every selected TEXT entry and derives <see cref="ClipboardEntry.IsSensitive"/>
    /// from the effective group (same rule as single-row SetGroupOverride). Image
    /// entries are skipped. Returns the number of entries modified.</summary>
    public static int SetGroupOverride(
        List<ClipboardEntry> entries,
        IReadOnlyCollection<Guid> ids,
        ClipboardGroup? group)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return 0;
        }

        var wanted = new HashSet<Guid>(ids);
        int changed = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            ClipboardEntry current = entries[i];
            if (!wanted.Contains(current.Id) || current.Kind == ClipboardEntryKind.Image)
            {
                continue;
            }

            bool newSensitive = (group ?? current.Group) == ClipboardGroup.Sensitive;
            if (current.GroupOverride == group && current.IsSensitive == newSensitive)
            {
                continue;
            }

            entries[i] = current with
            {
                GroupOverride = group,
                IsSensitive = newSensitive,
            };
            changed++;
        }

        return changed;
    }
}
