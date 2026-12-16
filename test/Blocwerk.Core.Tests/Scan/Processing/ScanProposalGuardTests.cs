// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// What keeps a scan's proposal from being confirmed wrongly: a model another upload activated meanwhile is not retired,
/// a confirmed scan is never left queued without a job, the body takes no unknown members, two decisions at once end in
/// one winner, and the routes answer 403 to a member without the role and 404 to anyone else.
/// </summary>
public sealed class ScanProposalGuardTests : IDisposable
{
    private static readonly CancellationToken None = CancellationToken.None;

    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-guard", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task AModelActivatedInsideTheSwap_IsNotRetired_AndTheProposalStaysInactive()
    {
        using var h = new WallTestHarness();
        using var s = await ProposeAsync(h);
        await ScanCreateProposalTests.SetModelActiveAsync(h, s.Wall.ModelId, true);
        await using var db = h.CreateContext();
        var proposed = await db.WallGeometryModels.IgnoreQueryFilters().SingleAsync(m => m.WallId == s.Wall.WallId && m.Source.StartsWith("scan job "));

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => WallGlyphService.SwapActiveModelAsync(
            db, s.Wall.WallId, WallGeometryDocument.Parse(proposed.Json), proposed.Id, () => proposed.IsActive = true, ScanResultImporter.GotAModelRefusal));

        await using var check = h.CreateContext();
        var active = await check.WallGeometryModels.IgnoreQueryFilters().Where(m => m.WallId == s.Wall.WallId && m.IsActive).Select(m => m.Id).ToListAsync();
        Assert.Equal(ScanResultImporter.GotAModelRefusal, refused.Message);
        Assert.Equal([s.Wall.ModelId], active);
    }

    [Fact]
    public async Task ActivatingTheProposal_MarksTheScanImporting_NotQueued()
    {
        using var h = new WallTestHarness();
        using var s = await ProposeAsync(h);
        await using var db = h.CreateContext();

        await WallScanProcessService.ActivateProposalAsync(db, s.Wall.WallId, s.ScanId, new ScanModelConfirmation(null, null), None);

        var capture = await s.CaptureAsync();
        Assert.Equal((WallCaptureStatus.Importing, ScanResultImporter.ImportingStage), (capture.Status, capture.Stage));
        ScanImportsWaiting.Remove(s.ScanId);
    }

    [Theory]
    [InlineData("""{"angle": 30}""")]
    [InlineData("""{"angleDeg": 30, "keep": ["u0"]}""")]
    public void ABodyWithAnUnknownMember_IsNotReadAsAConfirmation(string body)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ScanModelConfirmation>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(30, JsonSerializer.Deserialize<ScanModelConfirmation>("""{"angleDeg": 30}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AngleDeg);
    }

    [Fact]
    public async Task TwoConfirmationsAtOnce_ImportOnce_AndTheOtherIs409()
    {
        using var h = new WallTestHarness();
        using var s = await ProposeAsync(h);

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            Settle(async () => (await s.Service.ConfirmProposalAsync(s.Wall.WallId, s.ScanId, new ScanModelConfirmation(null, null), None)).Status)));

        AssertOneWinner(results);
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.WallGeometryModels.IgnoreQueryFilters().CountAsync(m => m.WallId == s.Wall.WallId && m.IsActive));
    }

    [Fact]
    public async Task AConfirmationAndADiscardAtOnce_OneWins_TheOtherIs409_AndTheStateIsConsistent()
    {
        using var h = new WallTestHarness();
        using var s = await ProposeAsync(h);

        var results = await Task.WhenAll(
            Settle(async () => (await s.Service.ConfirmProposalAsync(s.Wall.WallId, s.ScanId, new ScanModelConfirmation(null, null), None)).Status),
            Settle(async () =>
            {
                await s.Service.DiscardProposalAsync(s.Wall.WallId, s.ScanId, None);
                return WallCaptureStatus.ProcessingFailed;
            }));

        AssertOneWinner(results);
        await using var db = h.CreateContext();
        var active = await db.WallGeometryModels.IgnoreQueryFilters().CountAsync(m => m.WallId == s.Wall.WallId && m.IsActive);
        var expected = results.Single(r => r.Error is null).Value;
        Assert.Equal((expected, expected == WallCaptureStatus.Imported ? 1 : 0), ((await s.CaptureAsync()).Status, active));
    }

    [Theory]
    [InlineData(WallRole.Moderator, 403)]
    [InlineData(WallRole.Guest, 403)]
    [InlineData(null, 404)]
    public async Task TheThreeRoutes_AnswerAMemberWithoutTheRole403_AndAnyoneElse404(WallRole? role, int status)
    {
        using var h = new WallTestHarness();
        using var s = await ProposeAsync(h);
        h.ActingUser = await OutsiderAsync(h, role is { } r ? (s.Wall.WallId, r) : null);
        var app = Controller(s);

        var answers = new[]
        {
            await app.Get(s.Wall.WallId, s.ScanId, None),
            await app.Confirm(s.Wall.WallId, s.ScanId, null, None),
            await app.Discard(s.Wall.WallId, s.ScanId, None),
        };

        Assert.All(answers, a => Assert.Equal(status, (a as ObjectResult)?.StatusCode ?? (a as NotFoundResult)?.StatusCode));
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.CaptureAsync()).Status);
    }

    private static void AssertOneWinner(Outcome[] results)
    {
        Assert.Single(results, r => r.Error is null);
        var lost = Assert.IsType<ScanUploadException>(results.Single(r => r.Error is not null).Error);
        Assert.Equal(StatusCodes.Status409Conflict, lost.StatusCode);
    }

    private static async Task<Outcome> Settle(Func<Task<WallCaptureStatus>> call)
    {
        try
        {
            return new Outcome(await call(), null);
        }
        catch (Exception ex)
        {
            return new Outcome(null, ex);
        }
    }

    private static async Task<User> OutsiderAsync(WallTestHarness h, (Guid WallId, WallRole Role)? member)
    {
        await using var db = h.CreateContext();
        var user = new User { Identifier = "outsider@test", DisplayName = "Outsider", Role = IdentityRole.User };
        db.Users.Add(user);
        if (member is { } m)
        {
            db.WallMembers.Add(new WallMember { WallId = m.WallId, UserId = user.Id, Role = m.Role });
        }

        await db.SaveChangesAsync();
        return user;
    }

    private static DeviceScanProposalController Controller(ScanImportScenario s) =>
        new(s.Harness.DbContextFactory, s.Harness.CurrentUser, s.Service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };

    /// <summary>A scan on a wall without a model whose create result is uploaded: its proposal waits.</summary>
    private async Task<ScanImportScenario> ProposeAsync(WallTestHarness h)
    {
        var s = await ScanImportScenario.CreateAsync(h, start: false);
        await ScanCreateProposalTests.SetModelActiveAsync(h, s.Wall.ModelId, false);
        await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);
        var zip = ScanResultZip.Pipeline(new ScanJobFiles(s.Files).Read(await s.JobAsync()));
        await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, File.OpenRead(zip.Write(Path.Combine(dir, $"{Guid.NewGuid():N}.zip"))), None);
        return s;
    }

    private sealed record Outcome(WallCaptureStatus? Value, Exception? Error);
}
