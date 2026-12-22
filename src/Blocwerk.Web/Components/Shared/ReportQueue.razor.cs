// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Code-behind for a report queue: lists the reports through <see cref="IContentReportService"/> and closes them by
/// removing the content or dismissing. On a wall's queue an admin can also remove the reported person from the wall,
/// which replaces the wall's invite link (<see cref="WallMemberEnd"/>).
/// </summary>
public partial class ReportQueue
{
    private IReadOnlyList<ContentReportView>? reports;
    private Guid? loadedWallId;
    private bool openOnly = true;
    private bool busy;
    private string? error;

    /// <summary>The wall whose queue this is, or null for the installation's queue (app admins).</summary>
    [Parameter]
    public Guid? WallId { get; set; }

    /// <summary>The wall's name, for the remove-member question; unused on the installation's queue.</summary>
    [Parameter]
    public string WallName { get; set; } = string.Empty;

    /// <summary>The wall's owner, who can't be removed: no remove button on reports about them.</summary>
    [Parameter]
    public Guid WallOwnerId { get; set; }

    /// <summary>Raised after a report was closed, so a count elsewhere can refresh.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Raised after a member was removed from the wall, so the page can reload its member list.</summary>
    [Parameter]
    public EventCallback OnMemberRemoved { get; set; }

    [Inject]
    private IContentReportService Reports { get; set; } = default!;

    [Inject]
    private IUserSuspensionService Suspensions { get; set; } = default!;

    [Inject]
    private ILogger<ReportQueue> Logger { get; set; } = default!;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        // Once per wall: a re-render of the page around the queue must not read the reports again.
        if (reports is not null && loadedWallId == WallId)
        {
            return;
        }

        loadedWallId = WallId;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            reports = await Reports.ListAsync(WallId, openOnly);
            error = null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException)
        {
            reports = [];
            error = "You can't see these reports here.";
        }
    }

    private Task ToggleOpenOnlyAsync(ChangeEventArgs e)
    {
        openOnly = e.Value is true;
        return LoadAsync();
    }

    private Task RemoveAsync(ContentReportView report) => HandleAsync(() => Reports.RemoveAsync(WallId, report.Id));

    private Task DismissAsync(ContentReportView report) => HandleAsync(() => Reports.DismissAsync(WallId, report.Id));

    /// <summary>
    /// After the member was removed from the wall, closes the open reports about them as a person or a boulder (nothing is
    /// deleted for those); reports on their comments, clips or photos stay open, so the content is removed or kept on purpose.
    /// </summary>
    private Task MemberRemovedAsync(Guid memberId) => HandleAsync(async () =>
    {
        foreach (var report in ClosedByRemoval(reports ?? [], memberId))
        {
            await Reports.RemoveAsync(WallId, report.Id);
        }

        await OnMemberRemoved.InvokeAsync();
    });

    /// <summary>The open reports that removing <paramref name="memberId"/> from the wall settles: about them or their boulders.</summary>
    internal static IReadOnlyList<ContentReportView> ClosedByRemoval(IEnumerable<ContentReportView> reports, Guid memberId) =>
        reports
            .Where(r => r.TargetUserId == memberId && r.Status == ReportStatus.Open)
            .Where(r => r.TargetKind is ReportTargetKind.Person or ReportTargetKind.Boulder)
            .ToList();

    private Task SuspendAsync(Guid userId) => HandleAsync(() => Suspensions.SuspendAsync(userId));

    private async Task HandleAsync(Func<Task> handle)
    {
        busy = true;
        error = null;
        try
        {
            await handle();
            await LoadAsync();
            await OnChanged.InvokeAsync();
        }
        catch (Exception ex) when (ex is UserFacingException || ModerationAnswers.IsGone(ex))
        {
            // Handled elsewhere meanwhile, or refused: the list as it is now, then why (reading the list clears the text).
            await LoadAsync();
            error = ReportErrorText.Of(ex, Logger);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ReportErrorText.Of(ex, Logger);
        }
        finally
        {
            busy = false;
        }
    }
}
