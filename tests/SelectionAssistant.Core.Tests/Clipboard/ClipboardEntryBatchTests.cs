using SelectionAssistant.Core.Clipboard;
using Xunit;

namespace SelectionAssistant.Core.Tests.Clipboard;

public sealed class ClipboardEntryBatchTests
{
    private static readonly Guid Id1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Id2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Id3 = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid UnknownId = Guid.Parse("99999999-9999-9999-9999-999999999999");

    [Fact]
    public void AddEntryTags_AddsToBothTextAndImage_NewestFirst()
    {
        var entries = new List<ClipboardEntry>
        {
            new() { Id = Id1, Kind = ClipboardEntryKind.Text, Text = "a", EntryTags = ["old"] },
            new() { Id = Id2, Kind = ClipboardEntryKind.Image, ImageFileName = "x.png" },
            new() { Id = Id3, Kind = ClipboardEntryKind.Text, Text = "c", EntryTags = ["keep"] },
        };

        int changed = ClipboardEntryBatch.AddEntryTags(entries, [Id1, Id2], "  AWS  ", 12);

        Assert.Equal(2, changed);
        Assert.Equal(["AWS", "old"], entries[0].EntryTags);
        Assert.Equal(["AWS"], entries[1].EntryTags);
        Assert.Equal(["keep"], entries[2].EntryTags);
    }

    [Fact]
    public void AddEntryTags_SkipsDuplicatesCapUnknownAndEmptyTag()
    {
        var fullTags = Enumerable.Range(1, 12).Select(i => $"t{i}").ToList();
        var entries = new List<ClipboardEntry>
        {
            new() { Id = Id1, Text = "dup", EntryTags = ["AWS"] },
            new() { Id = Id2, Text = "full", EntryTags = fullTags },
            new() { Id = Id3, Text = "ok", EntryTags = [] },
        };

        int changed = ClipboardEntryBatch.AddEntryTags(entries, [Id1, Id2, UnknownId], "AWS", 12);

        Assert.Equal(0, changed);
        Assert.Equal(12, entries[1].EntryTags.Count);
        Assert.Single(entries[0].EntryTags);

        Assert.Equal(0, ClipboardEntryBatch.AddEntryTags(entries, [Id3], "   ", 12));
        Assert.Equal(0, ClipboardEntryBatch.AddEntryTags(entries, [], "AWS", 12));
    }

    [Fact]
    public void AddEntryTags_PartiallyApplicable_ReturnsOnlyModifiedCount()
    {
        var entries = new List<ClipboardEntry>
        {
            new() { Id = Id1, Text = "a", EntryTags = ["AWS"] },
            new() { Id = Id2, Text = "b", EntryTags = [] },
        };

        int changed = ClipboardEntryBatch.AddEntryTags(entries, [Id1, Id2], "AWS", 12);

        Assert.Equal(1, changed);
        Assert.Single(entries[0].EntryTags);
        Assert.Equal(["AWS"], entries[1].EntryTags);
    }

    [Fact]
    public void RemoveEntryTags_RemovesOnlyFromSelectedOrdinalMatch()
    {
        var entries = new List<ClipboardEntry>
        {
            new() { Id = Id1, Text = "a", EntryTags = ["aws", "AWS"] },
            new() { Id = Id2, Text = "b", EntryTags = ["AWS", "keep"] },
        };

        int changed = ClipboardEntryBatch.RemoveEntryTags(entries, [Id1], "AWS");

        Assert.Equal(1, changed);
        Assert.Equal(["aws"], entries[0].EntryTags);
        Assert.Equal(["AWS", "keep"], entries[1].EntryTags);
        Assert.Equal(0, ClipboardEntryBatch.RemoveEntryTags(entries, [Id3], "AWS"));
        Assert.Equal(0, ClipboardEntryBatch.RemoveEntryTags(entries, [Id1], ""));
    }

    [Fact]
    public void SetGroupOverride_SkipsImagesAndLinksSensitiveFlag()
    {
        var entries = new List<ClipboardEntry>
        {
            new() { Id = Id1, Kind = ClipboardEntryKind.Text, Text = "a", Group = ClipboardGroup.Link },
            new() { Id = Id2, Kind = ClipboardEntryKind.Image, ImageFileName = "x.png", Group = ClipboardGroup.Text },
            new() { Id = Id3, Kind = ClipboardEntryKind.Text, Text = "secret", Group = ClipboardGroup.Sensitive, IsSensitive = true },
        };

        int changed = ClipboardEntryBatch.SetGroupOverride(entries, [Id1, Id2, Id3], ClipboardGroup.Sensitive);

        Assert.Equal(2, changed); // Id1 + Id3 (Id3's GroupOverride was null -> becomes Sensitive)
        Assert.Equal(ClipboardGroup.Sensitive, entries[0].GroupOverride);
        Assert.True(entries[0].IsSensitive);
        Assert.Null(entries[1].GroupOverride);
        Assert.False(entries[1].IsSensitive);
        Assert.True(entries[2].IsSensitive);
    }

    [Fact]
    public void SetGroupOverride_RevertToAuto_RestoresAutoSensitivity_AndIsIdempotent()
    {
        var entries = new List<ClipboardEntry>
        {
            new() { Id = Id1, Text = "a", Group = ClipboardGroup.Sensitive, GroupOverride = ClipboardGroup.Link, IsSensitive = false },
            new() { Id = Id2, Text = "b", Group = ClipboardGroup.Text, GroupOverride = ClipboardGroup.Sensitive, IsSensitive = true },
        };

        int changed = ClipboardEntryBatch.SetGroupOverride(entries, [Id1, Id2], null);

        Assert.Equal(2, changed);
        Assert.Null(entries[0].GroupOverride);
        Assert.True(entries[0].IsSensitive); // auto group is Sensitive
        Assert.Null(entries[1].GroupOverride);
        Assert.False(entries[1].IsSensitive);

        // Second identical call changes nothing -> 0 (lets service skip disk write).
        Assert.Equal(0, ClipboardEntryBatch.SetGroupOverride(entries, [Id1, Id2], null));
    }
}
