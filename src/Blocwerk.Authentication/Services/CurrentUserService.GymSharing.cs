// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>The person's answer on being named in gyms.</summary>
public partial class CurrentUserService
{
    /// <inheritdoc />
    public async Task SetSharesInfoInGymsAsync(bool shares)
    {
        // A person's own consent, as for public walls: not from a shared wall tablet, and not with an API key's session.
        EnsureNotKiosk("Changing what gyms show of you");
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        dbUser.SharedInfoInGymsBefore |= shares || dbUser.SharesInfoInGyms;
        dbUser.SharesInfoInGyms = shares;
        dbUser.HiddenInGyms &= !shares;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }
}
