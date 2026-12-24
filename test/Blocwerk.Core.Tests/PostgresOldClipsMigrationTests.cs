// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Blocwerk.Core.Tests;

/// <summary>On a real database: the update calls no existing clip clean, leaves them to the members, and the pass then cleans them.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresOldClipsMigrationTests
{
    private const string MigrationId = "20261222195000_AddBetaVideoMetadataRemovedAt";

    [PostgresFact]
    public async Task ExistingClips_StayWithTheMembers_UntilThePassCleansThem_AndNewOnesStartStrict()
    {
        using var database = PostgresTestDatabase.Create();
        using var h = new WallTestHarness(database);
        var boulder = await OldClips.BoulderAsync(h);
        var old = await OldClips.AddAsync(h, boulder);
        await using (var db = database.CreateContext())
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(db.Database.GetMigrations().TakeWhile(m => m != MigrationId).Last());
            await db.Database.MigrateAsync();
        }

        var migrated = await OldClips.RowAsync(h, old);
        Assert.Equal((null, true), (migrated.MetadataRemovedAt, migrated.MembersKeepUncleaned));
        var added = await OldClips.RowAsync(h, (await h.BetaVideoService.AddVideoAsync(boulder, OldClips.Bytes, "video/mp4", null, "new.mp4")).Id);
        Assert.False(added.MembersKeepUncleaned);

        Assert.Equal(BetaVideoCleanOutcome.Cleaned, await FakeTranscoder.Cleaner(h, new FakeTranscoder()).CleanAsync(old, default));

        var cleaned = await OldClips.RowAsync(h, old);
        Assert.NotNull(cleaned.MetadataRemovedAt);
        Assert.Equal(cleaned.StoragePath, Path.GetFileName(h.BetaStorage.ResolvePhysicalPath(cleaned.StoragePath!)));
    }
}
