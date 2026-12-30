// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A save on the gym's settings page takes back nothing that somebody else stored while the page was open.</summary>
public sealed class GymSettingsSaveTests
{
    [Fact]
    public async Task AnUntouchedField_KeepsWhatAnotherAdminStored()
    {
        using var h = new WallTestHarness();
        var (gymId, page) = await OpenAsync(h);
        await MoveAsync(h, gymId, "Augsburg");

        page.Name = "New name";
        await page.SaveAsync();

        Assert.Equal(("New name", "Augsburg"), await StoredAsync(h, gymId));
        Assert.Equal("Augsburg", page.Address);
    }

    [Fact]
    public async Task AFieldChangedByBoth_IsNotOverwritten()
    {
        using var h = new WallTestHarness();
        var (gymId, page) = await OpenAsync(h);
        var name = page.Name;
        await MoveAsync(h, gymId, "Augsburg");

        page.Address = "Ulm";
        await page.SaveAsync();

        Assert.Equal((name, "Augsburg"), await StoredAsync(h, gymId));
        Assert.Equal("Augsburg", page.Address);
    }

    private static async Task<(Guid GymId, GymSettings Page)> OpenAsync(WallTestHarness h)
    {
        var (gymId, owner) = await GymKit.GymAsync(h);
        Dictionary<string, object?> route = new() { [nameof(GymSettings.GymId)] = gymId };
        var kit = await GymPageKit.RenderAsync<GymSettings>(h, owner, $"gyms/{gymId}/settings", route);
        return (gymId, kit.The<GymSettings>());
    }

    private static async Task MoveAsync(WallTestHarness h, Guid gymId, string address)
    {
        await using var db = h.CreateContext();
        await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.Address, address));
    }

    private static async Task<(string Name, string Address)> StoredAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        var gym = await db.Gyms.IgnoreQueryFilters().AsNoTracking().SingleAsync(g => g.Id == gymId);
        return (gym.Name, gym.Address);
    }
}
