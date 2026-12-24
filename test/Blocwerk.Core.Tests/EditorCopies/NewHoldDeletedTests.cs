// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>A new hold that is deleted before its first save was never on the wall, so the save says nothing of it.</summary>
public sealed class NewHoldDeletedTests : EditorCopyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItIsNeitherAddedNorDeleted(bool newFace)
    {
        var sent = new List<(int Added, int Updated, int Deleted, int Marked)>();
        await using var copy = await OpenAsync(newFace, sent);
        var kept = await AddAsync(copy, 250);
        var gone = await AddAsync(copy, 700);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(gone);

        await copy.PressAsync("Save Changes");

        Assert.Equal((1, 0, 0, 0), Assert.Single(sent));
        Assert.Contains(Editor(copy).Holds, h => h.Id == kept);
        Assert.DoesNotContain(Editor(copy).Holds, h => h.Id == gone);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheOnlyChange_LeavesNothingUnsaved(bool newFace)
    {
        await using var copy = await OpenAsync(newFace, []);
        var gone = await AddAsync(copy, 250);
        await copy.PressAsync("Delete hold");
        await copy.TapAsync(gone);

        Assert.False(Editor(copy).HasUnsavedChanges);
    }

    [Fact]
    public async Task AHoldThatWasPutOnIt_IsOnTheWallItself()
    {
        var sent = new List<(int Added, int Updated, int Deleted, int Marked)>();
        await using var copy = await OpenAsync(newFace: false, sent);
        var gone = await AddAsync(copy, 250);
        await copy.PressAsync("Select / Move");
        await copy.TapAsync(EditorWall.Changed);
        await copy.PressAsync("Say that this hold is mounted ON another hold");
        await copy.TapAsync(gone);
        Assert.Equal(gone, Upper().StackedOnHoldId);

        await copy.PressAsync("Delete hold");
        await copy.TapAsync(gone);
        await copy.PressAsync("Save Changes");

        Assert.Null(Upper().StackedOnHoldId);
        Assert.Equal((0, 1, 0, 0), Assert.Single(sent));

        Entities.Hold Upper() => Editor(copy).Holds.Single(h => h.Id == EditorWall.Changed);
    }

    [Fact]
    public async Task DeletedWhileItsFirstSaveIsUnderWay_ItIsDeletedByTheNext()
    {
        var saved = Guid.NewGuid();
        var deleted = new List<Guid>();
        WallPhotoEditor? editor = null;
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(c =>
        {
            var given = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
            given[nameof(WallPhotoEditor.OnBatchSave)] = EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(c, async batch =>
            {
                deleted.AddRange(batch.Deleted);
                if (batch.Added is [var hold])
                {
                    hold.Id = saved;      // as HoldBatchSaver does
                    await Delete(editor!, saved);
                }
            });
            return given;
        });
        editor = Editor(copy);
        await AddAsync(copy, 250);

        await copy.PressAsync("Save Changes");
        await copy.PressAsync("Save Changes");

        Assert.Equal([saved], deleted);
    }

    private static Task Delete(WallPhotoEditor editor, Guid hold) => (Task)typeof(WallPhotoEditor)
        .GetMethod("RequestDeleteAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(editor, [hold])!;

    private static WallPhotoEditor Editor(PageCopy copy) => (WallPhotoEditor)copy.Component;

    private static async Task<Guid> AddAsync(PageCopy copy, int x)
    {
        var before = Editor(copy).Holds.Select(h => h.Id).ToHashSet();
        if (!copy.Page.Button("Add hold")!["class"].Contains("is-active", StringComparison.Ordinal))
        {
            await copy.PressAsync("Add hold");
        }

        await copy.FireAsync(
            "tap the photo", "click", p => p.Find("click", e => e.Tag == "svg" && e["class"] == "hold-overlay"), new MouseEventArgs { ClientX = x, ClientY = 400 });
        return Editor(copy).Holds.Single(h => !before.Contains(h.Id)).Id;
    }

    private static Task<PageCopy> OpenAsync(bool newFace, List<(int Added, int Updated, int Deleted, int Marked)> sent) => PageCopy.OpenAsync<WallPhotoEditor>(
        c =>
        {
            var given = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
            given[nameof(WallPhotoEditor.OnBatchSave)] = EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(
                c, batch => sent.Add((batch.Added.Count, batch.Updated.Count, batch.Deleted.Count, batch.MarkedChanged.Count)));
            return given;
        },
        services =>
        {
            if (newFace)
            {
                services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
                    .Build()));
            }
        });
}
