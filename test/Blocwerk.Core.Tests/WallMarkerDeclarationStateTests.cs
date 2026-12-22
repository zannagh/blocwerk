// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>What the marker question of an update says when its answer cannot be saved: never an id or an internal text.</summary>
public class WallMarkerDeclarationStateTests
{
    private static readonly Guid WallId = Guid.NewGuid();

    public static TheoryData<Exception, string> Failures => new()
    {
        { new UnauthorizedAccessException($"User {WallId} is no admin"), ": you are not allowed to do this, or you are signed out." },
        { new TimeoutException("relation Walls"), ". Try again." },
        { new ArgumentOutOfRangeException("markerSizeMm", "x"), ": the size must be between 0 and " },
        { new UserFacingException("Not now"), ": Not now" },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AFailedSave_IsSaid_WithoutInternals(Exception error, string expected)
    {
        var glyphs = Substitute.For<IWallGlyphService>();
        glyphs.GetGlyphSettingsAsync(WallId).Returns(new WallGlyphSettings(false, null));
        glyphs.SetGlyphSettingsAsync(default, default, default).ThrowsAsyncForAnyArgs(error);
        var state = new WallMarkerDeclarationState();
        await state.LoadAsync(glyphs, WallId, NullLogger.Instance);
        state.Enabled = true;

        var text = await state.ApplyAsync(glyphs, WallId, NullLogger.Instance);

        Assert.StartsWith("Could not save the marker setting" + expected, text);
        Assert.DoesNotContain(WallId.ToString(), text);
        Assert.DoesNotContain("Parameter", text);
    }
}
