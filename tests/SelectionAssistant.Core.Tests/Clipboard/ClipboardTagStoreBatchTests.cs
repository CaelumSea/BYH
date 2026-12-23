using SelectionAssistant.Core.Clipboard;
using SelectionAssistant.Infrastructure.Configuration;
using Xunit;

namespace SelectionAssistant.Core.Tests.Clipboard;

public sealed class ClipboardTagStoreBatchTests
{
    private static readonly Guid Id1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Id2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Id3 = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public void AssignMany_AddsToMissingOnly_PreservesOtherTags_DoesNotMutateInput()
    {
        var data = new ClipboardTagData
        {
            CustomTags = ["考研", "工作"],
            Assignments = new Dictionary<Guid, IReadOnlySet<string>>
            {
                [Id1] = new HashSet<string> { "考研" },
                [Id2] = new HashSet<string> { ClipboardTagData.FavoriteTagName },
            },
        };

        (ClipboardTagData next, int changed) = ClipboardTagStore.AssignMany(data, [Id1, Id2, Id3], " 考研 ");

        Assert.Equal(2, changed);
        Assert.Single(next.Assignments[Id1]);
        Assert.Contains("考研", next.Assignments[Id1]);
        Assert.Equal(2, next.Assignments[Id2].Count);
        Assert.Contains(ClipboardTagData.FavoriteTagName, next.Assignments[Id2]);
        Assert.Contains("考研", next.Assignments[Id2]);
        Assert.Equal(["考研"], next.Assignments[Id3]);
        Assert.Equal(["考研"], data.Assignments[Id1]); // original untouched
        Assert.False(data.Assignments.ContainsKey(Id3));
    }

    [Fact]
    public void AssignMany_NoEffectiveChange_ReturnsSameReference()
    {
        var data = new ClipboardTagData
        {
            CustomTags = ["考研"],
            Assignments = new Dictionary<Guid, IReadOnlySet<string>>
            {
                [Id1] = new HashSet<string> { "考研" },
            },
        };

        (ClipboardTagData next, int changed) = ClipboardTagStore.AssignMany(data, [Id1], "考研");
        Assert.Equal(0, changed);
        Assert.Same(data, next);

        (next, changed) = ClipboardTagStore.AssignMany(data, [Id2], "   ");
        Assert.Equal(0, changed);
        Assert.Same(data, next);

        (next, changed) = ClipboardTagStore.AssignMany(data, [], "考研");
        Assert.Equal(0, changed);
        Assert.Same(data, next);
    }

    [Fact]
    public void UnassignMany_RemovesFromSelected_DropsEmptyKey_KeepsOthers()
    {
        var data = new ClipboardTagData
        {
            CustomTags = ["考研", "政治"],
            Assignments = new Dictionary<Guid, IReadOnlySet<string>>
            {
                [Id1] = new HashSet<string> { "考研" },
                [Id2] = new HashSet<string> { "考研", "政治" },
                [Id3] = new HashSet<string> { "考研" },
            },
        };

        (ClipboardTagData next, int changed) = ClipboardTagStore.UnassignMany(data, [Id1, Id2], "考研");

        Assert.Equal(2, changed);
        Assert.False(next.Assignments.ContainsKey(Id1)); // only tag removed -> key dropped
        Assert.Equal(["政治"], next.Assignments[Id2]);
        Assert.Equal(["考研"], next.Assignments[Id3]); // unselected untouched
        Assert.True(data.Assignments.ContainsKey(Id1)); // input untouched

        (ClipboardTagData same, int zero) = ClipboardTagStore.UnassignMany(next, [Id1], "考研");
        Assert.Equal(0, zero);
        Assert.Same(next, same);
    }
}
