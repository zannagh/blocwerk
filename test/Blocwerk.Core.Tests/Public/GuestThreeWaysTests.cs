// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Web.Endpoints;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// A stranger can read the comments of a public boulder in three ways: on the static page, through the app's visitor
/// route and on the interactive guest page. Laid side by side they must not tell who a made-up name is.
/// </summary>
public sealed class GuestThreeWaysTests
{
    private const string Real = "Theodora Lindqvist";

    [Fact]
    public async Task OneComment_ReadAllThreeWays_HasTheRealNameInNone_AndTheMadeUpNameBesideItInNone()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Sharing, "Well done Theodora Lindqvist, Theodora or tlq77, call 0170 123 45 67");
        await w.CommentAsync(w.Hidden, "thanks from Theodora");

        var page = (await StaticAsync(w))!;
        var route = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var guest = await GuestKit.BoulderAsync(w);

        const string Clean = "Well done someone, someone or someone, call [removed]";
        Assert.Equal(Clean, page.Comments[0].Text);
        Assert.Equal(Clean, JsonDocument.Parse(route).RootElement[0].GetProperty("text").GetString());
        Assert.Equal(Clean, guest.Comments[0].Text);
        foreach (var sent in new[] { JsonSerializer.Serialize(page), route, JsonSerializer.Serialize(guest) })
        {
            foreach (var trace in new[] { "Theodora", "Lindqvist", "tlq77", "0170 123", w.Hidden.Id.ToString() })
            {
                Assert.DoesNotContain(trace, sent, StringComparison.OrdinalIgnoreCase);
            }
        }

        var madeUp = guest.Comments[1].Author;
        Assert.True(madeUp.MadeUp);
        Assert.DoesNotContain(madeUp.Name, guest.Comments[0].Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The tablet and a visitor link show the comment as written, so the made-up name in the place of a handle would tell
    /// whose it is.
    /// </summary>
    [Fact]
    public async Task AHandle_ReadAllThreeWays_IsSomeoneInEach()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Sharing, "ask @tlq77");
        await w.CommentAsync(w.Hidden, "yes");

        var page = (await StaticAsync(w))!;
        var route = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var guest = await GuestKit.BoulderAsync(w);

        Assert.Equal("ask someone", page.Comments[0].Text);
        Assert.Equal("ask someone", JsonDocument.Parse(route).RootElement[0].GetProperty("text").GetString());
        Assert.Equal("ask someone", guest.Comments[0].Text);
        Assert.True(guest.Comments[1].Author.MadeUp);
    }

    /// <summary>A picture beside a grey block would lead from the static page to the text and the made-up name.</summary>
    [Fact]
    public async Task WhoeverDoesNotShare_HasNoPictureInAnyOfTheThree()
    {
        using var w = await WorldAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.Users.ExecuteUpdateAsync(s => s.SetProperty(u => u.AvatarImage, new byte[] { 1, 2, 3 }).SetProperty(u => u.AvatarContentType, "image/png"));
        }

        await w.CommentAsync(w.Hidden, "words");
        await w.CommentAsync(w.Sharing, "words");

        var page = (await StaticAsync(w))!;
        var route = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var guest = JsonSerializer.Serialize(await GuestKit.BoulderAsync(w));

        Assert.Null(page.Comments[0].Author.AvatarHandle);
        Assert.NotNull(page.Comments[1].Author.AvatarHandle);
        Assert.False(JsonDocument.Parse(route).RootElement[0].GetProperty("author").TryGetProperty("avatarHandle", out var handle) && handle.ValueKind != JsonValueKind.Null);
        Assert.DoesNotContain("AvatarHandle\":\"", guest, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What the sharing switch, the notice and the privacy page tell whoever shares: also old comments, and those written
    /// before the wall was public. Here and in the activity of the wall and the boulder.
    /// </summary>
    [Fact]
    public async Task ACommentOfWhoeverShares_WrittenBeforeTheWallWasPublic_IsReadInAllThree()
    {
        using var w = await WorldAsync();
        await NoticeKit.CommentedAsync(w, w.Sharing, "long ago", DateTimeOffset.UtcNow.AddYears(-1));
        await NoticeKit.CommentedAsync(w, w.Hidden, "long ago too", DateTimeOffset.UtcNow.AddYears(-1).AddMinutes(9));
        await NoticeKit.MadePublicAsync(w, DateTimeOffset.UtcNow.AddHours(-1));

        var page = (await StaticAsync(w))!;
        var route = JsonDocument.Parse((await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!).RootElement;
        var guest = await GuestKit.BoulderAsync(w);

        Assert.Equal(["long ago", null], page.Comments.Select(c => c.Text));
        Assert.Equal("long ago", route[0].GetProperty("text").GetString());
        Assert.Equal("long ago", Assert.Single(guest.Comments).Text);
        Assert.Equal(ActivityType.CommentAdded, Assert.Single(guest.Activity).Type);
        Assert.Equal(ActivityType.CommentAdded, Assert.Single((await GuestKit.PeopleAsync(w)).Activity).Type);
    }

    private static Task<PublicBoulderView?> StaticAsync(VisitorContentWorld w) =>
        new PublicWallPages(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On), w.Harness.RootContextFactory, w.Visits)
            .BoulderAsync(w.Harness.WallId, w.BoulderId, viewerId: null);

    private static async Task<VisitorContentWorld> WorldAsync()
    {
        var w = await VisitorContentWorld.CreateAsync();
        await GuestKit.ShowCommentsFromAsync(w, DateTimeOffset.UtcNow.AddDays(-3));
        await using var db = w.Harness.CreateContext();
        await db.Users.Where(u => u.Id == w.Hidden.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.DisplayName, Real).SetProperty(u => u.LoginUsername, "tlq77"));
        return w;
    }
}
