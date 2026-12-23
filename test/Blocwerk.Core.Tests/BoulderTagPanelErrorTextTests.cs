// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>What a boulder's hold types and styles say when a tap is not saved: our own sentences as they are, never a database's.</summary>
public class BoulderTagPanelErrorTextTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private readonly IBoulderService boulders = Substitute.For<IBoulderService>();

    public static TheoryData<Exception, string> HoldTypeFailures => new()
    {
        { new UserFacingException(BoulderService.HoldTypeNotAllowedMessage), BoulderService.HoldTypeNotAllowedMessage },
        { new GuestReadOnlyException(), new GuestReadOnlyException().Message },
        { new UnauthorizedAccessException("user 7"), "Your session has ended. Sign in again to change the hold types." },
        { new InvalidOperationException("relation Boulders"), "The hold types could not be saved. Try again." },
    };

    public static TheoryData<Exception, string> StyleFailures => new()
    {
        { new UserFacingException(BoulderService.StylesNotAllowedMessage), BoulderService.StylesNotAllowedMessage },
        { new GuestReadOnlyException(), new GuestReadOnlyException().Message },
        { new UnauthorizedAccessException("user 7"), "Your session has ended. Sign in again to change the styles." },
        { new InvalidOperationException("relation Boulders"), "The styles could not be saved. Try again." },
    };

    [Theory]
    [MemberData(nameof(HoldTypeFailures))]
    public async Task HoldTypes(Exception error, string expected)
    {
        boulders.SetBoulderHoldTypesAsync(default, default).ThrowsAsyncForAnyArgs(error);

        Assert.Equal(expected, await TapAsync(new BoulderHoldTypePanel { Boulder = new Boulder { Name = "Slab" } }, NullLogger<BoulderHoldTypePanel>.Instance, BoulderHoldType.Jug));
    }

    [Theory]
    [MemberData(nameof(StyleFailures))]
    public async Task Styles(Exception error, string expected)
    {
        boulders.SetBoulderStyleAsync(default, default, default).ThrowsAsyncForAnyArgs(error);

        Assert.Equal(expected, await TapAsync(new BoulderStylesPanel { Boulder = new Boulder { Name = "Slab" } }, NullLogger<BoulderStylesPanel>.Instance, BoulderStyle.Power));
    }

    private async Task<string?> TapAsync<TPanel, TTag>(TPanel panel, object logger, TTag next)
        where TPanel : class
    {
        typeof(TPanel).GetProperty("BoulderService", Hidden)!.SetValue(panel, boulders);
        typeof(TPanel).GetProperty("Logger", Hidden)!.SetValue(panel, logger);
        await (Task)typeof(TPanel).GetMethod("SetAsync", Hidden)!.Invoke(panel, [next])!;
        return (string?)typeof(TPanel).GetField("error", Hidden)!.GetValue(panel);
    }
}
