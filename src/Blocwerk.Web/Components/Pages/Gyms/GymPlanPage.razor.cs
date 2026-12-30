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
    // Where the answer to a change is shown: at a section's row, at the top (empty), in the box for several, or where the
    // closed sections are, for one that left that list with its date.
    private static readonly Guid Bulk = new("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid Closed = new("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    private static readonly IReadOnlyList<string> Zones =
        [.. TimeZoneInfo.GetSystemTimeZones().Where(z => z.HasIanaId).Select(z => z.Id).Order(StringComparer.Ordinal)];

    private readonly HashSet<Guid> ticked = [];
    private GymSettingPlan? plan;
    private IReadOnlyList<SectionPlanView> closed = [];
    private string gymName = "Gym";
    private string zone = string.Empty;
    private bool zonePicked;
    private string? usualTyped;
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
            var found = await JS.InvokeAsync<string?>("bwTime.zone");

            // Looked at only now: the plan may have been read while the browser was asked.
            if (found is not null && plan?.TimeZoneId is null && zone.Length == 0 && Zones.Contains(found))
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
        plan = await Plans.ReadAsync(GymId, suggest: true);
        closed = plan?.Runs == true ? await Plans.ReadClosedAsync(GymId) : [];
        gymName = plan is null ? gymName : (await Gyms.GetAsync(GymId))?.Name ?? gymName;
        if (!zonePicked && plan?.TimeZoneId is { } saved)
        {
            zone = saved;
        }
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
            async () =>
            {
                dropped = await Plans.SetAsync(GymId, ids, day, finishBy, await ZoneToSendAsync());
                zonePicked = false;
            },
            at,
            $"{(ids.Count == 1 ? "1 section" : $"{ids.Count} sections")} set to {SettingPlanWords.Day(day)}.");
        if (error is null && dropped.Count > 0)
        {
            // A closed section is not in the plan, so it has no name to give.
            var names = string.Join(", ", plan!.Sections.Where(s => dropped.Contains(s.SectionId)).Select(s => s.Name));
            said += $" With this time zone a date would be past, so it was taken off: {(names.Length > 0 ? names : "a closed section")}. Pick a new day there.";
        }
    }

    // The zone goes along only when somebody chose one here, or the gym has none yet: an older page never puts one back.
    private async Task<string?> ZoneToSendAsync() =>
        zone.Length == 0 || (!zonePicked && (await Plans.ReadAsync(GymId))?.TimeZoneId is not null) ? null : zone;

    private async Task SetTickedAsync()
    {
        await SetAsync([.. ticked], bulkDay!.Value, null, Bulk);
        if (error is null)
        {
            ticked.Clear();
        }
    }

    private Task ClearAsync(Guid id) => RunAsync(
        () => Plans.ClearAsync(GymId, [id]),
        closed.Any(s => s.SectionId == id) ? Closed : id,
        "The date is taken off.");

    // Saved on leaving the field: a time input reports a change for every part that is typed.
    private async Task UsualAsync()
    {
        if (usualTyped is not { } typed)
        {
            return;
        }

        usualTyped = null;
        await RunAsync(
            () => Plans.SetUsualFinishAsync(GymId, TimeOnly.TryParse(typed, out var time) ? time : null),
            Guid.Empty,
            "Saved.");
    }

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
