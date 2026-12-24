// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.HoldHistory;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The real editor with a clock the test moves, and what undo and redo have to bring back.</summary>
internal sealed class HistoryEditor : IAsyncDisposable
{
    private readonly MutableTestClock clock;

    private HistoryEditor(PageCopy copy, MutableTestClock clock) => (Copy, this.clock) = (copy, clock);

    /// <summary>The page in use.</summary>
    public PageCopy Copy { get; }

    /// <summary>The editor on it.</summary>
    public WallPhotoEditor Editor => (WallPhotoEditor)Copy.Component;

    /// <summary>The editor of a panel, where an update is reviewed.</summary>
    public static Task<HistoryEditor> PanelAsync() => OpenAsync(EditorPlaces.PanelAsync);

    /// <summary>The editor of a wall with one photo, where "mark as changed" is a draft.</summary>
    public static Task<HistoryEditor> SinglePhotoAsync() =>
        OpenAsync(more => EditorPlaces.SinglePhotoAsync(editing: true, admin: true, more: more));

    /// <summary>The wall has the new face, the only one that records.</summary>
    public static void WithNewFace(IServiceCollection services) => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:" + NewWallEditorWalls.Key] = EditorWall.WallId.ToString() })
        .Build()));

    /// <summary>More than a second goes by: the next edit is a step of its own.</summary>
    public void Wait() => clock.Advance(TimeSpan.FromSeconds(2));

    /// <summary>A moment goes by.</summary>
    public void Blink() => clock.Advance(TimeSpan.FromMilliseconds(100));

    /// <summary>Takes one edit back; false when there was none.</summary>
    public Task<bool> UndoAsync() => AskAsync("undo", e =>
    {
        var can = e.CanUndo;
        e.UndoEdit();
        return can;
    });

    /// <summary>Does one edit again; false when there was none.</summary>
    public Task<bool> RedoAsync() => AskAsync("redo", e =>
    {
        var can = e.CanRedo;
        e.RedoEdit();
        return can;
    });

    public Task<bool> CanUndoAsync() => AskAsync("can undo", e => e.CanUndo);

    public Task<bool> CanRedoAsync() => AskAsync("can redo", e => e.CanRedo);

    /// <summary>The holds and the six lists as they are now.</summary>
    public EditorState State() => new([.. Editor.Holds.Select(h => h.Clone())], Editor.EditLists.Copy());

    /// <summary>Makes the edit, takes it back and does it again, comparing everything.</summary>
    public async Task StepAsync(string what, Func<Task> edit)
    {
        Wait();
        var before = State();
        await edit();
        var after = State();
        Assert.False(before.Differences(after) is null, $"{what}: nothing changed");
        Assert.True(await UndoAsync(), $"{what}: nothing to undo");
        Assert.True(before.Differences(State()) is null, $"{what}, undone: {before.Differences(State())}");
        Assert.True(await RedoAsync(), $"{what}: nothing to redo");
        Assert.True(after.Differences(State()) is null, $"{what}, redone: {after.Differences(State())}");
    }

    public Task MoveAsync(Guid hold, double dx, double dy) =>
        Copy.CallAsync<WallPhotoEditor>("drag a hold", e => Task.FromResult($"{e.CommitHoldMove(hold.ToString(), dx, dy)}"));

    public Task ShapeAsync(Guid hold, string kind, List<ShapePoint> points) => Copy.CallAsync<WallPhotoEditor>(
        kind, e => Task.FromResult($"{e.CommitShapeEdit(hold.ToString(), kind, [.. points.SelectMany(p => new[] { p.Dx, p.Dy })], false)}"));

    public Task ResizeAsync(int thousandths) =>
        Copy.SetAsync("resize", "input", e => e["type"] == "range" && e["max"] == "40", $"{thousandths}");

    public Task SelectAsync(string listed, string choice) =>
        Copy.SetAsync("choose " + choice, "change", e => e.Tag == "select" && e.Inner.Contains(listed, StringComparison.Ordinal), choice);

    public Task CheckAsync() => Copy.SetAsync("tick", "change", e => e["type"] == "checkbox", true);

    public Task TapPhotoAsync(int x, int y) => Copy.FireAsync(
        "tap the photo", "click", p => p.Find("click", e => e.Tag == "svg" && e["class"] == "hold-overlay"), new MouseEventArgs { ClientX = x, ClientY = y });

    /// <summary>One drag of the tilt handle, from press to release.</summary>
    public async Task TiltAsync(int dx)
    {
        await Copy.FireAsync(
            "press the tilt handle", "mousedown", p => p.Find("mousedown", e => e["title"] == "Drag to tilt polygon" || e["fill"] == "#9b59ff"), new MouseEventArgs { ClientX = 500, ClientY = 500 });
        await Copy.FireAsync("drag it", "pointermove", p => p.Find("pointermove", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 500 + dx, ClientY = 510 });
        await Copy.FireAsync("let it go", "pointerup", p => p.Find("pointerup", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 500 + dx, ClientY = 510 });
    }

    /// <summary>A drag across a hold, which sets its squeeze axis.</summary>
    public async Task SqueezeAsync(Guid hold)
    {
        await Copy.FireAsync(
            "press on the pinch", "pointerdown", p => p.Find("pointerdown", e => e["data-hold"] == hold.ToString()), new PointerEventArgs { ClientX = 300, ClientY = 700 });
        await Copy.FireAsync("release", "pointerup", p => p.Find("pointerup", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 340, ClientY = 730 });
    }

    /// <summary>Calls a private method of the editor, for what only a child component can say.</summary>
    public Task InvokeAsync(string method, params object?[] args) => Copy.CallAsync<WallPhotoEditor>(method, async e =>
    {
        var found = typeof(WallPhotoEditor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!;
        if (found.Invoke(e, args) is Task running)
        {
            await running;
        }

        return string.Empty;
    });

    public ValueTask DisposeAsync() => Copy.DisposeAsync();

    private static async Task<HistoryEditor> OpenAsync(Func<Action<IServiceCollection>, Task<PageCopy>> open)
    {
        var clock = new MutableTestClock(new DateTimeOffset(2026, 12, 24, 20, 0, 0, TimeSpan.Zero));
        return new HistoryEditor(await open(services =>
        {
            WithNewFace(services);
            services.AddSingleton<TimeProvider>(clock);
        }), clock);
    }

    private async Task<bool> AskAsync(string step, Func<WallPhotoEditor, bool> ask)
    {
        var answer = false;
        await Copy.CallAsync<WallPhotoEditor>(step, e =>
        {
            answer = ask(e);
            return Task.FromResult($"{answer}");
        });
        return answer;
    }

    /// <summary>The working copy at one moment.</summary>
    internal sealed record EditorState(List<Hold> Holds, EditLists Lists)
    {
        /// <summary>What is not the same, or null.</summary>
        public string? Differences(EditorState other)
        {
            if (!Holds.Select(h => h.Id).SequenceEqual(other.Holds.Select(h => h.Id)))
            {
                return "other holds, or in another order";
            }

            var fields = Holds.Zip(other.Holds).SelectMany(p => HoldFields.Differences(p.First, p.Second)).ToList();
            if (fields.Count > 0)
            {
                return "fields " + string.Join(", ", fields);
            }

            var same = Lists.Added.Select(h => h.Id).SequenceEqual(other.Lists.Added.Select(h => h.Id))
                && (Lists with { Added = [] }).SameAs(other.Lists with { Added = [] });
            return same ? null : "the lists";
        }
    }
}
