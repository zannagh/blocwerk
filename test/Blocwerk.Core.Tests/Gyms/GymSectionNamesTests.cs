// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Whose name strangers read in a gym's section: by name only who shares their info, for the gym's people too.</summary>
public sealed class GymSectionNamesTests
{
    [Fact]
    public async Task WhoDoesNotShare_HasOneMadeUpName_AndNoAccount_ForEverybodyElse()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reader) = (await PersonAsync(h, "Anna Berg"), await PersonAsync(h, "reader"));
        var hers = await WriteAsync(h, anna, w.BoulderId, "Anna was here");

        foreach (var who in new[] { new ClimberKit(h, reader), new ClimberKit(h, w.Moderator), new ClimberKit(h, w.Owner) })
        {
            var comment = Assert.Single((await who.Comments.GetCommentsAsync(w.BoulderId)).Items);
            var clip = Assert.Single(await who.Videos.GetVideosAsync(w.BoulderId));
            Assert.Equal((Guid.Empty, Guid.Empty, Guid.Empty), (comment.UserId, comment.User.Id, clip.UploadedByUserId));
            Assert.False(comment.User.HasAvatar);
            Assert.Equal(string.Empty, comment.User.Identifier);
            Assert.DoesNotContain("Anna", comment.User.Name + comment.Text, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(comment.User.Name, clip.UploaderName);
            Assert.Equal(comment.User.Name, Assert.Single((await who.Comments.GetCommentsAsync(w.BoulderId)).Items).User.Name);
        }

        var own = Assert.Single((await hers.Comments.GetCommentsAsync(w.BoulderId)).Items);
        Assert.Equal((anna.Id, "Anna Berg", "Anna was here"), (own.UserId, own.User.Name, own.Text));
        Assert.Equal((anna.Id, "Anna Berg"), Uploader(Assert.Single(await hers.Videos.GetVideosAsync(w.BoulderId))));
    }

    [Fact]
    public async Task WhoShares_IsReadByName_StillWithoutTheAccount()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (clara, reader) = (await PersonAsync(h, "Clara Stein", shares: true), await PersonAsync(h, "reader"));
        await WriteAsync(h, clara, w.BoulderId, "Nice one");

        var kit = new ClimberKit(h, reader);
        var comment = Assert.Single((await kit.Comments.GetCommentsAsync(w.BoulderId)).Items);

        Assert.Equal((Guid.Empty, "Clara Stein", "Nice one"), (comment.UserId, comment.User.Name, comment.Text));
        Assert.Equal((Guid.Empty, "Clara Stein"), Uploader(Assert.Single(await kit.Videos.GetVideosAsync(w.BoulderId))));
    }

    [Fact]
    public async Task ABlock_HidesWhoSharesOnly_AMadeUpNameThatGoesMissingWouldTellWhoseItIs()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, clara, reader) = (await PersonAsync(h, "Anna Berg"), await PersonAsync(h, "Clara Stein", shares: true), await PersonAsync(h, "reader"));
        await WriteAsync(h, anna, w.BoulderId, "Nice one");
        await WriteAsync(h, clara, w.BoulderId, "Hard");
        await using var db = h.CreateContext();
        var clips = await db.BetaVideos.ToDictionaryAsync(v => v.UploadedByUserId, v => v.Id);
        db.UserBlocks.AddRange(new UserBlock { BlockerId = reader.Id, BlockedId = anna.Id }, new UserBlock { BlockerId = reader.Id, BlockedId = clara.Id });
        await db.SaveChangesAsync();

        var kit = new ClimberKit(h, reader);
        var (items, total) = await kit.Comments.GetCommentsAsync(w.BoulderId);

        Assert.Equal(("Nice one", 1), (Assert.Single(items).Text, total));
        Assert.Equal(clips[anna.Id], Assert.Single(await kit.Videos.GetVideosAsync(w.BoulderId)).Id);
        Assert.NotNull(await kit.Videos.GetThumbnailAsync(clips[anna.Id]));
        Assert.Null(await kit.Videos.GetThumbnailAsync(clips[clara.Id]));
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("shared before")]
    public async Task WhoIsNotShownAtAll_IsNotCountedEither(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reader) = (await PersonAsync(h, "Anna Berg"), await PersonAsync(h, "reader"));
        await WriteAsync(h, anna, w.BoulderId, "Nice one");
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == anna.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.SuspendedAt, state == "suspended" ? DateTimeOffset.UtcNow : null)
            .SetProperty(u => u.SharedInfoBefore, state == "shared before"));

        var kit = new ClimberKit(h, reader);
        var (items, total) = await kit.Comments.GetCommentsAsync(w.BoulderId);

        Assert.Equal((0, 0), (items.Count, total));
        Assert.Empty(await kit.Videos.GetVideosAsync(w.BoulderId));
    }

    [Fact]
    public async Task OnAnotherBoulder_TheSamePeopleHaveOtherNames()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var people = new List<User>();
        for (var i = 0; i < 8; i++)
        {
            people.Add(await PersonAsync(h, $"person-{i}"));
            await new ClimberKit(h, people[i]).Comments.AddCommentAsync(w.BoulderId, "Nice one");
        }

        var reader = await PersonAsync(h, "reader");
        await using var db = h.CreateContext();
        db.CurrentUserId = reader.Id;
        Assert.True(await GymClimberAccess.OpenForBoulderAsync(db, w.BoulderId, reader.Id, SectionAccess.Read));
        var names = new SectionNames();

        var here = await NamesAsync(w.BoulderId);
        Assert.Equal(here, await NamesAsync(w.BoulderId));
        Assert.NotEqual(here, await NamesAsync(Guid.NewGuid()));

        async Task<List<string>> NamesAsync(Guid boulderId)
        {
            var cast = await names.MeetAsync(db, boulderId, reader.Id);
            return people.ConvertAll(p =>
            {
                var comment = new BoulderComment { UserId = p.Id, Text = "Nice one" };
                cast.Show(comment);
                return comment.User.Name;
            });
        }
    }

    [Theory]
    [InlineData(true, false, "Someone")]
    [InlineData(true, true, "Clara Stein")]
    [InlineData(false, false, "Clara Stein")]
    public async Task APush_NamesInASectionOnlyWhoShares_AndOnAWallEverybody(bool section, bool shares, string expected)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var clara = await PersonAsync(h, "Clara Stein", shares);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.CreatedByUserId, w.Owner.Id));
            await db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId && !section).ExecuteUpdateAsync(s => s.SetProperty(x => x.Kind, WallKind.Board));
            db.PushSubscriptions.Add(new PushSubscription { UserId = w.Owner.Id, Endpoint = "https://push.test/1", P256dh = "k", Auth = "a" });
            await db.SaveChangesAsync();
        }

        var queue = new PushSendQueue();
        var vapid = new VapidOptions { Subject = "mailto:a@b.c", PublicKey = "pub", PrivateKey = "priv" };
        var push = new PushNotificationService(h.RootContextFactory, queue, vapid, new ApnsSendQueue(), new ApnsOptions(), NullLogger<PushNotificationService>.Instance);
        await push.NotifyCommentAsync(w.BoulderId, clara.Id);
        await push.NotifyBetaAsync(w.BoulderId, clara.Id);

        var sent = await SentAsync(queue);
        Assert.Contains($"{expected} commented", sent[0], StringComparison.Ordinal);
        Assert.Contains($"{expected} added a beta video", sent[1], StringComparison.Ordinal);
    }

    [Fact]
    public void EveryReaderOfASection_IsKnown()
    {
        // A new one here needs its answer to whose name it hands out.
        string[] known =
        [
            "src/Blocwerk.Core/Grades/GradeVoteService.cs", // counts, no names
            "src/Blocwerk.Core/Services/AttemptService.cs", // the reader's own logs
            "src/Blocwerk.Core/Services/BetaVideoService.Public.cs", // the bytes of a clip the list shows
            "src/Blocwerk.Core/Services/BetaVideoService.cs", // SectionNames
            "src/Blocwerk.Core/Services/BoulderService.Proposals.cs", // the reader's own vote and a grade
            "src/Blocwerk.Core/Services/CommentService.cs", // SectionNames
        ];
        var root = FeedBulkSiteScanner.RepoRoot();

        var found = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains("/obj/", StringComparison.Ordinal) && !f.EndsWith("/GymClimberAccess.cs", StringComparison.Ordinal)
                && File.ReadAllText(f).Contains("SectionAccess.Read", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f)).Order(StringComparer.Ordinal);

        Assert.Equal(known, found);
    }

    private static async Task<List<string>> SentAsync(PushSendQueue queue)
    {
        var sent = new List<string>();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        try
        {
            await foreach (var job in queue.ReadAllAsync(stop.Token))
            {
                sent.Add(job.PayloadJson);
            }
        }
        catch (OperationCanceledException)
        {
            // Everything queued has been read.
        }

        return sent;
    }

    private static (Guid Id, string Name) Uploader(BetaVideoInfo clip) => (clip.UploadedByUserId, clip.UploaderName);

    private static async Task<User> PersonAsync(WallTestHarness h, string name, bool shares = false)
    {
        var person = await GymKit.AccountAsync(h, name);
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == person.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoOnPublicWalls, shares));
        return person;
    }

    private static async Task<ClimberKit> WriteAsync(WallTestHarness h, User who, Guid boulderId, string text)
    {
        var kit = new ClimberKit(h, who);
        await kit.Comments.AddCommentAsync(boulderId, text);
        await kit.AddVideoAsync(boulderId);
        return kit;
    }
}
