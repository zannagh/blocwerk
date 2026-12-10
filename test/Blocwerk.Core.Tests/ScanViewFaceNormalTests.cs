// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Each face of a panel camera says which way its wall faces, which limits how far the magnifier turns.</summary>
public sealed class ScanViewFaceNormalTests : IDisposable
{
    private const string Model =
        """{"segments":[{"index":0,"facets":[{"id":"0","origin":[0,0,0],"u":[1,0,0],"v":[0,0,1],"normal":[0,-3,0]}]}]}""";

    private readonly AssetRouteFixture f = new();

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task AFace_HasItsFacetsNormal_OfLengthOne()
    {
        await SeedAsync(Model);

        var face = await FaceAsync();

        Assert.Equal(new double[] { 0, -1, 0 }, face.Normal);
    }

    [Theory]
    [InlineData("""{"segments":[]}""")]
    [InlineData("not a model")]
    public async Task WithoutTheFacet_OrAReadableModel_TheFaceHasNone(string model)
    {
        await SeedAsync(model);

        Assert.Null((await FaceAsync()).Normal);
    }

    private async Task SeedAsync(string model)
    {
        await ScanViewSeed.SeedAsync(f);
        await ScanViewSeed.ChangeAsync(
            f,
            async db => (await db.WallGeometryModels.SingleAsync(m => m.WallId == f.Harness.WallId)).Json = model);
    }

    private async Task<ScanViewFace> FaceAsync()
    {
        var service = new ScanViewService(f.Harness.DbContextFactory, f.CurrentUser, f.Kiosk);
        var document = await service.GetAsync(f.Harness.WallId);
        return Assert.Single(Assert.Single(document!.Panels).Camera!.Faces!);
    }
}
