// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Gyms;
using Blocwerk.Web.Controllers;
using static Blocwerk.Core.Tests.Gyms.DeviceSectionBoulderKit;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real database, which keeps a time to the microsecond: the app undoes a reset with the time it read.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresDeviceUndoResetTests
{
    [PostgresFact]
    public async Task TheTimeTheReadAnswered_FindsTheReset()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        var team = new DeviceSectionWriteKit(h, w.Moderator);
        Ok<object>(await team.Manage.Reset(w.GymId, w.SectionId));
        var read = Ok<DeviceSectionBoulders>(await team.Reads.Boulders(w.GymId, w.SectionId));
        var sent = JsonSerializer.Serialize(new { at = read.LastReset!.At }, JsonSerializerOptions.Web);
        var body = JsonSerializer.Deserialize<DeviceSectionUndoResetRequest>(sent, JsonSerializerOptions.Web);

        Assert.Equal(new SectionBringBack(1, 0), Ok<SectionBringBack>(await team.Manage.UndoReset(w.GymId, w.SectionId, body)));
    }
}
