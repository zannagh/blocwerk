// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// A source wall with everything a demo copy must sort out: a live panel and holds plus an older hold, a hold link,
/// a published boulder with a variant, a draft and an archived boulder, two named climbers with ticks (Anna's five on five
/// days, enough to come over under a pseudonym), ratings and a comment, a hidden account's tick, a wall key, an invite and a share token.
/// </summary>
internal sealed record DemoSourceScenario(
    User Anna, User Ben, User Hidden, Guid Published, Guid Variant, Guid Draft, Guid Archived, Guid LiveHold, Guid OldHold)
{
    private static readonly DateTimeOffset Noon = new(DateTime.UtcNow.Date.AddHours(12), TimeSpan.Zero);

    public static async Task<DemoSourceScenario> SeedAsync(WallTestHarness h)
    {
        var holds = await h.SeedWallAsync(holdCount: 3, generation: 1);
        var anna = await h.AddMemberAsync("anna__sub-anna", WallRole.Member);
        var ben = await h.AddMemberAsync("ben__sub-ben", WallRole.Member);
        var hidden = await h.AddMemberAsync("review__sub-review", WallRole.Member);
        h.DbContextFactory.HiddenAccountIds = [hidden.Id];
        ((TestRootDbContextFactory)h.RootContextFactory).HiddenAccountIds = [hidden.Id];
        await h.WallService.GetOrCreateJoinTokenAsync(h.WallId);
        await h.ApiKeyService.CreateWallKeyAsync(h.WallId, h.Owner.Id, "script", expiresAt: null, allowWrite: false);

        await using var db = h.CreateContext();
        await RenameAsync(db, anna, "Anna Real");
        await RenameAsync(db, ben, "Ben Real");
        var panel = new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Photo = CaptureScenario.TinyJpeg(), PhotoContentType = "image/jpeg", Generation = 1 };
        var onPanel = new Hold { WallId = h.WallId, WallPanelId = panel.Id, X = 0.5, Y = 0.5, Generation = 1, PullDx = 0.1, PullDy = 0.2,
            TurnDeg = 40, TurnFrameId = Guid.NewGuid(), ForHand = HoldForHand.Right, UseWallArrow = true };
        var old = new Hold { WallId = h.WallId, X = 0.9, Y = 0.9, Generation = 0 };
        db.AddRange(panel, onPanel, old);
        db.HoldLinks.Add(new HoldLink { WallId = h.WallId, HoldAId = holds[0].Id, HoldBId = onPanel.Id, CreatedByUserId = ben.Id });
        db.Walls.Find(h.WallId)!.ShareToken = "source-share";

        var published = Boulder(h, ben, "Crimp line", [holds[0].Id, onPanel.Id]);
        var variant = Boulder(h, anna, "Crimp line, sit", [holds[0].Id]);
        variant.ParentBoulderId = published.Id;
        var draft = Boulder(h, anna, "Draft", [holds[1].Id]);
        draft.IsDraft = true;
        var archived = Boulder(h, ben, "Gone", [holds[2].Id]);
        archived.IsArchived = true;
        db.Boulders.AddRange(published, variant, draft, archived);
        db.BoulderSetters.Add(new BoulderSetter { BoulderId = published.Id, UserId = anna.Id });

        db.Attempts.AddRange(
            new Attempt { BoulderId = published.Id, UserId = anna.Id, Type = AttemptType.Send, Notes = "with Ben's beta" },
            new Attempt { BoulderId = published.Id, UserId = anna.Id, Type = AttemptType.Attempt, Timestamp = DaysAgo(1) },
            new Attempt { BoulderId = published.Id, UserId = anna.Id, Type = AttemptType.Attempt, Timestamp = DaysAgo(2) },
            new Attempt { BoulderId = published.Id, UserId = anna.Id, Type = AttemptType.Attempt, Timestamp = DaysAgo(3) },
            new Attempt { BoulderId = published.Id, UserId = anna.Id, Type = AttemptType.Attempt, Timestamp = DaysAgo(4) },
            new Attempt { BoulderId = published.Id, UserId = hidden.Id, Type = AttemptType.Send },
            new Attempt { BoulderId = draft.Id, UserId = ben.Id, Type = AttemptType.Flash });
        db.BoulderRatings.AddRange(
            new BoulderRating { BoulderId = published.Id, UserId = anna.Id, Stars = 4 },
            new BoulderRating { BoulderId = published.Id, UserId = hidden.Id, Stars = 1 });
        db.BoulderComments.Add(new BoulderComment { BoulderId = published.Id, UserId = anna.Id, Text = "Ben, great one" });
        await db.SaveChangesAsync();
        return new DemoSourceScenario(anna, ben, hidden, published.Id, variant.Id, draft.Id, archived.Id, onPanel.Id, old.Id);
    }

    public static Task<DemoCopyResult> CopyAsync(WallTestHarness h, Guid? sourceId = null) =>
        Copier(h).CreateAsync(sourceId ?? h.WallId, live: true, CancellationToken.None);

    /// <summary>
    /// A refresh as after a look-over that kept every photo: the copy tests are about what comes over, not about the
    /// default for a photo nobody looked over (left out; <see cref="DemoLookOverPhotoTests"/> covers that through the
    /// admin service). The keep choices are stored inside the refresh, under its lock, so refreshes at once never race.
    /// </summary>
    public static Task<DemoCopyResult> RefreshAsync(WallTestHarness h, Guid demoWallId) =>
        Copier(h).RefreshAsync(demoWallId, KeepEveryPhotoAsync, CancellationToken.None);

    /// <summary>Noon UTC <paramref name="days"/> days before the run's day, so ticks on one day never straddle midnight.</summary>
    public static DateTimeOffset DaysAgo(int days) => Noon.AddDays(-days);

    private static async Task KeepEveryPhotoAsync(Data.BlocwerkDbContext db, Wall demo, Wall source, CancellationToken ct)
    {
        foreach (var photo in (await DemoLookOverList.BuildAsync(db, source, demo.Id, ct)).Where(i => i.New))
        {
            db.DemoLookOverChoices.Add(new DemoLookOverChoice
            {
                DemoWallId = demo.Id,
                Kind = photo.Kind,
                Original = photo.Original,
                Photo = DemoPhotoChoice.Keep,
            });
        }
    }

    private static DemoWallCopy Copier(WallTestHarness h) => new(h.RootContextFactory, h.BetaStorage, NullLogger<DemoWallCopy>.Instance);

    private static Boulder Boulder(WallTestHarness h, User by, string name, Guid[] holds)
    {
        var boulder = new Boulder { WallId = h.WallId, Name = name, Grade = "6B", CreatedByUserId = by.Id, Generation = 1, PublishedAt = DateTimeOffset.UtcNow };
        foreach (var hold in holds)
        {
            boulder.BoulderHolds.Add(new BoulderHold { BoulderId = boulder.Id, HoldId = hold });
        }

        return boulder;
    }

    private static async Task RenameAsync(Data.BlocwerkDbContext db, User user, string name)
    {
        var row = await db.Users.FindAsync(user.Id);
        row!.DisplayName = name;
        user.DisplayName = name;
    }
}
