// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The app admin's demo card on a source wall: its state, and the create and refresh buttons.</summary>
public partial class DemoAdminCard
{
    private const string NotLive =
        "A demo is made from this wall. Nobody can read it yet: look over its names and photos and save, and it goes live.";

    private const string Live =
        "A demo of this wall is live: an anonymised copy anyone can read through its share link. A refresh copies this "
        + "wall again, in place: same link, new made-up climbers.";

    private DemoCard? card;
    private bool busy;
    private string? message;

    /// <summary>The page's wall.</summary>
    [Parameter]
    public Guid WallId { get; set; }

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        card = null;
        if (await Demos.IsAppAdminAsync(CancellationToken.None))
        {
            card = await Demos.CardAsync(WallId, CancellationToken.None);
        }
    }

    private Task CreateAsync() => RunAsync(async () =>
    {
        var made = await Demos.CreateAsync(WallId, CancellationToken.None);
        card = await Demos.CardAsync(WallId, CancellationToken.None);
        return $"Demo made: {made.Boulders} boulders, {made.Holds} holds, {made.Pseudonyms} made-up climbers. Look it over to put it live.";
    });

    private Task RefreshAsync(Guid demoWallId) => RunAsync(async () =>
    {
        var done = await Demos.RefreshAsync(demoWallId, CancellationToken.None);
        return $"Refreshed: {done.Boulders} boulders, {done.Holds} holds, {done.Pseudonyms} made-up climbers.";
    });

    private async Task RunAsync(Func<Task<string>> action)
    {
        busy = true;
        message = null;
        try
        {
            message = await action();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            Logger.LogWarning(ex, "Demo action on wall {WallId} refused", WallId);
            message = ex.Message;
        }
        finally
        {
            busy = false;
        }
    }
}
