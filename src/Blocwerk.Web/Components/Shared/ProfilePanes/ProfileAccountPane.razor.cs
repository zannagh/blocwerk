// <copyright file="ProfileAccountPane.razor.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared.ProfilePanes;

/// <summary>
/// State behind the account pane: which logins are linked and which could be. Two-factor has its own card.
/// </summary>
public partial class ProfileAccountPane
{
    // The cards a link from another page may name.
    private static readonly string[] Anchors = [ProfileTwoFactorCard.Anchor, ProfileSignOutEverywhere.Anchor];

    /// <summary>The account being edited — always the signed-in viewer.</summary>
    [Parameter]
    [EditorRequired]
    public User Target { get; set; } = default!;

    /// <summary>Raised after a save so the page reloads the viewer and re-renders every pane.</summary>
    [Parameter]
    public EventCallback OnSelfChanged { get; set; }

    /// <summary>Provider keys already linked to this account.</summary>
    [Parameter]
    public IReadOnlyList<string> LinkedProviders { get; set; } = [];

    /// <summary>Every provider enabled on this installation, in display order.</summary>
    [Parameter]
    public IReadOnlyList<(string Key, string Label)> AllProviders { get; set; } = [];

    /// <summary>Result text for a just-completed link round trip, or null.</summary>
    [Parameter]
    public string? LinkMessage { get; set; }

    /// <summary>Whether the page was just loaded again after a new password was stored.</summary>
    [Parameter]
    public bool PasswordSaved { get; set; }

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    /// <inheritdoc />
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // The browser looks for a link's card before this pane is there, so the page scrolls to it itself.
        var anchor = new Uri(Navigation.Uri).Fragment.TrimStart('#');
        if (!firstRender || !Anchors.Contains(anchor))
        {
            return;
        }

        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "/js/reveal-section.js");
            await module.InvokeVoidAsync("reveal", anchor);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
        {
            Serilog.Log.Debug(ex, "Could not scroll to the account card {Anchor}", anchor);
        }
    }

    // Case-insensitive so a provider key ("github") still matches a stored identity regardless of casing.
    private bool IsProviderLinked(string providerKey) =>
        LinkedProviders.Any(p => string.Equals(p, providerKey, StringComparison.OrdinalIgnoreCase));
}
