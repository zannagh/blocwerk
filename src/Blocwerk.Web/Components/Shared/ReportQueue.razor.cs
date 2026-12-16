// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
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
    private ILogger<ReportQueue> Logger { get; set; } = default!;

    /// <inheritdoc />
    protected override Task OnParametersSetAsync() => LoadAsync();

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

    private async Task HandleAsync(Func<Task<ContentReportView>> handle)
    {
        busy = true;
        error = null;
        try
        {
            await handle();
            await LoadAsync();
            await OnChanged.InvokeAsync();
        }
        catch (InvalidOperationException ex)
        {
            // "Report not found" (handled elsewhere meanwhile) and the services' own refusals read as they are.
            error = ex.Message;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Handling a report failed");
            error = "That didn't work. Please try again.";
        }
        finally
        {
            busy = false;
        }
    }
}
