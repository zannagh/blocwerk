// <copyright file="Profile.razor.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages;

/// <summary>
/// The profile page: a persistent identity column beside one screen — App, Account and, while a connection
/// from the former import is still stored, TopLogger — for your own profile (your progression is on the
/// Activity tab), and a reduced identity-and-progression view for anybody else's. The open screen is carried in
/// the URL so it can be linked and survives a reload.
/// </summary>
public partial class Profile
{
    [Parameter]
    public Guid? UserId { get; set; }

    [SupplyParameterFromQuery(Name = "link")]
    public string? LinkResult { get; set; }

    /// <summary><c>password</c> right after a new password was stored, which loads the page again.</summary>
    [SupplyParameterFromQuery(Name = "saved")]
    public string? Saved { get; set; }

    /// <summary>The wall the person was opened from (the members list adds it): where a report on them happened.</summary>
    [SupplyParameterFromQuery(Name = "wall")]
    public Guid? WallQuery { get; set; }

    /// <summary>
    /// The screen to open, so a tab can be linked, bookmarked and survives a reload. Unknown or
    /// missing values fall back to <see cref="DefaultTab"/>.
    /// </summary>
    [SupplyParameterFromQuery(Name = "tab")]
    public string? TabQuery { get; set; }

    [Inject]
    private ICurrentUserService CurrentUserService { get; set; } = default!;

    [Inject]
    private IWallService WallService { get; set; } = default!;

    [Inject]
    private Blocwerk.Core.Configuration.BlocwerkSettings Settings { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private Blocwerk.Core.Abstractions.IKioskContext KioskContext { get; set; } = default!;

    private const ProfileTab DefaultTab = ProfileTab.App;

    [Inject]
    private StoredTopLoggerService TopLogger { get; set; } = default!;

    private StoredTopLoggerData _topLogger = new(false, 0);
    private IReadOnlyList<ProfileTab> _tabs = ProfileTabs.For(topLoggerStored: false);

    private ProfileTab _tab = DefaultTab;

    private IReadOnlyList<string> _linkedProviders = [];
    private IReadOnlyList<(string Key, string Label)> _allProviders = [];
    private string? _linkMessage;

    private User? _viewer;
    private User? _target;
    private bool _isSelf;
    private bool _available = true;
    private bool _loading = true;
    private Guid? _loadedFor;
    private IReadOnlyList<Wall> _myWalls = [];
    private string? _toast;

    protected override async Task OnParametersSetAsync()
    {
        // The same component instance is reused when navigating between profiles, so reload only when
        // the target actually changes.
        if (!_loading && _loadedFor == UserId)
        {
            // Same profile, changed query string: adopt the tab the URL asks for without reloading.
            ApplyTabFromQuery();
            return;
        }

        _loadedFor = UserId;
        await LoadAsync();
    }

    private static string TabLabel(ProfileTab tab) => tab switch
    {
        ProfileTab.Account => "Account",
        ProfileTab.TopLogger => "TopLogger",
        _ => "App",
    };

    /// <summary>
    /// Reads the open screen off the URL. An OAuth link round trip lands on <c>/profile?link=…</c> and
    /// the only thing worth looking at then is the linked-accounts list, so it still outranks any
    /// <c>?tab=</c>; anything unknown or missing falls back to the default screen, which is also what
    /// clears a tab when the same component instance is reused for a different profile.
    /// </summary>
    private void ApplyTabFromQuery()
    {
        _tab = LinkResultMessage(LinkResult) != null
            ? ProfileTab.Account
            : ProfileTabs.Parse(TabQuery, _tabs) ?? DefaultTab;
    }

    /// <summary>
    /// Switches screen and writes the choice to the URL so it can be linked and survives a reload.
    /// </summary>
    /// <remarks>
    /// <c>replace</c>, not a push: a tab is a view of one page rather than a separate document, and
    /// pushing would make Back walk through every tab somebody clicked instead of leaving the page.
    /// The interactive circuit handles this navigation in place — same route, same component — so no
    /// state is lost. The link result is dropped from the URL along the way: it has been read, and
    /// leaving it there would keep forcing the Account screen back over every other tab.
    /// </remarks>
    private void SelectTab(ProfileTab tab)
    {
        if (_tab == tab)
        {
            return;
        }

        _tab = tab;
        _linkMessage = null;

        var path = Navigation.ToAbsoluteUri(Navigation.Uri).GetLeftPart(UriPartial.Path);
        Navigation.NavigateTo($"{path}?tab={tab.ToString().ToLowerInvariant()}", replace: true);
    }

    private async Task LoadAsync()
    {
        _loading = true;
        _available = true;
        _target = null;
        _linkMessage = null;

        if (await TryResolveViewerAsync() is not { } viewer)
        {
            _loading = false;
            return;
        }

        _viewer = viewer;

        if (UserId == null || UserId == _viewer.Id)
        {
            _isSelf = true;
            _target = _viewer;
            // Not offered on a wall tablet, where the service refuses it.
            _topLogger = KioskContext.IsKiosk ? new(false, 0) : await TopLogger.GetAsync(_viewer.Id);
            _tabs = ProfileTabs.For(_topLogger.Any);
            _myWalls = await WallService.GetMyWallsAsync();
            _linkedProviders = await CurrentUserService.GetLinkedProvidersAsync();
            _allProviders = EnabledProviders();
            _linkMessage = LinkResultMessage(LinkResult);

            ApplyTabFromQuery();
        }
        else
        {
            _isSelf = false;
            var target = await CurrentUserService.GetUserByIdAsync(UserId.Value);
            if (target == null || !await WallService.UsersShareAWallAsync(_viewer.Id, UserId.Value))
            {
                _available = false;
            }
            else
            {
                _target = target;
            }
        }

        _loading = false;
    }

    // The screen stays while climbs are left that the person can still delete.
    private async Task OnTopLoggerRemovedAsync()
    {
        _topLogger = await TopLogger.GetAsync(_viewer!.Id);
        _tabs = ProfileTabs.For(_topLogger.Any);
        if (!_topLogger.Any)
        {
            SelectTab(DefaultTab);
        }

        await ShowToast(_topLogger.Any ? "TopLogger connection removed." : "TopLogger data removed.");
    }

    // Enabled providers, in a stable display order, for the linked-accounts list.
    private List<(string Key, string Label)> EnabledProviders()
    {
        var providers = new List<(string, string)>();
        if (Settings.GitHubOAuth.Enabled)
        {
            providers.Add(("github", "GitHub"));
        }

        if (Settings.GoogleOAuth.Enabled)
        {
            providers.Add(("google", "Google"));
        }

        if (Settings.MicrosoftOAuth.Enabled)
        {
            providers.Add(("microsoft", "Microsoft"));
        }

        return providers;
    }

    private static string? LinkResultMessage(string? result) => result switch
    {
        "linked" => "Account linked.",
        "merged" => "Accounts merged — the other account was absorbed into this one.",
        "already" => "That account is already linked to this profile.",
        "apple_elsewhere" => "That Apple ID already signs in to another Blocwerk account. Unlink it there first.",
        "apple_removed" => "Apple ID removed. Revoke the key of the device that linked it under API keys.",
        "apple_already" => "This account already has an Apple ID. Unlink it first to link another one.",
        "protected" => $"That login belongs to another Blocwerk account with a password, two-factor or a confirmed address, so it isn't joined into this one. If both are yours, sign in to the other one and link this account's login there. If that doesn't work, write to {Blocwerk.Core.Configuration.BlocwerkContact.Email}.",
        "error" => "Couldn't link that account. Please try again.",
        "unavailable" => "That provider isn't available.",
        "apikey" => Blocwerk.Core.Services.ApiKeySessionRestrictedException.UserMessage,
        _ => null,
    };

    private async Task ReloadSelfAsync()
    {
        if (await TryResolveViewerAsync() is not { } viewer)
        {
            return;
        }

        _viewer = viewer;
        _target = _viewer;
    }

    /// <summary>
    /// Resolves the viewer, or sends the browser to a clean sign-in prompt and returns null.
    /// </summary>
    /// <remarks>
    /// <c>[Authorize]</c> only proves the cookie is intact; it says nothing about the account behind
    /// it still existing. An account merged away (or deleted) on another device leaves this tab with
    /// a perfectly valid cookie that resolves to nobody — and an unguarded call there did not fail
    /// gracefully, it 500ed the page on every reload with no hint that signing in again would fix it.
    /// Same bounce MainLayout, Home, Join, WallDetail and BoulderDetail already make.
    /// </remarks>
    private async Task<User?> TryResolveViewerAsync()
    {
        try
        {
            return await CurrentUserService.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            Navigation.NavigateTo("/account/login", replace: true);
            return null;
        }
    }

    private async Task ShowToast(string message)
    {
        _toast = message;
        StateHasChanged();
        await Task.Delay(2500);
        _toast = null;
        StateHasChanged();
    }
}
