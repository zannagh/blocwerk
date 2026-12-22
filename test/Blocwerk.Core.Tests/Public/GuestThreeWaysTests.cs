// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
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
            foreach (var trace in new[] { "Theodora", "Lindqvist", "tlq77", "0170", w.Hidden.Id.ToString() })
            {
                Assert.DoesNotContain(trace, sent, StringComparison.OrdinalIgnoreCase);
            }
        }

        var madeUp = guest.Comments[1].Author;
        Assert.True(madeUp.MadeUp);
        Assert.DoesNotContain(madeUp.Name, guest.Comments[0].Text, StringComparison.Ordinal);
    }

    /// <summary>A handle becomes the made-up name on the guest page only: the other two have other names or none.</summary>
    [Fact]
    public async Task AHandle_ReadAllThreeWays_HasTheRealNameInNone()
    {
        using var w = await WorldAsync();
        await w.CommentAsync(w.Sharing, "ask @tlq77");
        await w.CommentAsync(w.Hidden, "yes");

        var page = (await StaticAsync(w))!;
        var route = (await w.GetAsync(VisitorContentEndpoints.CommentsAsync, w.NewVisit(), w.BoulderId))!;
        var guest = await GuestKit.BoulderAsync(w);

        Assert.Equal("ask someone", page.Comments[0].Text);
        Assert.Equal("ask someone", JsonDocument.Parse(route).RootElement[0].GetProperty("text").GetString());
        Assert.DoesNotContain("tlq77", guest.Comments[0].Text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(guest.Comments[1].Author.Name, guest.Comments[0].Text, StringComparison.Ordinal);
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
