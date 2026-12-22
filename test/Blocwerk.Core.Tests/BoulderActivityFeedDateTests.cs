// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The climb date in a rendered row of <see cref="BoulderActivityFeed"/>.</summary>
public sealed class BoulderActivityFeedDateTests
{
    private static readonly DateTimeOffset Climbed = new(2026, 12, 2, 0, 15, 0, TimeSpan.Zero);

    [Fact]
    public async Task APickedDay_IsPlainText_ThatNoViewersZoneCanShift()
    {
        var html = await RenderAsync(wallClock: true, loggedAt: Climbed.AddDays(8));

        Assert.Contains("(climbed Dec 2, 2026)", html);
        Assert.DoesNotContain("data-bw-fmt=\"date\"", html);
    }

    [Fact]
    public async Task ALateTap_IsAMoment_ThatTheViewersBrowserTurnsIntoItsDay()
    {
        var html = await RenderAsync(wallClock: false, loggedAt: Climbed.AddHours(7));

        Assert.Matches("\\(climbed <time datetime=\"2026-12-02T00:15:00[^\"]*\" data-bw-fmt=\"date\">Dec 2, 2026</time>\\)", html);
    }

    [Fact]
    public async Task ATapLoggedRightAway_ShowsNoSecondDate() =>
        Assert.DoesNotContain("(climbed", await RenderAsync(wallClock: false, loggedAt: Climbed.AddSeconds(2)));

    [Theory]
    [InlineData(null, " sent this<")]
    [InlineData(1, " sent this, 1 lap<")]
    [InlineData(3, " sent this, 3 laps<")]
    public async Task ACircuitsClimb_SaysItsLaps_WhenStated(int? laps, string expected)
    {
        var html = await RenderAsync(wallClock: false, loggedAt: Climbed.AddSeconds(2), laps);

        Assert.Contains(expected, html.Replace(" <", "<", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(bool wallClock, DateTimeOffset loggedAt, int? laps = null)
    {
        var entry = new ActivityLogEntry
        {
            Id = Guid.NewGuid(),
            Type = ActivityType.AttemptLogged,
            Details = nameof(AttemptType.Send),
            Timestamp = loggedAt,
            Attempt = new Attempt { Timestamp = Climbed, TimeIsWallClock = wallClock, Laps = laps },
        };
        var activity = Substitute.For<IActivityLogService>();
        activity.GetBoulderActivityAsync(Arg.Any<Guid>()).ReturnsForAnyArgs((new List<ActivityLogEntry> { entry }, 1));
        await using var circuit = new CircuitCacheFixture();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(activity)
            .AddSingleton(circuit.Cache)
            .AddSingleton(Substitute.For<IJSRuntime>())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(BoulderActivityFeed.BoulderId)] = Guid.NewGuid(),
        });
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<BoulderActivityFeed>(parameters)).ToHtmlString());

        // As a browser shows it: any run of whitespace is one space.
        return Regex.Replace(html, "\\s+", " ");
    }
}
