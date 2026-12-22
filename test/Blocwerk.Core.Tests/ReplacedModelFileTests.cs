// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The pages show a wall's active 3D model. Files of a replaced one are for members, not for a share link, a visitor or the tablet.</summary>
public sealed class ReplacedModelFileTests : IDisposable
{
    private const string Token = "share-me";
    private readonly AssetRouteFixture f = new();

    public void Dispose() => f.Dispose();

    [Theory]
    [InlineData("member", true, true)]
    [InlineData("member", false, true)]
    [InlineData("member picked on the tablet", false, true)]
    [InlineData("link", true, true)]
    [InlineData("link", false, false)]
    [InlineData("visitor", true, true)]
    [InlineData("visitor", false, false)]
    [InlineData("tablet", true, true)]
    [InlineData("tablet", false, false)]
    public async Task FilesOfAModel_ByHashAndByModel(string who, bool active, bool served)
    {
        var seeded = await f.SeedAsync();
        Guid modelId = Guid.Empty;
        await ScanViewSeed.ChangeAsync(f, async db =>
        {
            var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == f.Harness.WallId);
            model.IsActive = active;
            modelId = model.Id;
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == f.Harness.WallId)).ShareToken = Token;
        });
        if (who.Contains("tablet"))
        {
            f.BindKiosk(f.Harness.WallId);
        }

        if (who == "visitor")
        {
            f.Kiosk.VisitorWallId.Returns(f.Harness.WallId);
            f.Kiosk.VisitorExpiresAt.Returns(DateTimeOffset.UtcNow.AddHours(1));
        }

        await File.WriteAllTextAsync(f.CaptureFiles.ResolvePhysicalPath(ScanMeshFiles.GltfName(modelId))!, "{}");
        f.Caller = who.StartsWith("member") ? await ScanViewSeed.AddMemberAsync(f, WallRole.Member) : null;
        var token = who == "link" ? Token : null;

        foreach (var sha in new[] { seeded.Texture, seeded.Mask, seeded.Splat, seeded.SplatLod })
        {
            var asset = await f.Resolver().ResolveAsync(f.Harness.WallId, sha, token, default);
            Assert.Equal(served, asset is not null);
        }

        Assert.Equal(served, await TextureAsync(modelId, token) is not NotFound);
        Assert.Equal(served, await MaskAsync(modelId, token) is not NotFound);
        Assert.Equal(served, await MeshAsync(modelId, token) is not NotFound);
        Assert.Equal(served, await SplatAsync(modelId, token) is not NotFound);
    }

    private Task<IResult> TextureAsync(Guid modelId, string? token) => WallGeometryTextureEndpoints.HandleAsync(
        f.Harness.WallId, modelId, "F1", token, new ClaimsPrincipal(), new DefaultHttpContext(), f.Harness.WallService, f.CurrentUser,
        f.Harness.DbContextFactory, f.Kiosk, f.CaptureFiles, CancellationToken.None);

    private Task<IResult> MaskAsync(Guid modelId, string? token) => WallGeometryTextureEndpoints.HandleMaskAsync(
        f.Harness.WallId, modelId, "F1", token, new ClaimsPrincipal(), new DefaultHttpContext(), f.Harness.WallService, f.CurrentUser,
        f.Harness.DbContextFactory, f.Kiosk, f.CaptureFiles, CancellationToken.None);

    private Task<IResult> MeshAsync(Guid modelId, string? token)
    {
        var services = new ServiceCollection()
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(f.Harness.DbContextFactory)
            .AddSingleton<IWallService>(f.Harness.WallService)
            .AddSingleton(f.CurrentUser)
            .AddSingleton(f.Kiosk)
            .AddSingleton(f.CaptureFiles);
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        return WallGeometryMeshEndpoints.GltfAsync(f.Harness.WallId, modelId, token, new ClaimsPrincipal(), http, CancellationToken.None);
    }

    private Task<IResult> SplatAsync(Guid modelId, string? token) => WallGeometrySplatEndpoints.HandleAsync(
        f.Harness.WallId, modelId, token, null, new ClaimsPrincipal(), new DefaultHttpContext(), f.Harness.WallService, f.CurrentUser,
        f.Harness.DbContextFactory, f.Kiosk, f.CaptureFiles, CancellationToken.None);
}
