// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A failed star is an answer, and saves of one filter that run together neither throw nor leave two rows.</summary>
public sealed class GymPreferenceRaceTests
{
    [Fact]
    public async Task AStarThatCannotBeSaved_IsFalse_AndThrowsNothing()
    {
        var preferences = Substitute.For<IGymPreferenceService>();
        preferences.SetFavouriteAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException(GymService.NotFoundMessage)));

        Assert.False(await GymStarToggle.TryAsync(preferences, Guid.NewGuid(), true));
    }

    [Fact]
    public async Task AStarOnAGymHiddenMeanwhile_IsFalse_AndKeepsNothing()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        await GymKit.HideAsync(h, gymId);

        Assert.False(await GymStarToggle.TryAsync(GymPreferenceTests.As(h, me), gymId, true));
        Assert.Empty(await GymPreferenceTests.As(h, me).FavouriteIdsAsync());
    }

    [Fact]
    public async Task AStarThatIsSaved_IsTrue_AndKept()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");

        Assert.True(await GymStarToggle.TryAsync(GymPreferenceTests.As(h, me), gymId, true));
        Assert.Equal([gymId], await GymPreferenceTests.As(h, me).FavouriteIdsAsync());
    }

    [Fact]
    public async Task FiltersSavedTogether_DoNotThrow_AndLeaveOneRowOfOneOfThem()
    {
        using var h = new WallTestHarness();
        var me = await GymKit.AccountAsync(h, "me");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus");
        var filters = new[] { "red", "blue", "green", "white" }.Select(c => new GymFilterMemory([c], null, null, null)).ToList();

        await Task.WhenAll(filters.Select(f => Task.Run(() => GymPreferenceTests.As(h, me).SaveFilterAsync(gymId, f))));

        await using var db = h.CreateContext();
        var row = await db.GymMapFilterMemories.SingleAsync(m => m.GymId == gymId);
        Assert.Contains(row.Colors, new[] { "red", "blue", "green", "white" });
        var read = await GymPreferenceTests.As(h, me).FilterAsync(gymId);
        Assert.Equal([row.Colors], read!.Colors);
    }
}
