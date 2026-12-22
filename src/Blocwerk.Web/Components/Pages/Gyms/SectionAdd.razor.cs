// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Adds a section to a gym and leads to it. Shown to the gym's admins and moderators; the service checks who asks.</summary>
public partial class SectionAdd
{
    private IReadOnlyList<GymSectionView> closed = [];
    private bool open;
    private bool busy;

    // In the finished HTML a tap would reach nobody: off until the page is live.
    private bool Off => busy || !RendererInfo.IsInteractive;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets a value indicating whether the gym has no open section yet.</summary>
    [Parameter]
    public bool First { get; set; }

    /// <summary>Gets or sets the name as typed.</summary>
    internal string Name { get; set; } = string.Empty;

    /// <summary>Gets what went wrong.</summary>
    internal string? Error { get; private set; }

    [Inject]
    private IGymSectionService Sections { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<SectionAdd> Logger { get; set; } = null!;

    /// <summary>Adds the section and opens its page, where the boulders come next.</summary>
    /// <returns>A task that completes when it is saved or refused.</returns>
    internal async Task AddAsync()
    {
        if (busy)
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            var added = await Sections.AddAsync(GymId, Name);
            Navigation.NavigateTo(SectionPage.Href(GymId, added.Id));
        }
        catch (Exception ex)
        {
            Error = ActionErrorText.Describe(ex, Logger, "The section was not added", wallId: null);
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
            closed = (await Sections.ListAsync(GymId)).Where(s => s.IsArchived).ToList();
        }
        catch (UnauthorizedAccessException)
        {
            // The role is gone since the page was read: nothing to show, and adding is refused.
            closed = [];
        }
    }

    private void Close() => (open, Name, Error) = (false, string.Empty, null);
}
