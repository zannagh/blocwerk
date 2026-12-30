// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>Adds a section to a gym and leads to it, or tells the page it stands on. Shown to the gym's admins and moderators; the service checks who asks.</summary>
public partial class SectionAdd
{
    private bool open;
    private bool busy;

    /// <summary>Gets or sets the gym.</summary>
    [Parameter]
    [EditorRequired]
    public Guid GymId { get; set; }

    /// <summary>Gets or sets a value indicating whether the field stands there from the start, not behind a button.</summary>
    [Parameter]
    public bool Always { get; set; }

    /// <summary>Gets or sets what is told a section that was added; without it the section's page opens.</summary>
    [Parameter]
    public EventCallback<GymSectionView> OnAdded { get; set; }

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
        if (busy || string.IsNullOrWhiteSpace(Name))
        {
            return;
        }

        (busy, Error) = (true, null);
        try
        {
            var sent = Name;
            var added = await Sections.AddAsync(GymId, sent);
            if (OnAdded.HasDelegate)
            {
                // The next name may have been typed meanwhile: it stays.
                if (Name == sent)
                {
                    Close();
                }

                await OnAdded.InvokeAsync(added);
            }
            else
            {
                Navigation.NavigateTo(SectionPage.Href(GymId, added.Id));
            }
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

    private void Close() => (open, Name, Error) = (false, string.Empty, null);
}
