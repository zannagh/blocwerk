// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The session rating on <see cref="ActivityListRow"/>: stars named for a screen reader, nothing when unrated.</summary>
public sealed class ActivityListRowTests
{
    [Theory]
    [InlineData(1, "width: 20%")]
    [InlineData(4, "width: 80%")]
    [InlineData(5, "width: 100%")]
    public async Task ARatedActivity_ShowsItsStars_ReadAsOnePhrase(int rating, string fill)
    {
        var html = await RenderAsync(rating, effort: null);

        Assert.Contains($"class=\"activity-rating\" role=\"img\" aria-label=\"Rated {rating} of 5\"", html);
        Assert.Contains("star-rating readonly small", html);
        Assert.Contains(fill, html);
        Assert.DoesNotContain("activity-effort", html);
    }

    [Fact]
    public async Task EffortAndRating_ShareOneLine()
    {
        var html = await RenderAsync(rating: 3, effort: 6);

        var marks = html.IndexOf("activity-marks", StringComparison.Ordinal);
        var effort = html.IndexOf("activity-effort", StringComparison.Ordinal);
        var stars = html.IndexOf("activity-rating", StringComparison.Ordinal);
        Assert.True(marks >= 0 && marks < effort && effort < stars);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(6)]
    public async Task AnUnratedActivity_ShowsNoStars(int? effort)
    {
        var html = await RenderAsync(rating: null, effort);

        Assert.DoesNotContain("activity-rating", html);
        Assert.DoesNotContain("star-rating", html);
        Assert.DoesNotContain("Rated", html);
        Assert.Equal(effort is not null, html.Contains("activity-marks", StringComparison.Ordinal));
    }

    private static async Task<string> RenderAsync(int? rating, int? effort)
    {
        await using var services = new ServiceCollection().AddSingleton(Substitute.For<IJSRuntime>()).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var activity = new ActivitySummary(
            Guid.NewGuid(),
            new DateOnly(2026, 12, 1),
            new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero),
            DurationMinutes: 60,
            BoulderCount: 2,
            HangboardCount: 0,
            PullupCount: 0,
            WallName: "Attic",
            GymName: null,
            Effort: effort,
            SessionRating: rating);
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ActivityListRow.Activity)] = activity,
            [nameof(ActivityListRow.DateText)] = "Dec 1",
            [nameof(ActivityListRow.DurationText)] = "1 h",
            [nameof(ActivityListRow.OnDelete)] = default(EventCallback<Guid>),
        };
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ActivityListRow>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }
}
