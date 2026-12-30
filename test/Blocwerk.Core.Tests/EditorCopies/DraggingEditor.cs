// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The editor of a panel, its holds, and what it hands over when saved.</summary>
internal sealed class DraggingEditor
{
    private readonly List<Hold> holds = EditorWall.Holds();
    private Dictionary<string, object?> parameters = [];

    public PageCopy Copy { get; private set; } = null!;

    public WallPhotoEditor.BatchChanges? Sent { get; private set; }

    public static async Task<DraggingEditor> OpenAsync()
    {
        var page = new DraggingEditor();
        page.Copy = await PageCopy.OpenAsync<WallPhotoEditor>(page.Given);
        return page;
    }

    /// <summary>Drags on a hold, with a render of the page in the middle; says which hold.</summary>
    public async Task<Guid> DragAsync(string drag)
    {
        // Something else is pending, so the editor already holds its copy from before.
        await Copy.PressAsync("Select / Move");
        await Copy.CallAsync<WallPhotoEditor>("move another", e => Task.FromResult($"{e.CommitHoldMove(EditorWall.Plain.ToString(), -0.01, 0)}"));
        return drag switch
        {
            "move" => await MoveAsync(),
            "outline" => await OutlineAsync(),
            "pull" => await PullAsync(),
            "squeeze" => await SqueezeAsync(),
            _ => await TiltAsync(),
        };
    }

    private Dictionary<string, object?> Given(PageCopy copy)
    {
        parameters = EditorPlaces.Panel(copy, EditorWall.Panel, holds);
        parameters[nameof(WallPhotoEditor.OnBatchSave)] =
            EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(this, changes => Sent = changes);
        return parameters;
    }

    // The same list, as when the page renders for a reason of its own.
    private Task RenderAsync() => Copy.GiveAsync("the page renders", parameters);

    private async Task<Guid> MoveAsync()
    {
        await RenderAsync();
        await Copy.CallAsync<WallPhotoEditor>(
            "let go", e => Task.FromResult($"{e.CommitHoldMove(EditorWall.Circle.ToString(), 0.05, 0.02)}"));
        return EditorWall.Circle;
    }

    private async Task<Guid> OutlineAsync()
    {
        await Copy.PressAsync("Edit hold shape");
        await Copy.TapAsync(EditorWall.Outline);
        await RenderAsync();
        var points = EditorWall.Octagon(0.05).SelectMany(p => new[] { p.Dx, p.Dy }).ToArray();
        await Copy.CallAsync<WallPhotoEditor>(
            "let go", e => Task.FromResult($"{e.CommitShapeEdit(EditorWall.Outline.ToString(), "drag", points, false)}"));
        return EditorWall.Outline;
    }

    private async Task<Guid> PullAsync()
    {
        await Copy.PressAsync("Pull direction");
        await Copy.TapAsync(EditorWall.Foot);
        await RenderAsync();
        await Copy.CallAsync<WallPhotoEditor>(
            "let go", async e => $"{await e.CommitPullDrag(EditorWall.Foot.ToString(), 0.03, 0.04)}");
        return EditorWall.Foot;
    }

    private async Task<Guid> SqueezeAsync()
    {
        await Copy.PressAsync("Pull direction");
        await Copy.PressAsync("Squeeze");
        await Copy.FireAsync(
            "press",
            "pointerdown",
            p => p.Find("pointerdown", e => e["data-hold"] == EditorWall.Foot.ToString()),
            new PointerEventArgs { ClientX = 300, ClientY = 700 });
        await RenderAsync();
        await Copy.FireAsync(
            "release", "pointerup", p => p.Find("pointerup", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 340, ClientY = 730 });
        return EditorWall.Foot;
    }

    private async Task<Guid> TiltAsync()
    {
        await Copy.PressAsync("Tilt hold shape");
        await Copy.TapAsync(EditorWall.Outline);
        await Copy.FireAsync(
            "press the handle",
            "mousedown",
            p => p.Find("mousedown", e => e["title"] == "Drag to tilt polygon" || e["fill"] == "#9b59ff"),
            new MouseEventArgs { ClientX = 500, ClientY = 500 });
        await RenderAsync();
        foreach (var x in new[] { 520, 560 })
        {
            await Copy.FireAsync(
                "drag", "pointermove", p => p.Find("pointermove", e => e.Tag == "svg"), new PointerEventArgs { ClientX = x, ClientY = 510 });
            await RenderAsync();
        }

        await Copy.FireAsync(
            "let go", "pointerup", p => p.Find("pointerup", e => e.Tag == "svg"), new PointerEventArgs { ClientX = 560, ClientY = 510 });
        return EditorWall.Outline;
    }
}
