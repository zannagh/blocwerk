// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What the tests of the notice about public walls share.</summary>
internal static class NoticeKit
{
    public static async Task<(DateTimeOffset? First, DateTimeOffset? Seen)> MomentsAsync(VisitorContentWorld w)
    {
        await using var db = w.Harness.CreateContext();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == w.Hidden.Id);
        return (user.PublicWallNoticeFirstSeenAt, user.PublicWallNoticeSeenAt);
    }

    public static Task ToldAsync(VisitorContentWorld w, User user, DateTimeOffset? at) => GuestKit.ToldAsync(w, user, at);

    // A comment with its entry in the activity.
    public static async Task CommentedAsync(VisitorContentWorld w, User by, string text, DateTimeOffset at)
    {
        await using var db = w.Harness.CreateContext();
        db.AddRange(
            Comment(w, by, text, at),
            new ActivityLogEntry { WallId = w.Harness.WallId, BoulderId = w.BoulderId, UserId = by.Id, Type = ActivityType.CommentAdded, Timestamp = at });
        await db.SaveChangesAsync();
    }

    public static BoulderComment Comment(VisitorContentWorld w, User by, string text, DateTimeOffset at) =>
        new() { BoulderId = w.BoulderId, UserId = by.Id, Text = text, CreatedAt = at };

    public static async Task MadePublicAsync(VisitorContentWorld w, DateTimeOffset at)
    {
        await using var db = w.Harness.CreateContext();
        db.Add(new ActivityLogEntry { WallId = w.Harness.WallId, UserId = w.Harness.Owner.Id, Type = ActivityType.WallMadePublic, Timestamp = at });
        await db.SaveChangesAsync();
    }

    // The unfiltered factory: the membership filter of the app's contexts is not what decides here.
    public static PublicWallNoticeService Service(VisitorContentWorld w, User user, PublicWallsSwitch? publicWalls = null, IKioskContext? kiosk = null, bool apiKeySession = false)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(user);
        var key = Substitute.For<IApiKeySessionContext>();
        key.IsApiKeySession.Returns(apiKeySession);
        return new PublicWallNoticeService(w.Harness.DbContextFactory, current, publicWalls ?? PublicWallsSwitch.On, kiosk ?? Substitute.For<IKioskContext>(), key);
    }
}
