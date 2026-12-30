// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>
/// All sections of a gym in one place, for its admins and moderators: add, rename, reset, close and open again. Anybody else
/// reads a missing gym. The services check who asks once more.
/// </summary>
public partial class GymManageSections
{
    private GymView? gym;
    private IReadOnlyList<GymSectionView> sections = [];
    private Dictionary<Guid, DateOnly?> lastSet = [];
    private GymSectionView? added;
    private SectionBoulderList? opened;
    private Guid? shown;
    private bool loading = true;

    // What was changed is saved, but the page could not be read again.
    private bool behind;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    [Inject]
    private IGymService Gyms { get; set; } = null!;

    [Inject]
    private IGymSectionService Sections { get; set; } = null!;

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private ILogger<GymManageSections> Logger { get; set; } = null!;

    /// <summary>The address of the page.</summary>
    /// <param name="gymId">The gym.</param>
    /// <returns>The path.</returns>
    internal static string Href(Guid gymId) => $"/gyms/{gymId}/manage-sections";

    /// <summary>Unfolds what can be done to a section, or folds it again.</summary>
    /// <param name="id">The section.</param>
    /// <returns>A task that completes when it is read.</returns>
    internal async Task ToggleAsync(Guid id)
    {
        (shown, opened) = (shown == id ? null : id, null);
        await ReadOpenedAsync();
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        (shown, opened, added, loading) = (null, null, null, true);
        await ReadAsync();
        loading = false;
    }

    private async Task AddedAsync(GymSectionView section)
    {
        added = section;
        await ReadAsync();
    }

    // Only who holds a role reads this page; a role lost while it is open leaves a missing gym. After a change a read that
    // fails says so itself: the change is saved, and its buttons must not say otherwise.
    private async Task ReadAsync()
    {
        behind = false;
        try
        {
            var read = await Gyms.GetAsync(GymId);
            gym = read?.MyRole is null ? null : read;
            if (gym is { IsHidden: false })
            {
                sections = await Sections.ListAsync(GymId);
                lastSet = (await Boulders.SectionsAsync(GymId)).ToDictionary(s => s.Id, s => s.LastSet);
                await ReadOpenedAsync();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or KioskRestrictedException || ex.Message == GymService.NotFoundMessage)
        {
            (gym, sections) = (null, []);
        }
        catch (Exception ex) when (!loading)
        {
            Logger.LogWarning(ex, "The sections of gym {GymId} could not be read again", GymId);
            behind = true;
        }
    }

    private async Task ReadOpenedAsync()
    {
        var asked = shown;
        var read = asked is { } id ? await Boulders.ListAsync(id) : null;
        if (asked == shown)
        {
            opened = read;
        }
    }

    private string AgeOf(Guid section) =>
        GymMapWords.Age(GymMapWords.Days(lastSet.GetValueOrDefault(section), DateOnly.FromDateTime(DateTime.UtcNow)));
}
