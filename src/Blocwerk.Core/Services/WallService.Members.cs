// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<List<WallMember>> GetMemberListAsync(Guid wallId)
    {
        var members = await GetMembersAsync(wallId);
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        if (db.HiddenLogins.Length == 0 || !await WallAdminGuard.IsWallAdminAsync(db, wallId, user.Id, CancellationToken.None))
        {
            return members;
        }

        var all = await db.WallMembers.AsNoTracking()
            .Include(m => m.User)
            .Where(m => m.WallId == wallId)
            .OrderBy(m => m.JoinedAt)
            .ToListAsync();
        foreach (var member in all)
        {
            member.IsHidden = db.IsListedAsHidden(member.User.LoginUsername);
        }

        return all;
    }
}
