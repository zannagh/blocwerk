// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.EarlierPhotos;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the app's calls on a wall's earlier photos answer.</summary>
public sealed class EarlierPhotoAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task TheEarlierPhotos_AndARemoval_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var photo = new EarlierPhoto(EarlierPhotoKind.Panel, Id, "Centre panel", 1, DateTimeOffset.UtcNow, "abc", DateTimeOffset.UtcNow, true)
        {
            RemovedBy = "Owner",
            EndsUndoOf = DateTimeOffset.UtcNow,
        };
        var photos = Substitute.For<IEarlierPhotoService>();
        photos.ListAsync(default, default).ReturnsForAnyArgs([photo]);
        photos.RemoveAsync(default, default, default, default).ReturnsForAnyArgs(new EarlierPhotoRemoval(true));
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(photos));
        var wall = $"/api/v1/walls/{h.WallId}/earlier-photos";

        await host.AnswersAsDescribedAsync("GET", wall);
        await host.AnswersAsDescribedAsync("DELETE", $"{wall}/panel/{Id}");
    }
}
