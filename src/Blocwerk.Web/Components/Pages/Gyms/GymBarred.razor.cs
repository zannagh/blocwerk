// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Who is barred from a gym, in its settings and for its admins. Nothing at all while nobody is.</summary>
public partial class GymBarred
{
    /// <summary>Asked before everything somebody added goes.</summary>
    internal const string TakeDownQuestion = "Delete all their comments, videos, ratings and grade votes in this gym's sections, and take down the "
        + "boulders they added? Deleted things can't be brought back. Their own logs stay.";

    private IReadOnlyList<GymBarView> bars = [];
    private Guid loadedFor;
    private bool busy;
    private string? error;
    private string? done;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets who is shown.</summary>
    internal IReadOnlyList<GymBarView> Shown => bars;

    /// <summary>Gets what the last action did.</summary>
    internal string? Said => done;

    [Inject]
    private IGymBarService Bars { get; set; } = null!;

    [Inject]
    private ILogger<GymBarred> Logger { get; set; } = null!;

    /// <summary>Deletes what they wrote and takes down the boulders they added.</summary>
    internal Task TakeDownAsync(GymBarView bar) => RunAsync(async () =>
        done = await Bars.TakeDownAsync(GymId, bar.Id) is > 0 and var count ? $"Taken down: {count}." : "There was nothing left to take down.");

    /// <summary>Lets them take part again.</summary>
    internal Task LiftAsync(GymBarView bar) => RunAsync(async () =>
    {
        await Bars.LiftAsync(GymId, bar.Id);
        done = "They can take part again.";
    });

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        // Once per gym: a change elsewhere in the settings draws this again.
        if (loadedFor == GymId)
        {
            return;
        }

        (loadedFor, error, done) = (GymId, null, null);
        await LoadAsync();
    }

    private static string? Because(ReportTargetKind? kind) => kind switch
    {
        ReportTargetKind.Comment => ", for a comment",
        ReportTargetKind.BetaVideo => ", for a video",
        ReportTargetKind.Boulder => ", for a boulder",
        _ => null,
    };

    private async Task LoadAsync()
    {
        try
        {
            bars = await Bars.ListAsync(GymId);
        }
        catch (UnauthorizedAccessException)
        {
            // No admin any more.
            bars = [];
        }
    }

    private async Task RunAsync(Func<Task> change)
    {
        if (busy)
        {
            return;
        }

        (busy, error, done) = (true, null, null);
        try
        {
            await change();
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "That didn't work", wallId: null);
        }

        await LoadAsync();
        busy = false;
    }
}
