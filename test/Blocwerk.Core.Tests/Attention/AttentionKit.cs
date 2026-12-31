// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Attention;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Attention;
using Blocwerk.Web.State;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Attention;

/// <summary>"Needs your attention" for one person, over the real services that own each entry.</summary>
internal static class AttentionKit
{
    public static AttentionService As(WallTestHarness h, User? who, IKioskContext? kiosk = null)
    {
        var current = Current(who);
        var gyms = GymKit.ServiceAs(h, who, kiosk: kiosk);
        var reports = new ContentReportService(
            h.DbContextFactory, current, Substitute.For<ICommentService>(), Substitute.For<IBetaVideoService>(),
            Substitute.For<IWallImageService>(), gyms, NullLogger<ContentReportService>.Instance, kiosk: kiosk);
        var joins = new WallAccessRequestService(
            h.DbContextFactory, current, PublicWallsSwitch.On, null, NullLogger<WallAccessRequestService>.Instance, kiosk);
        var gymRequests = new GymRequestService(
            h.DbContextFactory, current, new Blocwerk.Core.Configuration.BlocwerkSettings(), NullLogger<GymRequestService>.Instance, kiosk: kiosk);
        var claims = new GymClaimService(
            h.DbContextFactory, current, new GymHandOverService(h.DbContextFactory, current, gyms, null, kiosk),
            NullLogger<GymClaimService>.Instance, null, kiosk);
        var allowances = new WallAllowanceService(
            h.DbContextFactory, current, new WallCreationOptions(), NullLogger<WallAllowanceService>.Instance, null, kiosk);
        var gymReports = new GymReportService(
            h.DbContextFactory, current, Substitute.For<ICommentService>(), Substitute.For<IBetaVideoService>(),
            NullLogger<GymReportService>.Instance, kiosk);
        return new AttentionService(
            h.DbContextFactory, current, PublicWallsSwitch.On, reports, joins, gymRequests, claims, allowances, gyms, gymReports,
            Substitute.For<IWallRefreshService>(), kiosk);
    }

    /// <summary>The page's answering for one person; only the services a test answers through are real.</summary>
    public static AttentionAnswering Answering(WallTestHarness h, User who)
    {
        var current = Current(who);
        return new AttentionAnswering(
            new WallAccessRequestService(h.DbContextFactory, current, PublicWallsSwitch.On, null, NullLogger<WallAccessRequestService>.Instance, null),
            Substitute.For<IGymRequestService>(),
            Substitute.For<IWallAllowanceService>(),
            new GradeVoteService(h.DbContextFactory, current, NullLogger.Instance),
            GymKit.ServiceAs(h, who),
            NullLogger<AttentionAnswering>.Instance);
    }

    public static AttentionCountState Count(
        IAttentionService waiting, User who, AttentionCountCache cache, IKioskContext? kiosk = null) =>
        new(waiting, Current(who), cache, NullLogger<AttentionCountState>.Instance, kiosk);

    public static async Task<AttentionKind[]> KindsAsync(WallTestHarness h, User who)
    {
        var service = As(h, who);
        var list = await service.ListAsync();

        // The count on every page and the list on the page never differ.
        Assert.Equal(list.Count, await service.CountAsync());
        return [.. list.Entries.Select(e => e.Kind)];
    }

    private static ICurrentUserService Current(User? who)
    {
        var current = Substitute.For<ICurrentUserService>();
        if (who is null)
        {
            current.GetCurrentUserAsync().Returns<User>(_ => throw new UnauthorizedAccessException("Not signed in"));
        }
        else
        {
            current.GetCurrentUserAsync().Returns(who);
        }

        return current;
    }
}
