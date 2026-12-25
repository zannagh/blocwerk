// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Blocwerk.Web.Components.Layout;

/// <summary>
/// The Browse tab. HomeTab reads the live session again after every navigation, which raises <see cref="SessionState.Changed"/>:
/// that is when the last boulder is asked for, so a boulder that is gone or archived is not led to.
/// </summary>
public partial class BrowseTab : IDisposable
{
    private string href = SessionBrowse.Everywhere;

    // Counts the updates: an answer that comes after a newer one began is dropped.
    private int asked;

    [Inject]
    private SessionState SessionState { get; set; } = null!;

    [Inject]
    private SessionBrowse Browse { get; set; } = null!;

    [Inject]
    private IBoulderService Boulders { get; set; } = null!;

    [Inject]
    private ISectionBoulderService SectionBoulders { get; set; } = null!;

    [Inject]
    private NavigationManager Navigation { get; set; } = null!;

    [Inject]
    private ILogger<BrowseTab> Logger { get; set; } = null!;

    private string Path => new Uri(Navigation.Uri).AbsolutePath;

    /// <inheritdoc/>
    public void Dispose()
    {
        SessionState.Changed -= OnChanged;
        Navigation.LocationChanged -= OnLocationChanged;
    }

    /// <inheritdoc/>
    protected override async Task OnInitializedAsync()
    {
        Browse.Look(Path);
        Navigation.LocationChanged += OnLocationChanged;
        SessionState.Changed += OnChanged;
        await SessionState.EnsureLoadedAsync();
        await UpdateAsync();
    }

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => _ = InvokeAsync(() =>
    {
        Browse.Look(Path);
        if (SessionBrowse.IsBrowsing(Path))
        {
            Lead(SessionBrowse.BrowserOf(SessionState.Current));
        }
    });

    private void OnChanged() => _ = InvokeAsync(UpdateAsync);

    private async Task UpdateAsync()
    {
        var session = SessionState.Current;
        if (session is null || SessionBrowse.IsBrowsing(Path) || Browse.LastIn(session) is not { } boulder)
        {
            Lead(SessionBrowse.BrowserOf(session));
            return;
        }

        var target = SessionBrowse.BoulderHref(session, boulder);
        if (href != target)
        {
            // Until the server has answered, and when it does not: the place, which is always there.
            Lead(SessionBrowse.BrowserOf(session));
        }

        var ask = ++asked;
        var stands = await StandsAsync(session, boulder);
        if (ask == asked)
        {
            Lead(stands ? target : SessionBrowse.BrowserOf(session));
        }
    }

    private void Lead(string to)
    {
        asked++;
        if (href != to)
        {
            href = to;
            StateHasChanged();
        }
    }

    private async Task<bool> StandsAsync(ClimbingSession session, Guid boulderId)
    {
        try
        {
            return session.WallId is not null
                ? await Boulders.GetBoulderAsync(boulderId) is { IsArchived: false }
                : await SectionBoulders.GetAsync(boulderId) is { SectionIsArchived: false, Boulder: { IsArchived: false, IsTakenDown: false } };
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not read boulder {BoulderId} for the Browse tab", boulderId);
            return false;
        }
    }
}
