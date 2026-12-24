// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The companion app's routes that change a gym's sections and boulders, as one person calls them.</summary>
internal sealed class DeviceSectionWriteKit
{
    public DeviceSectionWriteKit(WallTestHarness h, User who)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        var boulders = SectionBoulderServiceTests.BouldersAs(h, who);
        Sections = SectionKit.SectionsAs(h, who);
        Gyms = GymKit.ServiceAs(h, who);
        Reads = new DeviceGymSectionsController(Gyms, boulders, new GradeDisputeReader(h.DbContextFactory, current));
        Manage = new DeviceGymSectionWritesController(Sections, boulders);
        Adds = new DeviceGymBoulderAddController(boulders, current, new DeviceWriteReceiptService(h.DbContextFactory));
        Changes = new DeviceGymBoulderWritesController(boulders);
    }

    public Blocwerk.Core.Gyms.GymService Gyms { get; }

    public Blocwerk.Core.Gyms.GymSectionService Sections { get; }

    public DeviceGymSectionsController Reads { get; }

    public DeviceGymSectionWritesController Manage { get; }

    public DeviceGymBoulderAddController Adds { get; }

    public DeviceGymBoulderWritesController Changes { get; }

    public static DeviceSectionBoulderRequest Sent(string? grade = "6A", string? color = "red", Guid? key = null) =>
        new(key, grade, color, null, null, null);

    public static async Task ClimbersAddAsync(WallTestHarness h, SectionWorld w)
    {
        await using var db = h.CreateContext();
        await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
    }

    public Task<IActionResult> AddAsync(SectionWorld w, DeviceSectionBoulderRequest? body = null) =>
        Adds.Add(w.GymId, w.SectionId, body ?? Sent());

    /// <summary>Every write route, by name, with the section and boulder of the world under <paramref name="gymId"/>.</summary>
    public Dictionary<string, Func<Task<IActionResult>>> Writes(SectionWorld w, Guid gymId) => new()
    {
        ["add boulder"] = () => Adds.Add(gymId, w.SectionId, Sent()),
        ["edit"] = () => Changes.Edit(gymId, w.BoulderId, Sent(null)),
        ["archive"] = () => Changes.Archive(gymId, w.BoulderId),
        ["bring back"] = () => Changes.BringBack(gymId, w.BoulderId),
        ["bring back all"] = () => Changes.BringBackAll(gymId, w.BoulderId),
        ["rename"] = () => Manage.Rename(gymId, w.SectionId, new DeviceSectionNameRequest("Slab")),
        ["close"] = () => Manage.Close(gymId, w.SectionId),
        ["open"] = () => Manage.Open(gymId, w.SectionId),
        ["reset"] = () => Manage.Reset(gymId, w.SectionId),
        ["undo"] = () => Manage.UndoReset(gymId, w.SectionId, new DeviceSectionUndoResetRequest(DateTimeOffset.UtcNow)),
    };
}
