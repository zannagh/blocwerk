// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using static Blocwerk.Core.Tests.TrainingDeletionScenario;

namespace Blocwerk.Core.Tests;

/// <summary>The same on Postgres, where a refused mark would end the whole transaction.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresTrainingDeletedElsewhereTests
{
    [PostgresTheory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task TheNextSet_BringsNothingBack(bool hangboard, bool wholeActivity)
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var key = Guid.NewGuid();
        var saved = await SendAsync(h, hangboard, key, 1);

        await DeleteAsync(h, hangboard, wholeActivity, saved!.Value);

        await AssertStaysDeletedAsync(h, hangboard, key);
    }

    /// <summary>The phone's mark comes after the deletion has looked for one, and before it writes its own.</summary>
    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DiscardedOnThePhoneAtTheSameMoment_ItIsDeletedOnce(bool wholeActivity)
    {
        using var db = PostgresTestDatabase.Create();
        using var h = await HarnessAsync(db);
        var key = Guid.NewGuid();
        var saved = await SendAsync(h, true, key, 1);
        var pause = new PauseBeforeSave(db.ConnectionString);

        var deletion = Task.Run(() => DeleteAsync(h, true, wholeActivity, saved!.Value, pause));
        await pause.Reached.WaitAsync(TimeSpan.FromSeconds(30));
        var discard = Task.Run(() => ThrowAwayAsync(h, true, key));
        while (await MarksAsync(h, key) == 0)
        {
            Assert.False(discard.IsFaulted, discard.Exception?.ToString());
            await Task.Delay(20);
        }

        pause.Release();
        await deletion;
        await discard;

        Assert.Equal(1, pause.Refused);
        await AssertStaysDeletedAsync(h, true, key);
    }

    private static async Task<WallTestHarness> HarnessAsync(PostgresTestDatabase db)
    {
        var h = new WallTestHarness(db);
        await h.SeedWallAsync(holdCount: 0);
        return h;
    }
}
