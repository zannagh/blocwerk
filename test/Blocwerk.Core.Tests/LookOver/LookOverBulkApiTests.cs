// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Authorization;
using Blocwerk.Authentication.Handlers;
using Blocwerk.Core.Enums;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Tests.Automation;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.LookOver.LookOverFixture;

namespace Blocwerk.Core.Tests.LookOver;

/// <summary>
/// The look-over page's group actions over the machine API (<c>settle</c>, <c>keep-unchanged</c>, <c>remove-unused</c>,
/// <c>add-detections</c>) and the panel photo's size: the key of the other look-over routes (a personal key with write
/// access, which a linked device key is), and whoever may look over the wall, decided by the service.
/// </summary>
public class LookOverBulkApiTests
{
    [Theory]
    [MemberData(nameof(AutomationApiFixture.KeyNames), MemberType = typeof(AutomationApiFixture))]
    public async Task OnlyAPersonalWriteKey_ReachesTheService(string keyName)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Substitute.For<IWallLookOverService>();
        service.GetStateAsync(h.WallId).Returns(new WallLookOverState(true, DateTimeOffset.UtcNow, 3, 2, 5, null, null, true));
        service.GetPanelPhotoSizeAsync(h.WallId, Arg.Any<Guid>()).Returns((640, 480));
        var api = Api(h, service).As(AutomationApiFixture.Key(keyName, h.WallId));
        var ids = new LookOverBulkRequest([Guid.NewGuid()], LookOverFindingKind.UnsureMatch);

        var statuses = new[]
        {
            await api.Settle(h.WallId, ids),
            await api.KeepUnchanged(h.WallId, ids),
            await api.RemoveUnused(h.WallId, ids),
            await api.AddDetections(h.WallId, ids),
            await api.PanelSize(h.WallId, Guid.NewGuid()),
        }.Select(AutomationApiFixture.Status);

        var expected = keyName == "personal write" ? StatusCodes.Status200OK : StatusCodes.Status403Forbidden;
        Assert.All(statuses, s => Assert.Equal(expected, s));
        if (expected == StatusCodes.Status403Forbidden)
        {
            Assert.Empty(service.ReceivedCalls());
        }
    }

    [Fact]
    public void ThePolicy_IsTheOtherLookOverRoutes()
    {
        var authorize = typeof(WallLookOverBulkApiController).GetCustomAttribute<AuthorizeAttribute>()!;
        Assert.Equal((BlocwerkPolicies.HumanOrUserApiKey, ApiKeyAuthenticationHandler.SchemeName), (authorize.Policy, authorize.AuthenticationSchemes));
        Assert.True(DeviceKeyTestPrincipals.Device().IsWritablePersonalKey());
    }

    [Fact]
    public async Task TheOwnersDeviceKey_SettlesTheUnsureMatches_AsThePageDoes()
    {
        using var h = new WallTestHarness();
        var w = await ApplyAsync(h, targetDetected: true, score: 0.4);
        var ids = await OpenIdsAsync(h, w.WallId, LookOverFindingKind.UnsureMatch);
        var api = Api(h, Service(h)).As(DeviceKeyTestPrincipals.Device());

        var answered = Value<LookOverBulkAnswered>(await api.Settle(w.WallId, new LookOverBulkRequest(ids, LookOverFindingKind.UnsureMatch)));

        Assert.Equal((1, 1), (answered.Result.Settled, answered.Result.Asked));
        Assert.Equal(0, answered.State.OpenFindings);
        Assert.Equal(LookOverFindingStatus.Settled, (await FindingAsync(h, w.WallId)).Status);
    }

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Guest)]
    public async Task AKeyWhoseOwnerMayNotLookOver_IsRefused_AndNothingChanges(WallRole role)
    {
        using var h = new WallTestHarness();
        var w = await ApplyAsync(h, targetDetected: true, score: 0.4);
        var ids = await OpenIdsAsync(h, w.WallId, LookOverFindingKind.UnsureMatch);
        h.ActingUser = await AddMemberAsync(h, w.WallId, role);
        var api = Api(h, Service(h)).As(DeviceKeyTestPrincipals.Device());

        Assert.Equal(StatusCodes.Status403Forbidden, AutomationApiFixture.Status(await api.Settle(w.WallId, new LookOverBulkRequest(ids, LookOverFindingKind.UnsureMatch))));
        Assert.Equal(StatusCodes.Status403Forbidden, AutomationApiFixture.Status(await api.PanelSize(w.WallId, Guid.NewGuid())));
        Assert.Equal(LookOverFindingStatus.Open, (await FindingAsync(h, w.WallId)).Status);
    }

    [Fact]
    public async Task AnotherAccount_IsRefused()
    {
        using var h = new WallTestHarness();
        var w = await ApplyAsync(h, targetDetected: true, score: 0.4);
        var ids = await OpenIdsAsync(h, w.WallId, LookOverFindingKind.UnsureMatch);
        h.ActingUser = await AddMemberAsync(h, await AddOtherWallAsync(h), WallRole.Admin);
        var api = Api(h, Service(h)).As(DeviceKeyTestPrincipals.Device());

        Assert.Equal(StatusCodes.Status403Forbidden, AutomationApiFixture.Status(await api.KeepUnchanged(w.WallId, new LookOverBulkRequest(ids))));
        Assert.Equal(LookOverFindingStatus.Open, (await FindingAsync(h, w.WallId)).Status);
    }

    [Fact]
    public async Task ABodyWithoutIdsOrWithAnotherKind_Is400()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Substitute.For<IWallLookOverService>();
        var api = Api(h, service).As(DeviceKeyTestPrincipals.Device());

        Assert.Equal(400, AutomationApiFixture.Status(await api.KeepUnchanged(h.WallId, null)));
        Assert.Equal(400, AutomationApiFixture.Status(await api.RemoveUnused(h.WallId, new LookOverBulkRequest([]))));
        Assert.Equal(400, AutomationApiFixture.Status(await api.Settle(h.WallId, new LookOverBulkRequest([Guid.NewGuid()]))));
        Assert.Equal(400, AutomationApiFixture.Status(await api.Settle(h.WallId, new LookOverBulkRequest([Guid.NewGuid()], LookOverFindingKind.NotFound))));
        Assert.Empty(service.ReceivedCalls());
    }

    [Fact]
    public async Task Settle_TakesEveryKindThePageSettlesAllOf_AndNoOther()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Substitute.For<IWallLookOverService>();
        service.GetStateAsync(h.WallId).Returns(new WallLookOverState(true, DateTimeOffset.UtcNow, 3, 2, 5, null, null, true));
        var api = Api(h, service).As(DeviceKeyTestPrincipals.Device());

        foreach (var kind in Enum.GetValues<LookOverFindingKind>())
        {
            var status = AutomationApiFixture.Status(await api.Settle(h.WallId, new LookOverBulkRequest([Guid.NewGuid()], kind)));

            Assert.Equal((kind, LookOverRules.CanSettleAll(kind) ? 200 : 400), (kind, status));
        }
    }

    [Fact]
    public async Task ThePanelSize_IsThePhotos_Or404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var service = Substitute.For<IWallLookOverService>();
        service.GetStateAsync(h.WallId).Returns(new WallLookOverState(true, DateTimeOffset.UtcNow, 3, 2, 5, null, null, true));
        var panel = Guid.NewGuid();
        service.GetPanelPhotoSizeAsync(h.WallId, panel).Returns((4032, 3024));
        var api = Api(h, service).As(DeviceKeyTestPrincipals.Device());

        Assert.Equal(new LookOverPanelSize(4032, 3024), Value<LookOverPanelSize>(await api.PanelSize(h.WallId, panel)));
        Assert.Equal(404, AutomationApiFixture.Status(await api.PanelSize(h.WallId, Guid.NewGuid())));
    }

    private static WallLookOverBulkApiController Api(WallTestHarness h, IWallLookOverService service) =>
        new(service, AutomationApiFixture.Audit(h, AutomationApiFixture.Journal(h)), NullLogger<WallLookOverBulkApiController>.Instance);

    private static T Value<T>(IActionResult result) => Assert.IsType<T>(Assert.IsAssignableFrom<ObjectResult>(result).Value);
}
