// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Plan;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Where the people who run a gym set, move and take off the dates of its sections.</summary>
public partial class GymPlanPage
{
    // Where a refusal is shown: at a section's row, at the top (empty) or in the box for several.
    private static readonly Guid Bulk = new("ffffffff-ffff-ffff-ffff-ffffffffffff");

    private static readonly IReadOnlyList<string> Zones =
        [.. TimeZoneInfo.GetSystemTimeZones().Where(z => z.HasIanaId).Select(z => z.Id).Order(StringComparer.Ordinal)];

    private readonly HashSet<Guid> ticked = [];
    private GymSettingPlan? plan;
    private string gymName = "Gym";
    private string zone = string.Empty;
    private DateOnly? bulkDay;
    private string? error;
    private Guid errorFor;
    private string? said;
    private bool busy;
    private bool loading = true;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    [Inject]
    private ISettingPlanService Plans { get; set; } = null!;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    /// <summary>The address of a gym's setting plan.</summary>
    public static string Href(Guid gymId) => $"/gyms/{gymId}/plan";

    protected override async Task OnParametersSetAsync()
    {
        ticked.Clear();
        await ReadAsync();
        zone = plan?.TimeZoneId ?? zone;
        loading = false;
    }

    // A gym without a zone is offered the browser's, for whoever sets the first date to confirm.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || zone.Length > 0)
        {
            return;
        }

        try
        {
            if (await JS.InvokeAsync<string?>("bwTime.zone") is { } found && Zones.Contains(found))
            {
                zone = found;
                StateHasChanged();
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            // The list is there to choose from.
        }
    }

    private async Task ReadAsync()
    {
        plan = await Plans.ReadAsync(GymId);
        gymName = plan is null ? gymName : (await Gyms.GetAsync(GymId))?.Name ?? gymName;
    }

    private void Tick(Guid id, bool on)
    {
        said = null;
        _ = on ? ticked.Add(id) : ticked.Remove(id);
    }

    private async Task SetAsync(IReadOnlyCollection<Guid> ids, DateOnly day, TimeOnly? finishBy, Guid at)
    {
        IReadOnlyList<Guid> dropped = [];
        await RunAsync(
            async () => dropped = await Plans.SetAsync(GymId, ids, day, finishBy, zone.Length > 0 ? zone : null),
            at,
            $"{(ids.Count == 1 ? "1 section" : $"{ids.Count} sections")} set to {SettingPlanWords.Day(day)}.");
        if (error is null && dropped.Count > 0)
        {
            var names = plan!.Sections.Where(s => dropped.Contains(s.SectionId)).Select(s => s.Name);
            said += $" With this time zone a date would be past, so it was taken off: {string.Join(", ", names)}. Pick a new day there.";
        }
    }

    private async Task SetTickedAsync()
    {
        await SetAsync([.. ticked], bulkDay!.Value, null, Bulk);
        if (error is null)
        {
            ticked.Clear();
        }
    }

    private Task ClearAsync(Guid id) => RunAsync(() => Plans.ClearAsync(GymId, [id]), id, "The date is taken off.");

    private Task UsualAsync(ChangeEventArgs e) => RunAsync(
        () => Plans.SetUsualFinishAsync(GymId, TimeOnly.TryParse(e.Value?.ToString(), out var time) ? time : null),
        Guid.Empty,
        "Saved.");

    private async Task RunAsync(Func<Task> change, Guid at, string done)
    {
        (busy, error, said, errorFor) = (true, null, null, at);
        try
        {
            await change();
            said = done;
            await ReadAsync();
        }
        catch (Exception ex) when (ex is UserFacingException or UnauthorizedAccessException)
        {
            error = ex.Message;
        }
        finally
        {
            busy = false;
        }
    }
}
