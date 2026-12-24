// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Authentication.Services;

/// <summary>The person's three answers to what others see of them: nothing, a made-up name, their name.</summary>
public partial class CurrentUserService
{
    /// <inheritdoc />
    public async Task SetShownOnPublicWallsAsync(ShownAs answer)
    {
        EnsureNotKiosk("Changing what public walls show of you");
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        if (answer == ShownAs.MadeUp && !OwnSharingAnswer.AllowsMadeUpOnPublicWalls(dbUser))
        {
            throw new MadeUpNameRefusedException();
        }

        // Back from "nothing": what they wrote in between was written for nobody. Null stays null, they were never told.
        if (answer == ShownAs.MadeUp && dbUser is { HiddenOnPublicWalls: true, PublicWallNoticeFirstSeenAt: not null })
        {
            dbUser.PublicWallNoticeFirstSeenAt = DateTimeOffset.UtcNow;
        }

        dbUser.SharedInfoBefore |= answer == ShownAs.Name || dbUser.SharesInfoOnPublicWalls;
        dbUser.SharesInfoOnPublicWalls = answer == ShownAs.Name;
        dbUser.HiddenOnPublicWalls = answer == ShownAs.Nothing;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }

    /// <inheritdoc />
    public async Task SetShownInGymsAsync(ShownAs answer)
    {
        EnsureNotKiosk("Changing what gyms show of you");
        var user = await GetCurrentUserAsync();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        var dbUser = await dbContext.Users.FirstAsync(u => u.Id == user.Id);
        if (answer == ShownAs.MadeUp && !OwnSharingAnswer.AllowsMadeUpInGyms(dbUser))
        {
            throw new MadeUpNameRefusedException();
        }

        dbUser.SharedInfoInGymsBefore |= answer == ShownAs.Name || dbUser.SharesInfoInGyms;
        dbUser.SharesInfoInGyms = answer == ShownAs.Name;
        dbUser.HiddenInGyms = answer == ShownAs.Nothing;
        await dbContext.SaveChangesAsync();

        InvalidateCache();
    }
}
