// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests;

public sealed class InitialPhotoAccessTests
{
    [Theory]
    [InlineData(true, null, null, false, null, true, true)]
    [InlineData(false, WallRole.Admin, null, false, null, true, true)]
    [InlineData(false, null, GymRole.Admin, false, null, true, true)]
    [InlineData(false, WallRole.Member, null, false, null, true, false)]
    [InlineData(false, null, null, false, null, false, false)]
    [InlineData(false, WallRole.Guest, null, false, null, false, false)]
    [InlineData(true, null, null, true, null, true, false)]
    [InlineData(true, null, null, false, "share", false, false)]
    public void StatusAndRetryFollowEffectiveRole(bool owner, WallRole? member, GymRole? gym, bool kiosk,
        string? share, bool visible, bool retry)
    {
        var role = GymWallAccess.Effective(member, gym);
        var access = typeof(InitialPhotoStatus).GetMethod("Access",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(access);
        Assert.Equal((visible, retry), access.Invoke(null, [owner || role.HasValue, role == WallRole.Guest,
            owner || role == WallRole.Admin, kiosk, share]));
    }
}
