// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Changes one boulder of a section. Who may not change it finds none here.</summary>
public partial class SectionBoulderEdit
{
    private SectionBoulderDetail? detail;
    private SectionBoulderForm? form;
    private SectionSpot? spot;
    private IReadOnlyList<SectionBoulderView> others = [];
    private GradeReader reads = new(Font: true);
    private bool loading = true;
    private bool busy;

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    /// <summary>Gets or sets the gym of the route.</summary>
    [Parameter]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets the boulder of the route.</summary>
    [Parameter]
    public Guid BoulderId { get; set; }

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private ISectionBoulderService Boulders { get; set; } = null!;

    [Inject]
    private IGymMapService Maps { get; set; } = null!;

    [Inject]
    private ICurrentUserService CurrentUser { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<SectionBoulderEdit> Logger { get; set; } = null!;

    /// <summary>The address of the page.</summary>
    internal static string Href(Guid gymId, Guid boulderId) => $"{SectionBoulderPage.Href(gymId, boulderId)}/edit";

    /// <summary>Saves the boulder and goes back to it.</summary>
    /// <returns>A task that completes when it is saved or refused.</returns>
    internal async Task SaveAsync()
    {
        if (busy || form is null)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            if (!form.IsComplete)
            {
                Error = SectionBoulderService.ColorMessage;
                return;
            }

            await Boulders.EditAsync(BoulderId, form.Input());
            Navigation.NavigateTo(SectionBoulderPage.Href(GymId, BoulderId));
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, "The boulder was not saved", wallId: null, ActionErrorText.TryAgain);
            if (ex.Message == GymGradeLevelService.ChangedMessage)
            {
                detail = await Boulders.GetAsync(BoulderId) ?? detail;
            }
        }
        finally
        {
            busy = false;
        }
    }

    /// <inheritdoc/>
    protected override async Task OnParametersSetAsync()
    {
        try
        {
            var found = await Boulders.GetAsync(BoulderId);
            detail = found is { MayEdit: true } && found.GymId == GymId ? found : null;
            spot = detail is null ? null : await SectionSpot.ReadAsync(Maps, GymId, detail.SectionId, Logger);
            others = spot is null ? [] : await ReadOthersAsync(detail!.SectionId);
            reads = GradeReader.For(await CurrentUser.GetCurrentUserAsync());
        }
        catch (UnauthorizedAccessException)
        {
            detail = null;
        }

        loading = false;
    }

    // An extra on the map: without them the boulder is changed all the same.
    private async Task<IReadOnlyList<SectionBoulderView>> ReadOthersAsync(Guid sectionId)
    {
        try
        {
            var list = await Boulders.ListAsync(sectionId);
            return [.. (list?.Boulders ?? []).Where(b => b.Id != BoulderId && !b.IsTakenDown)];
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "The other boulders of section {SectionId} were not read", sectionId);
            return [];
        }
    }
}
