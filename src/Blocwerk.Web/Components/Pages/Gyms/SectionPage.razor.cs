// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// One section of a gym: the boulders that stand there, the latest set first, or the ones that stood there before.
/// <see cref="ISectionBoulderService"/> decides who reads it. The page holds no person.
/// </summary>
public partial class SectionPage
{
    private SectionBoulderList? section;
    private SectionSpot? spot;
    private IReadOnlyList<SectionBoulderView> shown = [];
    private SectionTag? like;
    private string gymName = string.Empty;
    private GradeReader reads = new(Font: true);
    private bool loading = true;
    private bool placed;
    private GradeMarks marks = GradeMarks.None;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the section of the route.</summary>
    [Parameter]
    public Guid SectionId { get; set; }

    /// <summary>Gets or sets a value indicating whether the archived boulders are shown instead of those that stand there now.</summary>
    [SupplyParameterFromQuery]
    public bool Archive { get; set; }

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private IGradeDisputeReader Disputes { get; set; } = null!;

    [Inject]
    private IJSRuntime JS { get; set; } = null!;

    [Inject]
    private ILogger<SectionPage> Logger { get; set; } = null!;

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private Blocwerk.Web.State.SessionState SessionState { get; set; } = null!;

    [Inject]
    private Blocwerk.Web.State.PastGymDay PastDay { get; set; } = null!;

    // The past session open for logging in this gym, whose day the list shows; null for the section as it is now.
    private Blocwerk.Core.Entities.ClimbingSession? past;

    /// <summary>The address of a section.</summary>
    internal static string Href(Guid gymId, Guid sectionId) => $"/gyms/{gymId}/sections/{sectionId}";

    /// <summary>How many boulders, in words.</summary>
    internal static string Count(int boulders) => boulders switch { 0 => "No boulders", 1 => "1 boulder", _ => $"{boulders} boulders" };

    /// <summary>What came of bringing several back at once, in words.</summary>
    internal static string Said(SectionBringBack result) =>
        $"{Count(result.BroughtBack)} brought back." + (result.Left > 0 ? $" {result.Left} did not fit: a section can have {SectionBoulderService.MaxStanding} boulders." : null);

    /// <summary>A day of a set, with its year only when that is another one.</summary>
    internal static string Day(DateOnly day) =>
        day.ToString(day.Year == DateTime.UtcNow.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        (section, spot, shown, like, marks, loading) = (null, null, [], null, GradeMarks.None, true);
        await ReadAsync();
        (loading, placed) = (false, false);
    }

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (loading || placed || section is null)
        {
            return;
        }

        placed = true;
        try
        {
            await JS.InvokeVoidAsync("bwScrollKeeper.back");
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            Logger.LogDebug(ex, "The place on a section's page was not put back");
        }
    }

    private void Show((IReadOnlyList<SectionBoulderView> Boulders, SectionTag? Like) left) => (shown, like) = left;

    private async Task ReadAsync()
    {
        try
        {
            var found = await ReadListAsync();
            if (found?.GymId != GymId)
            {
                section = null;
            }
            else
            {
                gymName = (await Gyms.GetAsync(GymId))?.Name ?? "Gym";
                reads = GradeReader.For(await CurrentUser.GetCurrentUserAsync());

                // Before the page shows, never after it: a picture that comes later would push the list down.
                spot = SectionMap.Wants(Archive, found) ? await SectionSpot.ReadAsync(Maps, GymId, SectionId, Logger) : null;
                (section, shown, like) = (found, found.Boulders, null);
                await ReadMarksAsync();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex.Message == GymService.NotFoundMessage)
        {
            // A suspended account, or a gym hidden between the reads: a missing section, as for anybody it is hidden from.
            section = null;
        }
    }

    // While a past session in this gym is open for logging: what hung here on its day, archived since or not.
    private async Task<SectionBoulderList?> ReadListAsync()
    {
        await SessionState.EnsureLoadedAsync();
        past = Archive ? null : SessionState.LoggingAt(null, GymId);
        if (past is not null && await PastDay.ReadAsync(past) is { } day)
        {
            return await PastSectionList.ReadAsync(Boulders, SectionId, day.Sections.SelectMany(s => s.Boulders).Select(b => b.Id).ToHashSet());
        }

        past = null;
        return await Boulders.ListAsync(SectionId, Archive);
    }

    // An extra on the rows: without it the section still stands.
    private async Task ReadMarksAsync()
    {
        try
        {
            marks = GradeMarks.Of(await Disputes.ForWallAsync(SectionId));
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read the disputed grades of section {SectionId}", SectionId);
        }
    }
}
