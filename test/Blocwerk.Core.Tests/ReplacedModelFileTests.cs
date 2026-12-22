// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The pages show a wall's active 3D model. Files of a replaced one are for members, not for a share link or the tablet.</summary>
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

        f.Caller = who.StartsWith("member") ? await ScanViewSeed.AddMemberAsync(f, WallRole.Member) : null;
        var token = who == "link" ? Token : null;

        foreach (var sha in new[] { seeded.Texture, seeded.Mask, seeded.Splat, seeded.SplatLod })
        {
            var asset = await f.Resolver().ResolveAsync(f.Harness.WallId, sha, token, default);
            Assert.Equal(served, asset is not null);
        }

        Assert.Equal(served, await TextureAsync(modelId, token) is not NotFound);
        Assert.Equal(served, await SplatAsync(modelId, token) is not NotFound);
    }

    private Task<IResult> TextureAsync(Guid modelId, string? token) => WallGeometryTextureEndpoints.HandleAsync(
        f.Harness.WallId, modelId, "F1", token, new ClaimsPrincipal(), new DefaultHttpContext(), f.Harness.WallService, f.CurrentUser,
        f.Harness.DbContextFactory, f.Kiosk, f.CaptureFiles, CancellationToken.None);

    private Task<IResult> SplatAsync(Guid modelId, string? token) => WallGeometrySplatEndpoints.HandleAsync(
        f.Harness.WallId, modelId, token, null, new ClaimsPrincipal(), new DefaultHttpContext(), f.Harness.WallService, f.CurrentUser,
        f.Harness.DbContextFactory, f.Kiosk, f.CaptureFiles, CancellationToken.None);
}
