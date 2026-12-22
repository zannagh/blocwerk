// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>What the reader may do to a boulder of a section itself. The service checks each again.</summary>
public partial class SectionBoulderActions
{
    private bool busy;

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    /// <summary>Gets or sets the boulder with what the reader may do.</summary>
    [Parameter]
    [EditorRequired]
    public SectionBoulderDetail Detail { get; set; } = null!;

    /// <summary>Gets or sets what is called when the boulder changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    /// <summary>Gets what happened, where the page alone does not show it.</summary>
    internal string? Said { get; private set; }

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderActions> Logger { get; set; } = null!;

    /// <summary>Asked before what one climber marked as gone comes back.</summary>
    internal static string BringBackAllQuestion(int boulders) =>
        $"One climber marked this boulder and {(boulders == 2 ? "1 other" : $"{boulders - 1} others")} in this gym as gone, "
        + $"from 7 days before this one until now. Bring all {boulders} back? "
        + "Some of them may really be gone: you would have to mark those as gone again.";

    /// <summary>Marks the boulder as gone.</summary>
    internal Task ArchiveAsync() => RunAsync(() => Boulders.ArchiveAsync(Detail.Boulder.Id), "The boulder was not marked as gone");

    /// <summary>Brings the boulder back.</summary>
    internal Task BringBackAsync() => RunAsync(() => Boulders.BringBackAsync(Detail.Boulder.Id), "The boulder was not brought back");

    /// <summary>Brings back what the same climber marked as gone, from 7 days before this one on.</summary>
    internal Task BringBackAllAsync() => RunAsync(
        async () =>
        {
            var (back, left) = await Boulders.BringBackAllAsync(Detail.Boulder.Id);
            Said = $"{SectionPage.Count(back)} brought back." + (left > 0 ? $" {left} did not fit: a section can have {SectionBoulderService.MaxStanding} boulders." : null);
        },
        "The boulders were not brought back");

    private async Task RunAsync(Func<Task> change, string failed)
    {
        if (busy)
        {
            return;
        }

        (busy, Error, Said) = (true, null, null);
        try
        {
            await change();
            await OnChanged.InvokeAsync();
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, failed, wallId: null);
        }
        finally
        {
            busy = false;
        }
    }
}
