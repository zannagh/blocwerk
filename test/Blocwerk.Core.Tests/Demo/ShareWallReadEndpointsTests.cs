// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Demo;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The demo's 3D view and leaderboard for a share link: open with the demo's token and no sign-in, and a bare 404
/// for a missing, wrong or another wall's token, and for any wall that is not the demo (even with its own token).
/// </summary>
public sealed class ShareWallReadEndpointsTests
{
    [Fact]
    public async Task TheDemosToken_OpensTheShareLinks3DPage_WithNoSignIn()
    {
        using var rig = await Rig.CreateAsync();

        var result = await rig.View3DAsync(rig.Demo.WallId, rig.Demo.ShareToken);

        var ok = Assert.IsType<Ok<ShareView3DResponse>>(result);
        Assert.Equal("Ok", ok.Value!.Status);
        Assert.Equal($"https://wall.test/walls/{rig.Demo.WallId}/shared/{rig.Demo.ShareToken}/3d", ok.Value.Url);
    }

    [Fact]
    public async Task ABoulderGiven_IsCarriedToThe3DPage()
    {
        using var rig = await Rig.CreateAsync();
        var boulder = Guid.NewGuid();

        var ok = Assert.IsType<Ok<ShareView3DResponse>>(await rig.View3DAsync(rig.Demo.WallId, rig.Demo.ShareToken, boulder));

        Assert.EndsWith($"/3d?boulder={boulder}", ok.Value!.Url);
    }

    [Fact]
    public async Task AClosed3DView_AnswersItsStatus_WithNoPage()
    {
        using var rig = await Rig.CreateAsync();
        rig.Views.StatusAsync(rig.Demo.WallId, Arg.Any<CancellationToken>()).Returns(Wall3DViewStatus.NoGeometry);

        var ok = Assert.IsType<Ok<ShareView3DResponse>>(await rig.View3DAsync(rig.Demo.WallId, rig.Demo.ShareToken));

        Assert.Equal(("NoGeometry", null), (ok.Value!.Status, ok.Value.Url));
    }

    [Fact]
    public async Task TheDemosToken_ReadsTheMadeUpBoard_WithNoIdAvatarOrVolume()
    {
        using var rig = await Rig.CreateAsync();

        var ok = Assert.IsType<Ok<List<ShareLeaderboardEntry>>>(await rig.LeaderboardAsync(rig.Demo.WallId, rig.Demo.ShareToken));

        var entry = Assert.Single(ok.Value!);
        Assert.Equal("6B", entry.HardestSendGrade);
        var json = JsonSerializer.Serialize(ok.Value);
        Assert.Equal(new[] { "Name", "HardestSendGrade", "HardestSendScore", "Score" }, JsonDocument.Parse(json).RootElement[0].EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("Anna", json);
        Assert.DoesNotContain("Ben", json);
    }

    [Fact]
    public async Task AMissing_Wrong_OrAnotherWallsToken_IsARefused404()
    {
        using var rig = await Rig.CreateAsync();

        foreach (var token in new string?[] { null, string.Empty, "rotated-away", rig.SourceToken })
        {
            Assert.IsType<NotFound>(await rig.View3DAsync(rig.Demo.WallId, token));
            Assert.IsType<NotFound>(await rig.LeaderboardAsync(rig.Demo.WallId, token));
        }
    }

    [Fact]
    public async Task AnyWallButTheDemo_IsA404_EvenWithItsOwnToken()
    {
        using var rig = await Rig.CreateAsync();

        Assert.IsType<NotFound>(await rig.View3DAsync(rig.SourceId, rig.SourceToken));
        Assert.IsType<NotFound>(await rig.LeaderboardAsync(rig.SourceId, rig.SourceToken));
        Assert.IsType<NotFound>(await rig.View3DAsync(Guid.NewGuid(), rig.Demo.ShareToken));
        Assert.IsType<NotFound>(await rig.LeaderboardAsync(Guid.NewGuid(), rig.Demo.ShareToken));
    }

    [Fact]
    public async Task AnUnknown3DView_IsA404()
    {
        using var rig = await Rig.CreateAsync();
        rig.Views.StatusAsync(rig.Demo.WallId, Arg.Any<CancellationToken>()).Returns(Wall3DViewStatus.NotFound);

        Assert.IsType<NotFound>(await rig.View3DAsync(rig.Demo.WallId, rig.Demo.ShareToken));
    }

    private sealed class Rig : IDisposable
    {
        private readonly WallTestHarness harness;
        private readonly ServiceProvider services;

        private Rig(WallTestHarness harness, DemoCopyResult demo, string sourceToken)
        {
            this.harness = harness;
            Demo = demo;
            SourceId = harness.WallId;
            SourceToken = sourceToken;
            var users = Substitute.For<ICurrentUserService>();
            users.GetCurrentUserAsync().Returns(_ => Task.FromException<User>(new UnauthorizedAccessException()));
            Views.StatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Wall3DViewStatus.Ok);
            services = new ServiceCollection()
                .AddSingleton(harness.RootContextFactory)
                .AddSingleton(users)
                .BuildServiceProvider();
            Progression = new ProgressionService(harness.DbContextFactory, harness.CurrentUser, harness.WallService, NullLogger<ProgressionService>.Instance);
        }

        public DemoCopyResult Demo { get; }

        private static BlocwerkSettings Settings()
        {
            var settings = new BlocwerkSettings();
            settings.Server.Url = "https://wall.test";
            return settings;
        }

        public Guid SourceId { get; }

        public string SourceToken { get; }

        public IWall3DViewService Views { get; } = Substitute.For<IWall3DViewService>();

        private ProgressionService Progression { get; }

        public static async Task<Rig> CreateAsync()
        {
            var h = new WallTestHarness();
            await DemoSourceScenario.SeedAsync(h);
            var demo = await DemoSourceScenario.CopyAsync(h);
            await using var db = h.CreateContext();
            var source = await db.Walls.FindAsync(h.WallId);
            return new Rig(h, demo, source!.ShareToken!);
        }

        public Task<IResult> View3DAsync(Guid wallId, string? token, Guid? boulder = null) =>
            ShareWallReadEndpoints.View3DAsync(wallId, token, boulder, Http(), Views, Settings(), default);

        public Task<IResult> LeaderboardAsync(Guid wallId, string? token) =>
            ShareWallReadEndpoints.LeaderboardAsync(wallId, token, Http(), Progression, default);

        public void Dispose()
        {
            services.Dispose();
            harness.Dispose();
        }

        private DefaultHttpContext Http() => new() { RequestServices = services };
    }
}
