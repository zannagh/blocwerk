// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Controllers.WallTraining;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// <c>/api/v1/me/wall-training</c>: the app's Wall Training through the web's services, with the same rights as the
/// browser: the owner only, new work only while switched on.
/// </summary>
public sealed class MeWallTrainingControllerTests
{
    [Fact]
    public async Task ASwitchedOnUser_SeesTheirQuotaAndProjects_AStrangerNothing()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        var mine = Answer<DeviceTrainingOverview>(await Controller(s).Overview(default));
        Assert.True(mine.Visible && mine.Enabled);
        Assert.Equal(1, mine.Usage!.Projects);
        Assert.Equal(id, Assert.Single(mine.Projects).Id);
        Assert.Equal("Draft", mine.Projects[0].State);

        s.ActAs(s.Stranger);
        var theirs = Answer<DeviceTrainingOverview>(await Controller(s).Overview(default));
        Assert.False(theirs.Visible);
        Assert.Null(theirs.Usage);
        Assert.Empty(theirs.Projects);
    }

    [Fact]
    public async Task TheUpload_TakesTheWebsMultipartPhoto_AndASwitchedOffUserGets403()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);

        var created = Answer<DeviceTrainingCreated>(await Controller(s, Multipart(DrawnPhoto.Jpeg())).Upload(s.Settings, default));
        Assert.NotNull(await s.Projects().GetAsync(created.Id));

        s.ActAs(s.Stranger);
        var refused = Assert.IsType<ObjectResult>(await Controller(s, Multipart(DrawnPhoto.Jpeg(seed: 2))).Upload(s.Settings, default));
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Equal(TrainingGate.NotEnabledMessage, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
    }

    [Fact]
    public async Task TheNotice_IsInTheOverviewUntilItIsRead_AndUploadsAre403BeforeThat()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h, noticeRead: false);

        var notice = Answer<DeviceTrainingOverview>(await Controller(s).Overview(default)).Notice!;
        Assert.Equal(TrainingNotice.Version, notice.Version);
        Assert.Equal(TrainingNotice.Sections.Select(x => x.Text), notice.Sections.Select(x => x.Text));
        var early = Assert.IsType<ObjectResult>(await Controller(s, Multipart(DrawnPhoto.Jpeg())).Upload(s.Settings, default));
        Assert.Equal(StatusCodes.Status403Forbidden, early.StatusCode);

        Assert.IsType<BadRequestObjectResult>(await Controller(s).ReadNotice(null, default));
        Assert.IsType<BadRequestObjectResult>(await Controller(s).ReadNotice(new(notice.Version + 1), default));
        Assert.IsType<NoContentResult>(await Controller(s).ReadNotice(new(notice.Version), default));
        Assert.Null(Answer<DeviceTrainingOverview>(await Controller(s).Overview(default)).Notice);
        Answer<DeviceTrainingCreated>(await Controller(s, Multipart(DrawnPhoto.Jpeg())).Upload(s.Settings, default));
    }

    [Fact]
    public async Task APhotoTheIntakeRefuses_Is400WithItsSentence()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);

        var refused = Assert.IsType<BadRequestObjectResult>(
            await Controller(s, Multipart(Encoding.UTF8.GetBytes("not a photo"))).Upload(s.Settings, default));
        Assert.False(string.IsNullOrWhiteSpace(Assert.IsType<ApiErrorResponse>(refused.Value).Message));
    }

    [Fact]
    public async Task TheOwner_RenamesAndStatesTheSource_AndTheProjectSaysWhatIsMissing()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        var named = Answer<DeviceTrainingProject>(await Controller(s).Rename(id, new("Spraywall"), default));
        Assert.Equal("Spraywall", named.Title);
        Assert.NotNull(named.RightsMissing);
        Assert.Contains("CC BY", named.OpenLicences);

        Assert.Equal((TrainingStatement.Text, TrainingStatement.Version, (int?)null), (named.Statement, named.StatementVersion, named.Rights.StatementVersion));
        var rights = new DeviceTrainingRights(TrainingSource.OwnPhoto, null, null, null, null, true, named.StatementVersion);
        var stated = Answer<DeviceTrainingProject>(await Controller(s).SaveRights(id, rights, default));
        Assert.Equal(TrainingSource.OwnPhoto, stated.Rights.Source);
        Assert.Null(stated.RightsMissing);
        Assert.IsType<BadRequestObjectResult>(await Controller(s).Rename(id, new(null), default));
    }

    /// <summary>An app from before the second text does not say which one it showed: it never counts as the wider one.</summary>
    [Theory]
    [InlineData(null, 1)]
    [InlineData(0, 1)]
    [InlineData(99, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public async Task TheStatement_CountsAsTheTextTheAppSaysItShowed(int? sent, int stored)
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();

        var stated = Answer<DeviceTrainingProject>(await Controller(s).SaveRights(id, new(TrainingSource.OwnPhoto, null, null, null, null, true, sent), default));

        Assert.Equal((true, stored, null), (stated.Rights.Accepted, stated.Rights.StatementVersion, stated.RightsMissing));
        Assert.Equal(1, await s.Bundles().ConfirmAsync(id, await s.StampAsync(id)));
        Assert.Equal(stored, (await s.DocumentAsync(id)).Rights.StatementVersion);
    }

    [Fact]
    public async Task AnotherUsersProject_IsA404_OnEveryRoute()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        // Another switched-on user: a switched-off one is refused (403) before the project is looked at, as on the web.
        s.ActAs(s.Admin);
        await s.Access().SetEnabledAsync(s.Admin.Id, true);

        Assert.IsType<NotFoundResult>(await Controller(s).Project(id, default));
        Assert.IsType<NotFoundResult>(await Controller(s).Rename(id, new("Mine now"), default));
        Assert.IsType<NotFoundResult>(await Controller(s).Preview(id, default));
        Assert.IsType<NotFoundResult>(await Controller(s).Versions(id, default));
        Assert.IsType<NotFoundResult>(await Controller(s).Delete(id, default));

        s.ActAs(s.Trainer);
        Assert.IsType<OkObjectResult>(await Controller(s).Project(id, default));
    }

    [Fact]
    public async Task TheOwner_SeesThePreviewAndNoVersions_AndDeletesTheProject()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        Assert.Equal("image/jpeg", Assert.IsType<PhysicalFileResult>(await Controller(s).Preview(id, default)).ContentType);
        Assert.Empty(Answer<List<DeviceTrainingVersion>>(await Controller(s).Versions(id, default)));

        Assert.IsType<NoContentResult>(await Controller(s).Delete(id, default));
        Assert.IsType<NotFoundResult>(await Controller(s).Project(id, default));
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task EditAgain_OnADraft_Is409()
    {
        using var h = new WallTestHarness();
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        var refused = Assert.IsType<ConflictObjectResult>(await Controller(s).EditAgain(id, default));
        Assert.Equal(MeWallTrainingController.NoLongerChangeable, Assert.IsType<ApiErrorResponse>(refused.Value).Message);
    }

    private static T Answer<T>(IActionResult result) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static DefaultHttpContext Multipart(byte[] photo)
    {
        const string boundary = "bwtest";
        var head = Encoding.UTF8.GetBytes(
            $"--{boundary}\r\nContent-Disposition: form-data; name=\"photo\"; filename=\"wall.jpg\"\r\nContent-Type: image/jpeg\r\n\r\n");
        var tail = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");
        var body = new MemoryStream([.. head, .. photo, .. tail]);
        var http = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() };
        http.Request.ContentType = $"multipart/form-data; boundary={boundary}";
        http.Request.ContentLength = body.Length;
        http.Request.Body = body;
        return http;
    }

    private static MeWallTrainingController Controller(TrainingScenario s, DefaultHttpContext? http = null) =>
        new(s.Access(), s.Projects(), s.Bundles(), NullLogger<MeWallTrainingController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = http ?? new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };
}
