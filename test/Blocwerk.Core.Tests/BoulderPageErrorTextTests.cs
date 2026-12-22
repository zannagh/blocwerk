// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>What the boulder page says when publishing a draft fails: a refusal as it is, anything else without its text.</summary>
public class BoulderPageErrorTextTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    public static TheoryData<Exception, string> Failures => new()
    {
        { new UserFacingException("Only a setter can publish"), "Could not publish the boulder: Only a setter can publish" },
        { new InvalidOperationException("relation Boulders"), "Could not publish the boulder. Reload the page and try again." },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AFailedPublish_IsSaid_WithoutInternals(Exception error, string expected)
    {
        var boulders = Substitute.For<IBoulderService>();
        boulders.PublishBoulderAsync(default).ThrowsAsyncForAnyArgs(error);
        var page = new BoulderDetail();
        typeof(BoulderDetail).GetProperty("BoulderService", Hidden)!.SetValue(page, boulders);
        typeof(BoulderDetail).GetProperty("Logger", Hidden)!.SetValue(page, NullLogger<BoulderDetail>.Instance);

        await (Task)typeof(BoulderDetail).GetMethod("PublishDraft", Hidden)!.Invoke(page, null)!;

        Assert.Equal(expected, typeof(BoulderDetail).GetField("_publishError", Hidden)!.GetValue(page));
    }
}
