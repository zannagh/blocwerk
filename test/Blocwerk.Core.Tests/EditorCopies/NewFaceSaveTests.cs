// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// The same work done in today's editor, in the new one by the wide toolbar, and in the new one by a phone's own buttons:
/// each save has to send the same.
/// </summary>
public sealed class NewFaceSaveTests : EditorCopyTests
{
    private enum Way
    {
        Today,
        NewByTheToolbar,
        NewOnAPhone,
    }

    [Fact]
    public Task AddMovePaintAndName_SaveTheSame() => SameAsync(["Big blue", "Wood", "red"], async (copy, pick) =>
    {
        await pick("Add hold");
        await copy.PressAsync("Foot");
        await copy.FireAsync(
            "tap the photo", "click", p => p.Find("click", e => e.Tag == "svg" && e["class"] == "hold-overlay"), new MouseEventArgs { ClientX = 250, ClientY = 400 });
        await pick("Select / Move");
        await copy.TapAsync(EditorWall.Pocket);
        await copy.CallAsync<WallPhotoEditor>("drag", e => Task.FromResult($"{e.CommitHoldMove(EditorWall.Pocket.ToString(), 0.05, -0.02)}"));
        await copy.SetAsync("material", "change", e => e.Tag == "select" && e.Inner.Contains("\"Wood\"", StringComparison.Ordinal), "Wood");
        await pick("Paint colour");
        await copy.PressAsync("Red");
        await copy.TapAsync(EditorWall.Foot);
        await pick("Name hold");
        await copy.TapAsync(EditorWall.Outline);
        await copy.SetAsync("type a name", "input", e => e["placeholder"] == "Hold name...", "Big blue");
        await copy.PressAsync("OK");
    });

    [Fact]
    public Task OutlineStackPullPipetteAndDelete_SaveTheSame() => SameAsync(["StackedOnHoldId", "ShapePoints"], async (copy, pick) =>
    {
        await pick("Edit hold shape");
        await copy.TapAsync(EditorWall.Pocket);
        await copy.CallAsync<WallPhotoEditor>("shape", e => Task.FromResult(
            $"{e.CommitShapeEdit(EditorWall.Pocket.ToString(), "drag", [.. EditorWall.Octagon(0.05).SelectMany(p => new[] { p.Dx, p.Dy })], false)}"));
        await pick("Select / Move");
        await copy.TapAsync(EditorWall.Changed);
        await copy.PressAsync("Say that this hold is mounted ON another hold");
        await copy.TapAsync(EditorWall.New);
        await pick("Pull direction");
        await copy.CallAsync<WallPhotoEditor>("pull", async e => $"{await e.CommitPullDrag(EditorWall.New.ToString(), 0.03, 0.04)}");
        await pick("Pipette");
        await copy.PressAsync("Colour");
        await copy.TapAsync(EditorWall.Circle);
        await copy.TapAsync(EditorWall.Plain);
        await pick("Delete hold");
        await copy.TapAsync(EditorWall.Foot);
    });

    [Fact]
    public async Task ThePickedHoldsCard_SavesWhatTodaysToolsAndOptionsSave()
    {
        var today = await SavedAsync(
            Way.Today,
            async (copy, pick) =>
            {
                await pick("Name hold");
                await copy.TapAsync(EditorWall.Outline);
                await copy.SetAsync("type a name", "input", e => e["placeholder"] == "Hold name...", " Big blue ");
                await copy.PressAsync("OK");
                await pick("Edit hold shape");
                await copy.TapAsync(EditorWall.Plain);
                await pick("Select / Move");
                await copy.TapAsync(EditorWall.Pinch);
                await copy.PressAsync("Say the PHYSICAL hold was swapped");
                await copy.TapAsync(EditorWall.Foot);
                await PressExactlyAsync(copy, "Del");
            },
            review: false);
        var card = await SavedAsync(
            Way.NewOnAPhone,
            async (copy, pick) =>
            {
                await pick("Select / Move");
                await copy.TapAsync(EditorWall.Outline);
                await PressExactlyAsync(copy, "More");
                await copy.SetAsync("type a name", "change", e => e["placeholder"] == "No name", " Big blue ");
                await copy.SetAsync("the same name again", "change", e => e["placeholder"] == "No name", "Big blue");
                await copy.TapAsync(EditorWall.Plain);
                await PressExactlyAsync(copy, "Shape");
                await pick("Select / Move");
                await copy.TapAsync(EditorWall.Pinch);
                await PressExactlyAsync(copy, "Changed");
                await copy.TapAsync(EditorWall.Foot);
                await PressExactlyAsync(copy, "Remove");
            },
            review: false);
        Assert.Contains("Big blue", today, StringComparison.Ordinal);
        Assert.Contains(EditorWall.Pinch.ToString()[^2..], today, StringComparison.Ordinal);
        Assert.Equal(today, card);
    }

    // `expected` is in what was sent: two empty saves are the same too.
    private static async Task SameAsync(string[] expected, Func<PageCopy, Func<string, Task>, Task> work)
    {
        var today = await SavedAsync(Way.Today, work);
        Assert.NotEmpty(today);
        Assert.All(expected, e => Assert.Contains(e, today, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(today, await SavedAsync(Way.NewByTheToolbar, work));
        Assert.Equal(today, await SavedAsync(Way.NewOnAPhone, work));
    }

    private static async Task<string> SavedAsync(Way way, Func<PageCopy, Func<string, Task>, Task> work, bool review = true)
    {
        var saved = new List<string>();
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(
            c =>
            {
                var given = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
                given[nameof(WallPhotoEditor.OnBatchSave)] =
                    EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(c, batch => saved.Add(new CopyText().Steady(BatchText.Of(batch))));
                given[nameof(WallPhotoEditor.ChangeReview)] = review;
                if (way != Way.Today)
                {
                    given[nameof(WallPhotoEditor.Page)] = new WallEditorPage(1, 2, true, c.Host("Close"), c.Host<int>("Step"), default);
                }

                return given;
            },
            services =>
            {
                if (way != Way.Today)
                {
                    services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
                        .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
                        .Build()));
                }
            });

        await work(copy, way == Way.NewOnAPhone ? tool => PickOnPhoneAsync(copy, tool) : copy.PressAsync);
        await (way == Way.NewOnAPhone
            ? copy.FireAsync("save", "click", p => p.Find("click", e => e["class"] == "wall-top-save"), new MouseEventArgs())
            : copy.PressAsync("Save Changes"));
        return Assert.Single(saved);
    }

    private static Task PressExactlyAsync(PageCopy copy, string button) => copy.FireAsync(
        $"press {button}",
        "click",
        p => p.Find("click", e => e.Tag == "button" && e["class"].StartsWith("opt-btn", StringComparison.Ordinal) && e.Text.Trim() == button),
        new MouseEventArgs());

    // As a finger does: the group in the bar, once more for its relatives, then the row.
    private static async Task PickOnPhoneAsync(PageCopy copy, string label)
    {
        foreach (var (group, _) in WallEditorGroups.Bar)
        {
            LiveElement Button(LivePage page) => page.Find("click", e => e["data-group"] == group)!;
            if (Button(copy.Page)["aria-pressed"] != "true")
            {
                await copy.FireAsync($"pick {group}", "click", Button, new MouseEventArgs());
            }

            if (Button(copy.Page)["title"].StartsWith(label, StringComparison.Ordinal))
            {
                return;
            }

            if (Button(copy.Page)["aria-expanded"].Length == 0)
            {
                continue;
            }

            await copy.FireAsync($"open {group}", "click", Button, new MouseEventArgs());
            LiveElement? Row(LivePage page) => page.Find("click", e => e["class"] == "wall-row" && e.Text.StartsWith(label, StringComparison.Ordinal));
            if (Row(copy.Page) is not null)
            {
                await copy.FireAsync($"pick {label}", "click", Row, new MouseEventArgs());
                return;
            }

            await copy.FireAsync($"close {group}", "click", Button, new MouseEventArgs());
        }

        throw new InvalidOperationException($"No tool of the bar offers {label}.");
    }
}
