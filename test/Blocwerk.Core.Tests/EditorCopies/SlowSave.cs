// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The real editor of a panel on a page whose save takes as long as the test wants, and what that page has stored.</summary>
internal sealed class SlowSave : IAsyncDisposable
{
    private readonly List<Hold> stored = EditorWall.Holds();
    private readonly List<(Hold Hold, Hold Stored)> adding = [];
    private TaskCompletionSource answer = new();
    private Task saving = Task.CompletedTask;

    private PageCopy Copy { get; set; } = null!;

    /// <summary>The editor on the page.</summary>
    public WallPhotoEditor Editor => (WallPhotoEditor)Copy.Component;

    /// <summary>Every batch as it was sent: copies, as the server read them.</summary>
    public List<WallPhotoEditor.BatchChanges> Sent { get; } = [];

    /// <summary>What the page says became of the next batch; null when all of it was saved.</summary>
    public HoldBatchOutcome? Outcome { get; set; }

    /// <summary>New holds are added, but what is written to them afterwards is not.</summary>
    public bool NewHoldsStayUnfinished { get; set; }

    /// <summary>Opens the editor with the Move tool.</summary>
    public static async Task<SlowSave> OpenAsync()
    {
        var page = new SlowSave();
        page.Copy = await PageCopy.OpenAsync<WallPhotoEditor>(c => page.Parameters(c, EditorWall.Panel, EditorWall.Holds()), HistoryEditor.WithNewFace);
        await page.Copy.PressAsync("Select / Move");
        return page;
    }

    /// <summary>The hold as the editor shows it.</summary>
    public Hold Shown(Guid id) => Editor.Holds.Single(h => h.Id == id);

    /// <summary>Drags a hold to the right.</summary>
    public Task MoveAsync(Guid id, double dx = 0.02) =>
        Copy.CallAsync<WallPhotoEditor>("drag", e => Task.FromResult($"{e.CommitHoldMove(id.ToString(), dx, 0)}"));

    /// <summary>Puts a new hold on the photo and answers it.</summary>
    public async Task<Hold> AddAsync()
    {
        await Copy.PressAsync("Add hold");
        await Copy.FireAsync(
            "tap the photo", "click", p => p.Find("click", e => e.Tag == "svg" && e["class"] == "hold-overlay"), new MouseEventArgs { ClientX = 250, ClientY = 400 });
        await Copy.PressAsync("Select / Move");
        return Editor.EditLists.Added[^1];
    }

    /// <summary>Marks a hold as changed, to be saved with the rest.</summary>
    public Task MarkAsync(Guid id) => Copy.CallAsync<WallPhotoEditor>("mark", e =>
    {
        e.RedraftKeptDecisions([], [id]);
        return Task.FromResult(string.Empty);
    });

    /// <summary>Sets the squeeze axis, as the end of a drag across the hold does.</summary>
    public Task SqueezeAsync(Guid id, double dx, double dy = 0) => Copy.CallAsync<WallPhotoEditor>("squeeze", e =>
    {
        Call(e, "TakeSnapshot", false);
        Shown(id).SetSqueeze(new ShapePoint { Dx = dx, Dy = dy });
        e.EditLists.Updated.Add(id);
        return Task.FromResult(string.Empty);
    });

    /// <summary>Calls a private method of the editor.</summary>
    public Task InvokeAsync(string method, params object?[] args) => Copy.CallAsync<WallPhotoEditor>(method, e =>
    {
        Call(e, method, args);
        Call(e, "StateHasChanged");      // as after an event of the page
        return Task.FromResult(string.Empty);
    });

    /// <summary>Presses "Save Changes": from here on the save is under way.</summary>
    public async Task BeginAsync()
    {
        answer = new TaskCompletionSource();
        saving = Copy.PressAsync("Save Changes");
        await Copy.CallAsync<WallPhotoEditor>("look", _ => Task.FromResult(string.Empty));
    }

    /// <summary>The save is over: new holds have their ids, and with <paramref name="readAgain"/> the page hands in the stored holds.</summary>
    public async Task EndAsync(bool readAgain = true)
    {
        foreach (var (hold, copy) in adding)
        {
            hold.Id = copy.Id;
        }

        adding.Clear();
        if (readAgain)
        {
            var holds = stored.Select(h => h.Clone()).ToList();
            await GiveAsync(EditorWall.Panel, Outcome?.Merge(Editor.Holds, holds) ?? holds);
        }

        answer.SetResult();
        await saving;
    }

    /// <summary>The page hands in a panel and its holds.</summary>
    public Task GiveAsync(Guid panel, List<Hold> holds) => Copy.GiveAsync("holds", Parameters(Copy, panel, holds));

    /// <summary>One save with nothing done meanwhile; answers what was sent.</summary>
    public async Task<WallPhotoEditor.BatchChanges> SaveAsync()
    {
        await BeginAsync();
        await EndAsync();
        return Sent[^1];
    }

    /// <summary>Whether the button can be pressed now.</summary>
    public bool CanPress(string label) => Copy.Page.Button(label) is { } button && !button.Attributes.ContainsKey("disabled");

    public ValueTask DisposeAsync() => Copy.DisposeAsync();

    private static void Call(WallPhotoEditor editor, string method, params object?[] args) =>
        typeof(WallPhotoEditor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor, args);

    // As the server does it: the mark forgets what belonged to the old hold, then what was set in the same save is written.
    private static void Mark(Hold hold, HoldEdit? again)
    {
        hold.ForgetMountedHold();
        hold.SetPull(again?.Pull.Or(null));
        hold.SetSqueeze(again?.Squeeze.Or(null));
        hold.HoldProductId = again?.Product.Or(null);
    }

    private Dictionary<string, object?> Parameters(PageCopy copy, Guid panel, List<Hold> holds)
    {
        var parameters = EditorPlaces.Panel(copy, panel, holds);
        parameters[nameof(WallPhotoEditor.OnBatchSave)] = EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(copy, StoreAsync);
        return parameters;
    }

    private async Task StoreAsync(WallPhotoEditor.BatchChanges batch)
    {
        Sent.Add(new([.. batch.Added.Select(h => h.Clone())], [.. batch.Updated.Select(h => h.Clone())], [.. batch.Deleted], [.. batch.MarkedChanged])
        {
            ResetToCircle = batch.ResetToCircle,
            Restacked = batch.Restacked,
            AfterMark = batch.AfterMark,
        });
        foreach (var hold in batch.Updated.Where(h => Outcome?.NotUpdated.Contains(h.Id) != true))
        {
            stored[stored.FindIndex(h => h.Id == hold.Id)] = hold.Clone();
        }

        foreach (var hold in batch.Added)
        {
            var copy = hold.Clone();
            copy.Id = Guid.NewGuid();
            adding.Add((hold, copy));
            if (NewHoldsStayUnfinished)
            {
                (Outcome ??= new HoldBatchOutcome()).NotUpdated.Add(copy.Id);
            }

            stored.Add(copy);
        }

        stored.RemoveAll(h => batch.Deleted.Contains(h.Id));
        batch.Outcome = Outcome ?? (batch.MarkedChanged.Count > 0 ? new HoldBatchOutcome() : null);
        foreach (var hold in stored.Where(h => batch.MarkedChanged.Contains(h.Id)))
        {
            Mark(hold, batch.AfterMark.GetValueOrDefault(hold.Id));
            batch.Outcome!.Marked[hold.Id] = batch.AfterMark.GetValueOrDefault(hold.Id);
        }

        await answer.Task;
    }
}
