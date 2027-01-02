// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Blocwerk.Core.Tests;

/// <summary>
/// <c>tools/staging/anonymise.sql</c> against the real schema: a seeded user, API key and push subscription come out
/// anonymised or cleared (password hashes included), what staging keeps survives (the OAuth identity and Apple link with
/// their subjects, so a sign-in still resolves), Wall Training content and Apple Health data are gone, and a second run
/// changes nothing.
/// </summary>
[Trait("Db", "Postgres")]
public class StagingAnonymiseTests
{
    [PostgresFact]
    public async Task Script_AnonymisesUsers_ClearsAccess_AndIsIdempotent()
    {
        using var database = PostgresTestDatabase.Create();
        var (userId, wallId) = await SeedAsync(database);

        await RunScriptAsync(database);
        await RunScriptAsync(database);

        await using var db = database.CreateContext();
        var user = await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == userId);
        Assert.Equal($"user-{userId}@staging.invalid", user.Email);
        Assert.Equal($"climber-{userId:N}", user.LoginUsername);
        Assert.Equal("staging__12345", user.Identifier);
        Assert.Null(user.PasswordHash);
        await AssertNewCredentialsClearedAsync(db);
        await AssertTrainingAndHealthClearedAsync(db, user);
        Assert.Null(user.TotpSecretProtected);
        Assert.False(user.TotpEnabled);
        Assert.Equal((null, null), (user.SecondFactorEvent, user.SecondFactorEventAt));
        var name = $"Climber {userId.ToString()[..8]}";
        Assert.Equal((name, name), (user.DisplayName, user.CustomDisplayName));
        Assert.Equal("Ghost", (await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Identifier == "local__gone")).DisplayName);
        Assert.Empty(await db.ApiKeys.ToListAsync());
        Assert.Empty(await db.HoldGripPaints.ToListAsync());
        Assert.Empty(await db.PushSubscriptions.ToListAsync());
        Assert.Empty(await db.ApnsDevices.ToListAsync());
        var identity = Assert.Single(await db.UserIdentities.ToListAsync());
        Assert.Equal(userId, identity.UserId);
        Assert.Equal("github", identity.Provider);
        Assert.Equal("12345", identity.ProviderUserId);
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == wallId);
        Assert.Null(wall.ShareToken);
        Assert.Null(wall.JoinToken);
        Assert.Contains(await db.Users.IgnoreQueryFilters().ToListAsync(), u => u.Identifier == "system:ghost");
    }

    [PostgresFact]
    public async Task Script_KeepsOnlyThePublishedMapOfAGym()
    {
        using var database = PostgresTestDatabase.Create();
        var (userId, _) = await SeedAsync(database);
        var published = new Gym { Name = "Published", Address = "Street 1", OwnerId = userId };
        var draftOnly = new Gym { Name = "Draft only", Address = "Street 2", OwnerId = userId };
        await using (var seed = database.CreateContext())
        {
            seed.Gyms.AddRange(published, draftOnly);
            seed.GymPlans.Add(new GymPlan
            {
                GymId = published.Id,
                Draft = "{\"draft\":1}",
                DraftById = userId,
                DraftAt = DateTimeOffset.UtcNow,
                PublishedNumber = 2,
            });
            seed.GymPlans.Add(new GymPlan { GymId = draftOnly.Id, Draft = "{}", DraftById = userId });
            seed.GymPlanVersions.AddRange(Version(published.Id, 1, userId), Version(published.Id, 2, userId), Version(published.Id, 3, userId),
                Version(draftOnly.Id, 1, userId));
            seed.GymLog.Add(new GymLogEntry { GymId = published.Id, ActorId = userId, Type = GymLogType.MapPublished });
            seed.GymPlanPictures.Add(new GymPlanPicture
            {
                GymId = published.Id,
                FloorId = Guid.NewGuid(),
                Content = [1],
                ContentType = "image/png",
            });
            await seed.SaveChangesAsync();
        }

        await RunScriptAsync(database);
        await RunScriptAsync(database);

        await using var db = database.CreateContext();
        var plan = Assert.Single(await db.GymPlans.ToListAsync());
        Assert.Equal((published.Id, 2), (plan.GymId, plan.PublishedNumber));
        Assert.Equal((null, null, null), (plan.Draft, plan.DraftById, plan.DraftAt));
        var version = Assert.Single(await db.GymPlanVersions.ToListAsync());
        Assert.Equal((2, "{\"map\":2}"), (version.Number, version.Content));
        Assert.Equal(("Published", null), (version.Summary, version.PublishedById));
        Assert.Empty(await db.GymPlanPictures.ToListAsync());
        var ghostId = (await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Identifier == "system:ghost")).Id;
        Assert.Equal(ghostId, Assert.Single(await db.GymLog.Where(e => e.Type == GymLogType.MapPublished).ToListAsync()).ActorId);
    }

    private static GymPlanVersion Version(Guid gymId, int number, Guid userId) => new()
    {
        GymId = gymId,
        Number = number,
        Content = $"{{\"map\":{number}}}",
        Summary = "Typed by a person",
        PublishedById = userId,
        PublishedAt = DateTimeOffset.UtcNow,
    };

    private static async Task AssertNewCredentialsClearedAsync(BlocwerkDbContext db)
    {
        Assert.Equal(0, await db.Users.IgnoreQueryFilters().CountAsync(u => u.PasswordHash != null));
        Assert.Empty(await db.RecoveryCodes.ToListAsync());
        Assert.Empty(await db.DeviceLinkCodes.ToListAsync());
        Assert.Empty(await db.WallVisitLinks.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.AppleSignInNonces.ToListAsync());
        Assert.Empty(await db.AppleGrants.ToListAsync());
        var apple = Assert.Single(await db.AppleLinks.ToListAsync());
        Assert.Equal("apple-subject", apple.Subject);
        Assert.Null(apple.LinkedFrom);
    }

    private static void SeedNewCredentials(BlocwerkDbContext db, Guid userId, Guid wallId)
    {
        var expires = DateTimeOffset.UtcNow.AddHours(1);
        db.RecoveryCodes.Add(new RecoveryCode { UserId = userId, CodeHash = "recovery-hash" });
        db.DeviceLinkCodes.Add(new DeviceLinkCode
        {
            UserId = userId, CodeHash = "code-hash", CodeChallenge = "challenge", DeviceName = "iPhone", ExpiresAt = expires,
        });
        db.WallVisitLinks.Add(new WallVisitLink
        {
            WallId = wallId, CreatedByUserId = userId, TokenHash = "token-hash", ExpiresAt = expires, RedemptionId = Guid.NewGuid(),
        });
        db.AppleSignInNonces.Add(new AppleSignInNonce { NonceHash = "nonce-hash", ExpiresAt = expires });
        var link = new AppleLink { UserId = userId, Subject = "apple-subject", LinkedFrom = "iPhone: Real Name" };
        db.AppleLinks.Add(link);
        db.AppleGrants.Add(new AppleGrant { LinkId = link.Id, ClientId = "app.example.web", Protected = "ciphertext" });
    }

    private static async Task AssertTrainingAndHealthClearedAsync(BlocwerkDbContext db, User user)
    {
        Assert.Empty(await db.TrainingProjects.ToListAsync());
        Assert.Empty(await db.TrainingBundles.ToListAsync());
        Assert.Empty(await db.TrainingExports.ToListAsync());
        Assert.Empty(await db.TrainingSplits.ToListAsync());
        Assert.Single(await db.TrainingAccesses.ToListAsync());
        Assert.Null(user.HealthSyncSince);
        Assert.Null(user.HealthRatingsCountSince);
        Assert.Null(user.TimeZoneId);
        var activities = await db.Activities.IgnoreQueryFilters().ToListAsync();
        Assert.All(activities, a => Assert.True(a.HealthStart is null && a.HealthEnd is null));
        var own = Assert.Single(activities, a => a.Effort is not null);
        Assert.Equal((7, ActivityEffortSource.User), (own.Effort, own.EffortSource));
        Assert.Null(Assert.Single(activities, a => a.Effort is null).EffortSource);
    }

    private static void SeedTrainingAndHealth(BlocwerkDbContext db, User user)
    {
        var now = DateTimeOffset.UtcNow;
        user.HealthSyncSince = now;
        user.HealthRatingsCountSince = now;
        user.TimeZoneId = "Europe/Berlin";
        db.Activities.Add(new Activity
        {
            UserId = user.Id, HealthStart = now, HealthEnd = now, Effort = 5, EffortSource = ActivityEffortSource.Health,
        });
        db.Activities.Add(new Activity { UserId = user.Id, Effort = 7, EffortSource = ActivityEffortSource.User });
        var project = new TrainingProject { OwnerUserId = user.Id, Title = "Real Name's garage", RightsDetail = "A friend" };
        db.TrainingAccesses.Add(new TrainingAccess { UserId = user.Id, EnabledByUserId = user.Id, EnabledAt = now });
        db.TrainingProjects.Add(project);
        db.TrainingBundles.Add(new TrainingBundle { ProjectId = project.Id, Version = 1, AuthorCredit = "Real Name" });
        db.TrainingExports.Add(new TrainingExport { AdminUserId = user.Id, At = now, Until = now });
        db.TrainingSplits.Add(new TrainingSplit { ProjectId = project.Id, Split = "train" });
    }

    private static async Task<(Guid UserId, Guid WallId)> SeedAsync(PostgresTestDatabase database)
    {
        await using var db = database.CreateContext();
        var user = new User
        {
            Identifier = "Real Name__12345",
            DisplayName = "Real Name",
            CustomDisplayName = "Real Nickname",
            Email = "real@example.com",
            LoginUsername = "real@example.com",
            PasswordHash = "hash",
            TotpSecretProtected = "secret",
            TotpEnabled = true,
            SecondFactorEvent = SecondFactorEvent.NewCodes,
            SecondFactorEventAt = DateTimeOffset.UtcNow,
        };
        var wall = new Wall { Name = "Home", OwnerId = user.Id, ShareToken = "share-me", JoinToken = "join-me" };
        db.Users.Add(user);
        db.Users.Add(new User { Identifier = "local__gone", DisplayName = "Ghost", DeletedAt = DateTimeOffset.UtcNow });
        db.Walls.Add(wall);
        db.UserIdentities.Add(new UserIdentity { UserId = user.Id, Provider = "github", ProviderUserId = "12345" });
        var key = new ApiKey { Name = "mine", UserId = user.Id, KeyHash = "h", Prefix = "bwk_abcd", IsDevice = true };
        db.ApiKeys.Add(key);
        db.ApnsDevices.Add(new ApnsDevice { UserId = user.Id, ApiKeyId = key.Id, Token = new string('a', 64) });
        db.PushSubscriptions.Add(new PushSubscription { UserId = user.Id, Endpoint = "https://push.example/1", P256dh = "p", Auth = "a" });
        db.HoldGripPaints.Add(new HoldGripPaint { Sha256 = [1], Data = [2] });
        SeedNewCredentials(db, user.Id, wall.Id);
        SeedTrainingAndHealth(db, user);
        await db.SaveChangesAsync();
        return (user.Id, wall.Id);
    }

    private static async Task RunScriptAsync(PostgresTestDatabase database)
    {
        await using var connection = new NpgsqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(await File.ReadAllTextAsync(StagingFiles.Path("anonymise.sql")), connection);
        await command.ExecuteNonQueryAsync();
    }
}
