// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// What was reported in a gym's sections, for its admins and moderators; anybody else reads a missing gym. Neither who reported
/// nor whose it is reaches the page: <see cref="IGymReportService"/> leaves both out. An admin can bar whoever it is by.
/// </summary>
public partial class GymReports
{
    private GymView? gym;
    private IReadOnlyList<GymReportView> reports = [];
    private GymReportView? barring;
    private GymReportView? removed;
    private bool openOnly = true;
    private bool loading = true;
    private bool busy;
    private string? error;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    /// <summary>Gets the reports the page shows.</summary>
    internal IReadOnlyList<GymReportView> Shown => reports;

    /// <summary>Gets what the last action was refused with.</summary>
    internal string? Error => error;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IGymReportService Reports { get; set; } = null!;

    [Inject]
    private ILogger<GymReports> Logger { get; set; } = null!;

    private bool Admin => gym?.MyRole == GymRole.Admin;

    /// <summary>The address of a gym's reports.</summary>
    internal static string Href(Guid gymId) => $"/gyms/{gymId}/reports";

    /// <summary>What the button that acts on a report does.</summary>
    internal static string RemoveLabel(ReportTargetKind kind) => kind switch
    {
        ReportTargetKind.Boulder => "Take it down",
        ReportTargetKind.BetaVideo => "Delete video",
        _ => "Delete comment",
    };

    /// <summary>Asked before it is done.</summary>
    internal static string RemoveQuestion(ReportTargetKind kind) => kind switch
    {
        ReportTargetKind.Boulder => "Take this boulder down? Climbers no longer see it. What they logged on it stays.",
        ReportTargetKind.BetaVideo => "Delete this video? It can't be brought back.",
        _ => "Delete this comment? It can't be brought back.",
    };

    /// <summary>Closes a report and leaves what was reported.</summary>
    internal Task DismissAsync(GymReportView report) => HandleAsync(() => Reports.DismissAsync(GymId, report.Id));

    /// <summary>Deletes the comment or the clip, or takes the boulder down.</summary>
    internal Task RemoveAsync(GymReportView report) => HandleAsync(async () =>
    {
        await Reports.RemoveAsync(GymId, report.Id);
        removed = report;
    });

    /// <summary>Shows the open ones only, or the closed ones too.</summary>
    internal Task ShowAsync(bool open)
    {
        openOnly = open;
        return LoadAsync();
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        (error, barring, removed) = (null, null, null);
        await LoadAsync();
        loading = false;
    }

    // Only who holds a role reads this page; a role lost while it is open leaves a missing gym.
    private async Task LoadAsync()
    {
        try
        {
            var read = await Gyms.GetAsync(GymId);
            reports = read?.MyRole is null ? [] : await Reports.ListAsync(GymId, openOnly);
            gym = read?.MyRole is null ? null : read;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            (gym, reports) = (null, []);
        }
    }

    // Read again either way: somebody else of the gym may have handled it meanwhile.
    private async Task HandleAsync(Func<Task> handle)
    {
        if (busy)
        {
            return;
        }

        (busy, error, removed) = (true, null, null);
        try
        {
            await handle();
        }
        catch (Exception ex)
        {
            error = ActionErrorText.Describe(ex, Logger, "That didn't work", wallId: null);
        }

        await LoadAsync();
        busy = false;
    }
}
