// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Attention;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using NSubstitute;
using Xunit.Abstractions;
using static Blocwerk.Core.Tests.Attention.AttentionKit;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>Who sees which entry of "Needs your attention", and that an answered one goes away.</summary>
public sealed class AttentionServiceTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EachPerson_SeesOnlyWhatTheyCanAnswer()
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);

        Assert.Equal(
            [AttentionKind.Report, AttentionKind.AccessRequest, AttentionKind.WallUpdate],
            await KindsAsync(h, w.Owner));
        Assert.Equal([AttentionKind.DisputedGrade], await KindsAsync(h, w.Setter));
        Assert.Empty(await KindsAsync(h, w.Member));
        Assert.Equal(
            [
                AttentionKind.Report, AttentionKind.GymSuggestion, AttentionKind.WallRequest, AttentionKind.GymClaim,
                AttentionKind.HoldProduct, AttentionKind.TrainingPhotos, AttentionKind.NewGym,
            ],
            await KindsAsync(h, w.Admin));
    }

    [Fact]
    public async Task SignedOut_AndAKioskTablet_GetNothing()
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);
        var tablet = Substitute.For<IKioskContext>();
        tablet.IsKiosk.Returns(true);

        foreach (var service in new[] { As(h, null), As(h, w.Admin, tablet) })
        {
            Assert.Empty((await service.ListAsync()).Entries);
            Assert.Equal(0, await service.CountAsync());
        }
    }

    [Fact]
    public async Task ADisputedGrade_CarriesBothAnswers_AndLeavesWhenDecided()
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);
        var entry = Assert.Single((await As(h, w.Setter).ListAsync()).Entries);
        var question = entry.Grade!;
        Assert.Equal(("6A", "6B"), (question.SetGrade, question.MoveTo));

        await w.Grades.As(w.Setter).DecideAsync(entry.Id, new GradeDecision(question.MoveTo, question.Lap, question.Seen));

        Assert.Empty(await KindsAsync(h, w.Setter));
        await Assert.ThrowsAsync<UserFacingException>(
            () => w.Grades.As(w.Setter).DecideAsync(entry.Id, new GradeDecision(null, question.Lap, question.Seen)));
    }

    [Fact]
    public async Task AnAnsweredSuggestion_IsGoneForEveryAdministrator_AndASecondAnswerIsRefused()
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);
        var other = await GymKit.AccountAsync(h, "second-admin", appAdmin: true);
        var entry = (await As(h, w.Admin).ListAsync()).Entries.Single(e => e.Kind == AttentionKind.GymSuggestion);

        await GymKit.RequestsAs(h, w.Admin).DeclineAsync(entry.Id, "Not a gym.");

        Assert.DoesNotContain(AttentionKind.GymSuggestion, await KindsAsync(h, other));
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.RequestsAs(h, other).DeclineAsync(entry.Id, "Again."));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewGym_LeavesWhenOneAdministratorHasLooked_Once(bool hide)
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);
        var other = await GymKit.AccountAsync(h, "second-admin", appAdmin: true);
        var gyms = GymKit.ServiceAs(h, w.Admin);

        await (hide ? gyms.SetHiddenAsync(w.NewGymId, true) : gyms.MarkLookedAtAsync(w.NewGymId));

        Assert.DoesNotContain(AttentionKind.NewGym, await KindsAsync(h, other));
        await using var db = h.CreateContext();
        Assert.Equal(w.Admin.Id, (await db.Gyms.FindAsync(w.NewGymId))!.LookedAtById);
        await Assert.ThrowsAsync<UserFacingException>(() => GymKit.ServiceAs(h, other).MarkLookedAtAsync(w.NewGymId));
    }

    [Fact]
    public async Task OnlyAnAdministrator_MarksAGymLookedAt_AndOneAnAdministratorOpensWaitsForNobody()
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, w.Member).MarkLookedAtAsync(w.NewGymId));

        var opened = await GymKit.ServiceAs(h, w.Admin).CreateAsync(GymKit.Draft);

        Assert.DoesNotContain((await As(h, w.Admin).ListAsync()).Entries, e => e.Id == opened.Id);
    }

    [Fact]
    public async Task TheCount_AsksTheDatabaseOnlyAFewTimes()
    {
        using var h = new WallTestHarness();
        var w = await AttentionWorld.SeedAsync(h);
        var factory = (TestDbContextFactory)h.DbContextFactory;
        var sql = new SqlCapture();
        factory.Interceptors = [sql];

        foreach (var (who, person) in new[] { ("member", w.Member), ("wall admin", w.Owner), ("app admin", w.Admin), ("setter", w.Setter) })
        {
            sql.Clear();
            await As(h, person).CountAsync();
            output.WriteLine($"{who}: {sql.Commands.Count} queries");
            Assert.True(sql.Commands.Count <= 9, $"{who}: {sql.Commands.Count} queries");
        }
    }
}
