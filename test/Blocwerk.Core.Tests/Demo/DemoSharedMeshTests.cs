// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The demo's scan model shares the source model's stored web mesh, named after the source model's id: the mesh route
/// serves the demo's from those files, and the capture sweep keeps them while the demo names them, even once the source's
/// own model is gone.
/// </summary>
public sealed class DemoSharedMeshTests
{
    [Fact]
    public async Task TheMeshRoute_ServesTheDemosMesh_FromTheSourceModelsFiles()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        await DemoSourceScenario.SeedAsync(h);
        var source = await ScanModelAsync(h, s.Files);
        var demo = await DemoSourceScenario.CopyAsync(h);
        await using var db = h.CreateContext();
        var token = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == demo.WallId).Select(w => w.ShareToken).SingleAsync();
        var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == demo.WallId);
        var http = new DefaultHttpContext { RequestServices = RouteServices(h, s.Files) };

        var result = await WallGeometryMeshEndpoints.GltfAsync(demo.WallId, model.Id, token, new ClaimsPrincipal(), http, default);

        var file = Assert.IsType<PhysicalFileHttpResult>(result);
        Assert.Equal(s.Files.ResolvePhysicalPath(ScanMeshFiles.GltfName(source)), file.FileName);
    }

    [Fact]
    public async Task TheCaptureSweep_KeepsTheSourcesMeshTexture_WhileADemoNamesIt()
    {
        using var h = new WallTestHarness();
        using var s = new CaptureScenario(h);
        await DemoSourceScenario.SeedAsync(h);
        var source = await ScanModelAsync(h, s.Files);
        await DemoSourceScenario.CopyAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.WallGeometryModels.Where(m => m.Id == source).ExecuteDeleteAsync();
        }

        var texture = s.Files.ResolvePhysicalPath(ScanMeshFiles.TextureName(source))!;
        File.SetLastWriteTimeUtc(texture, DateTime.UtcNow.AddHours(-3));

        await new WallCaptureSweeper(h.RootContextFactory, s.Files, s.Options, NullLogger<WallCaptureSweeper>.Instance).SweepAsync(default);

        Assert.True(File.Exists(texture));
    }

    /// <summary>An active scan-pipeline model on the source with its stored glTF and texture; returns its id.</summary>
    private static async Task<Guid> ScanModelAsync(WallTestHarness h, ICaptureFileStore files)
    {
        var model = new WallGeometryModel { WallId = h.WallId, Json = "{\"facets\":[]}", Source = ScanPipelineImporter.Source, IsActive = true };
        await using (var db = h.CreateContext())
        {
            db.WallGeometryModels.Add(model);
            await db.SaveChangesAsync();
        }

        var gltf = files.ResolvePhysicalPath(ScanMeshFiles.GltfName(model.Id))!;
        Directory.CreateDirectory(Path.GetDirectoryName(gltf)!);
        await File.WriteAllTextAsync(gltf, "{}");
        await File.WriteAllBytesAsync(files.ResolvePhysicalPath(ScanMeshFiles.TextureName(model.Id))!, CaptureScenario.TinyJpeg(7));
        return model.Id;
    }

    private static ServiceProvider RouteServices(WallTestHarness h, ICaptureFileStore files) =>
        new ServiceCollection()
            .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(h.DbContextFactory)
            .AddSingleton(h.WallService)
            .AddSingleton(h.CurrentUser)
            .AddSingleton(Substitute.For<IKioskContext>())
            .AddSingleton(files)
            .BuildServiceProvider();
}
