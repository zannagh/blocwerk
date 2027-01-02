// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The members as the page changes them: the list, blocking, roles, the invite link, and deleting the wall.
/// </summary>
public partial class WallDetail
{
    private async Task LoadMembersAsync()
    {
        _members = await WallService.GetMemberListAsync(WallId);
        await LoadBlockedIdsAsync();
    }

    // The people the viewer blocked, to mark them in the members list; a kiosk tablet or guest has none.
    private async Task LoadBlockedIdsAsync()
    {
        try
        {
            _blockedIds = _isGuest || KioskContext.IsKiosk ? [] : [.. (await BlockService.ListAsync()).Select(b => b.UserId)];
        }
        catch (Exception ex) when (ex is InvalidOperationException or KioskRestrictedException or UnauthorizedAccessException)
        {
            Logger.LogDebug(ex, "Could not read whom the viewer of wall {WallId} blocked", WallId);
            _blockedIds = [];
        }
    }

    private async Task UnblockMemberAsync(Guid userId)
    {
        try
        {
            await BlockService.UnblockAsync(userId);
        }
        catch (Exception ex) when (ex is InvalidOperationException or KioskRestrictedException)
        {
            Serilog.Log.Warning(ex, "Unblocking {UserId} failed", userId);
        }

        await LoadBlockedIdsAsync();
    }

    private Task GoToMembers() => _carousel?.GoToPageAsync(1) ?? Task.CompletedTask;

    private async Task OnMemberRoleChanged(WallMember member, ChangeEventArgs e)
    {
        if (!Enum.TryParse<WallRole>(e.Value?.ToString(), out var newRole) || newRole == member.Role)
        {
            return;
        }

        try
        {
            await WallService.SetMemberRoleAsync(WallId, member.UserId, newRole);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            // They left or were removed at the same moment: the row this change was for is gone.
            await ShowToast($"{member.User.Name} is no longer a member of this wall");
            await LoadMembersAsync();
            return;
        }

        member.Role = newRole;
        await ShowToast($"{member.User.Name} is now {newRole}");
    }

    private async Task GenerateShareLink()
    {
        var token = await WallService.RotateJoinTokenAsync(WallId);
        _shareLink = $"{Navigation.BaseUri}join/{token}";
    }

    private async Task InviteAsync()
    {
        var token = await WallService.GetOrCreateJoinTokenAsync(WallId);
        _shareLink = $"{Navigation.BaseUri}join/{token}";
        _showInviteLink = true;

        // Reveal the link regardless of clipboard success: Safari can block writeText outside a
        // trusted gesture, and the read-only input above is the manual-copy fallback.
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", _shareLink);
            _inviteCopyLabel = "Copied to clipboard";
        }
        catch (Exception)
        {
            _inviteCopyLabel = "Copy failed - select the link above and copy it manually";
        }
    }

    private async Task DeleteWall()
    {
        await WallService.DeleteWallAsync(WallId);
        ForgetPage();
        Navigation.NavigateTo("/walls");
    }
}
