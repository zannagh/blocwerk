// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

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
            Assert.Empty(await who.Videos.GetVideosAsync(w.BoulderId));
            Assert.Equal((Guid.Empty, Guid.Empty), (comment.UserId, comment.User.Id));
            Assert.False(comment.User.HasAvatar);
            Assert.Equal(string.Empty, comment.User.Identifier);

            // As a word: a made-up name may be Sanna.
            Assert.DoesNotMatch(@"(?i)\b(Anna|Berg)\b", $"{comment.User.Name} {comment.Text}");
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
        Assert.Empty(await kit.Videos.GetVideosAsync(w.BoulderId));
        Assert.Null(await kit.Videos.GetThumbnailAsync(clips[clara.Id]));
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("shared before")]
    [InlineData("nothing")]
    public async Task WhoIsNotShownAtAll_IsNotCountedEither(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, reader) = (await PersonAsync(h, "Anna Berg"), await PersonAsync(h, "reader"));
        await WriteAsync(h, anna, w.BoulderId, "Nice one");
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == anna.Id).ExecuteUpdateAsync(s => s
            .SetProperty(u => u.SuspendedAt, state == "suspended" ? DateTimeOffset.UtcNow : null)
            .SetProperty(u => u.SharedInfoInGymsBefore, state == "shared before")
            .SetProperty(u => u.HiddenInGyms, state == "nothing"));

        var kit = new ClimberKit(h, reader);
        var (items, total) = await kit.Comments.GetCommentsAsync(w.BoulderId);

        Assert.Equal((0, 0), (items.Count, total));
        Assert.Equal(SectionNaming.LeftOut, await GymSharingConsent.NamingAsync(db, anna.Id));
        Assert.Empty(await kit.Videos.GetVideosAsync(w.BoulderId));
    }

    [Fact]
    public async Task OnAnotherBoulder_TheSamePeopleHaveOtherNames()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var second = await SectionKit.BoulderAsync(h, w);
        for (var i = 0; i < 8; i++)
        {
            var kit = new ClimberKit(h, await PersonAsync(h, $"person-{i}"));
            await kit.Comments.AddCommentAsync(w.BoulderId, "Nice one");
            await kit.Comments.AddCommentAsync(second, "Nice one");
        }

        var reader = new ClimberKit(h, await PersonAsync(h, "reader"));

        var here = await NamesAsync(w.BoulderId);
        Assert.Equal(8, here.Distinct().Count());
        Assert.Equal(here, await NamesAsync(w.BoulderId));
        Assert.NotEqual(here, await NamesAsync(second));

        async Task<List<string>> NamesAsync(Guid boulderId) =>
            (await reader.Comments.GetCommentsAsync(boulderId)).Items.Select(c => c.User.Name).ToList();
    }

    [Fact]
    public async Task WhoWroteElsewhereOrSet_GetsNoNameHere_ButIsTakenOutOfTheText()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (anna, berta, writer) = (await PersonAsync(h, "Annabel"), await PersonAsync(h, "Berthold"), await PersonAsync(h, "writer"));
        await new ClimberKit(h, anna).Comments.AddCommentAsync(await SectionKit.BoulderAsync(h, w), "Nice one");
        await using var db = h.CreateContext();
        db.BoulderSetters.Add(new BoulderSetter { BoulderId = w.BoulderId, UserId = berta.Id });
        await db.SaveChangesAsync();
        await new ClimberKit(h, writer).Comments.AddCommentAsync(w.BoulderId, "Annabel and Berthold flashed it");

        var reader = await PersonAsync(h, "reader");
        var text = Assert.Single((await new ClimberKit(h, reader).Comments.GetCommentsAsync(w.BoulderId)).Items).Text;
        Assert.DoesNotContain("Annabel", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Berthold", text, StringComparison.OrdinalIgnoreCase);

        db.CurrentUserId = reader.Id;
        Assert.True(await GymClimberAccess.OpenForBoulderAsync(db, w.BoulderId, reader.Id, SectionAccess.Read));
        var cast = await new SectionNames().MeetAsync(db, w.BoulderId, reader.Id);
        Assert.Contains(writer.Id, cast.Authors);
        Assert.DoesNotContain(anna.Id, cast.Authors);
    }

    [Fact]
    public void EveryReaderOfASection_IsKnown()
    {
        // A new one here needs its answer to whose name it hands out.
        string[] known =
        [
            "src/Blocwerk.Core/Feed/FeedSectionReaders.cs", // the live feed: signals only, no names and no text
            "src/Blocwerk.Core/Grades/GradeDisputeReader.cs", // grades, no names
            "src/Blocwerk.Core/Grades/GradeVoteAccess.cs", // yes or no, for the votes and the discussion; the discussion names through SectionNames
            "src/Blocwerk.Core/Gyms/SectionBoulderService.cs", // who added one, only by name who shares
            "src/Blocwerk.Core/Services/AttemptService.cs", // the reader's own logs
            "src/Blocwerk.Core/Services/BetaVideoService.Public.cs", // the bytes of a clip the list shows
            "src/Blocwerk.Core/Services/BetaVideoService.cs", // SectionNames
            "src/Blocwerk.Core/Services/BoulderMemberGuard.cs", // yes or no, for the words of a refusal
            "src/Blocwerk.Core/Services/BoulderService.Proposals.cs", // the reader's own vote and a grade
            "src/Blocwerk.Core/Services/CommentService.cs", // SectionNames
            "src/Blocwerk.Core/Services/ContentReportTargets.Sections.cs", // for the app admins' queue; the gym's gets no names
        ];
        var root = FeedBulkSiteScanner.RepoRoot();

        var found = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains("/obj/", StringComparison.Ordinal) && !f.EndsWith("/GymClimberAccess.cs", StringComparison.Ordinal)
                && File.ReadAllText(f).Contains("SectionAccess.Read", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f)).Order(StringComparer.Ordinal);

        Assert.Equal(known, found);
    }

    internal static async Task<User> PersonAsync(WallTestHarness h, string name, bool shares = false)
    {
        var person = await GymKit.AccountAsync(h, name);
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == person.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SharesInfoInGyms, shares));
        return person;
    }

    private static (Guid Id, string Name) Uploader(BetaVideoInfo clip) => (clip.UploadedByUserId, clip.UploaderName);

    private static async Task<ClimberKit> WriteAsync(WallTestHarness h, User who, Guid boulderId, string text)
    {
        var kit = new ClimberKit(h, who);
        await kit.Comments.AddCommentAsync(boulderId, text);
        await kit.AddVideoAsync(boulderId);
        await ClimberKit.ConvertedAsync(h);
        return kit;
    }
}
