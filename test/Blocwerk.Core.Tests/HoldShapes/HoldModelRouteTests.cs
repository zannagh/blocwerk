// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>The app's PUT and DELETE of a wall's shape, and the address it is read from.</summary>
public sealed class HoldModelRouteTests
{
    [Fact]
    public async Task ThePut_AnswersTheProduct_WithTheShapesAddress()
    {
        using var s = await HoldModelScene.CreateAsync();

        var answer = Assert.IsType<OkObjectResult>(await Controller(s, HoldModelScene.Glb()).Put(s.WallId, s.ProductId, A, default));

        var model = Assert.Single(Assert.IsType<DeviceHoldProduct>(answer.Value).Models!);
        Assert.Equal($"/api/v1/walls/{s.WallId}/hold-products/{s.ProductId}/model?v={model.Sha256}", model.Url);
        var http = new DefaultHttpContext();
        var file = await HoldModelEndpoints.ServeAsync(s.WallId, s.ProductId, model.Sha256, null, http, s.Service());
        var served = Assert.IsType<PhysicalFileHttpResult>(file);
        Assert.Equal(HoldModelEndpoints.ContentType, served.ContentType);

        // The app tells its own shape by this hash: the stored file's, not the upload's, in the PUT as in every later read.
        Assert.Equal(model.Sha256, Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(served.FileName))));
        Assert.Equal(model.Sha256, Assert.Single(await s.SeenOnAsync(s.WallId)).Sha256);
        http.Request.Headers.IfNoneMatch = $"\"{model.Sha256}\"";
        var again = await HoldModelEndpoints.ServeAsync(s.WallId, s.ProductId, model.Sha256, null, http, s.Service());
        Assert.Equal(304, Assert.IsType<StatusCodeHttpResult>(again).StatusCode);
    }

    [Fact]
    public async Task ARefusedFile_Is422_TooLargeIs413_AChangedSetIs409()
    {
        using var s = await HoldModelScene.CreateAsync();

        Assert.Equal(422, await StatusAsync(Controller(s, [1, 2, 3]).Put(s.WallId, s.ProductId, A, default)));
        Assert.Equal(413, await StatusAsync(Controller(s, new byte[GlbLimits.MaxBytes + 1]).Put(s.WallId, s.ProductId, A, default)));
        Assert.Equal(409, await StatusAsync(Controller(s, HoldModelScene.Glb()).Put(s.WallId, s.ProductId, Guid.NewGuid(), default)));
        Assert.Empty(s.StoredFiles());

        // A remove that names another shape than the wall's takes nothing; the ETag's quotes are no difference.
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb());
        var sha = Assert.Single(await s.SeenOnAsync(s.WallId)).Sha256;
        Assert.Equal(409, await StatusAsync(Controller(s, []).Delete(s.WallId, s.ProductId, A, "\"0123\"", default)));
        Assert.Single(s.StoredFiles());
        Assert.Equal(200, await StatusAsync(Controller(s, []).Delete(s.WallId, s.ProductId, A, $"\"{sha}\"", default)));
        Assert.Empty(s.StoredFiles());
    }

    [Fact]
    public async Task ANonMember_Gets404_OnBoth()
    {
        using var s = await HoldModelScene.CreateAsync();
        s.Wall.H.ActingUser = new User { Identifier = "stranger", DisplayName = "stranger" };

        Assert.IsType<NotFoundResult>(await Controller(s, HoldModelScene.Glb()).Put(s.WallId, s.ProductId, A, default));
        Assert.IsType<NotFoundResult>(await Controller(s, []).Delete(s.WallId, s.ProductId, A, null, default));
    }

    private static async Task<int?> StatusAsync(Task<IActionResult> answer) => ((ObjectResult)await answer).StatusCode;

    private static DeviceHoldModelsController Controller(HoldModelScene s, byte[] body)
    {
        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(body);
        return new DeviceHoldModelsController(
            s.Service(), s.Wall.H.DbContextFactory, s.Wall.H.CurrentUser,
            Automation.AutomationApiFixture.Audit(s.Wall.H, Automation.AutomationApiFixture.Journal(s.Wall.H)))
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }
}
