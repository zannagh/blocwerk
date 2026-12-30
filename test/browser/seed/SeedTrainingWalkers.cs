// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Browser.Seed;

/// <summary>
/// People who go the whole way with a training photo, from what it is used for to the list: one per browser and attempt,
/// because each reads the notice only once. What the detector finds on a drawn photo differs from machine to machine, and
/// without its model it finds nothing. So for these accounts the throwaway database answers instead: when detection ends on
/// their photo, whichever way, a trigger stores what was "detected" on a seeded photo.
/// </summary>
internal static class SeedTrainingWalkers
{
    /// <param name="db">The throwaway database, migrated.</param>
    /// <param name="answerFrom">The title of the seeded photo whose proposal is the answer.</param>
    /// <param name="addUser">Adds a user by name.</param>
    /// <returns>The people, by name.</returns>
    public static async Task<Dictionary<string, SeededUser>> AddAsync(BlocwerkDbContext db, string answerFrom, Func<string, User> addUser)
    {
        var walkers = new Dictionary<string, SeededUser>();
        foreach (var name in new[] { "chromium", "webkit" }.SelectMany(b => Enumerable.Range(0, 3).Select(i => $"walker-{b}-{i}")))
        {
            var user = addUser(name);
            db.TrainingAccesses.Add(new TrainingAccess { UserId = user.Id, EnabledByUserId = user.Id, EnabledAt = DateTimeOffset.UtcNow });
            walkers[name] = new SeededUser(user.Id, user.DisplayName);
        }

        var answer = db.TrainingProjects.Local.Single(p => p.Title == answerFrom).Id;
        var owners = string.Join(", ", walkers.Values.Select(w => $"'{w.Id}'"));

        // 2 is Done, 3 is Failed (TrainingDetectionState).
        var sql = $"""
            CREATE FUNCTION bw_browser_detect() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                NEW."ProposalJson" := (SELECT "ProposalJson" FROM "TrainingProjects" WHERE "Id" = '{answer}');
                NEW."DraftJson" := NEW."ProposalJson";
                NEW."EditStamp" := NEW."EditStamp" + 1;
                NEW."DetectionState" := 2;
                NEW."DetectionError" := NULL;
                RETURN NEW;
            END $$;
            CREATE TRIGGER bw_browser_detect BEFORE UPDATE ON "TrainingProjects"
            FOR EACH ROW WHEN (NEW."DetectionState" IN (2, 3) AND OLD."DetectionState" NOT IN (2, 3) AND NEW."OwnerUserId" IN ({owners})) EXECUTE FUNCTION bw_browser_detect();
            """;
        await db.Database.ExecuteSqlRawAsync(sql);
        return walkers;
    }
}
