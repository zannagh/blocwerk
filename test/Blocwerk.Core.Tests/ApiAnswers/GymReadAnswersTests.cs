// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the app reads about gyms: finding one, the caller's own, its walls and sections, and claiming it.</summary>
public sealed class GymReadAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    private static readonly GymView Gym = new(
        Id, "Blockhaus", GymKind.Gym, "Musterstr. 1, Freiburg", 47.99, 7.84, Guid.NewGuid(), false, true, GymRole.Admin, true, true);

    [Fact]
    public async Task FindingAGym_AnswersAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var gyms = Substitute.For<IGymService>();
        gyms.ListAsync(default, default, default).ReturnsForAnyArgs(new GymPage([Gym], 1));
        gyms.SearchAsync(default, default, default).ReturnsForAnyArgs([Gym]);
        gyms.ClimbedInAsync(default, default).ReturnsForAnyArgs([Gym]);
        gyms.GetAsync(default, default).ReturnsForAnyArgs(Gym);
        await using var host = await StartAsync(h, gyms);

        await host.AnswersAsDescribedAsync("GET", "/api/v1/gyms");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/gyms/search?name=block");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/gyms/climbed-in");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{Id}");
    }

    [Fact]
    public async Task TheCallersGyms_AndAGymsWallsAndSections_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var day = new DateOnly(2026, 12, 1);
        var gyms = Substitute.For<IGymService>();
        gyms.MineAsync(default).ReturnsForAnyArgs([Gym]);
        gyms.GetAsync(default, default).ReturnsForAnyArgs(Gym);
        gyms.WallsAsync(default, default).ReturnsForAnyArgs([new GymWallView(Guid.NewGuid(), "Cave", "abc")]);
        var boulders = Substitute.For<ISectionBoulderService>();
        boulders.SectionsAsync(default, default).ReturnsForAnyArgs(
            [new GymSectionCard(Guid.NewGuid(), "Cave", 3, day, ["red"], day.AddDays(60))]);
        await using var host = await StartAsync(h, gyms, services => services.AddSingleton(boulders));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/gyms/mine");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{Id}/walls");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/gyms/{Id}/sections");
    }

    [Fact]
    public async Task TheCallersClaims_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var claim = new GymClaimView(
            Guid.NewGuid(), Id, "Blockhaus", "Musterstr. 1", GymRelation.Staff, "I set there.", GymRequestStatus.Declined, DateTimeOffset.UtcNow, "No proof.");
        var claims = Substitute.For<IGymClaimService>();
        claims.MineAsync(default).ReturnsForAnyArgs([claim]);
        claims.ClaimAsync(default!, default).ReturnsForAnyArgs(claim);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(claims));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/gyms/claims");
        await host.AnswersAsDescribedAsync("POST", $"/api/v1/gyms/{Id}/claims", """{"relation":"Staff","reason":"I set there."}""");
    }

    private static Task<AnswerHost> StartAsync(WallTestHarness h, IGymService gyms, Action<IServiceCollection>? more = null)
    {
        var preferences = Substitute.For<IGymPreferenceService>();
        preferences.FavouriteIdsAsync(default).ReturnsForAnyArgs([Id]);
        return AnswerHost.StartAsync(h, services =>
        {
            services.AddSingleton(gyms).AddSingleton(preferences);
            more?.Invoke(services);
        });
    }
}
