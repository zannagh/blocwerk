// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Grades;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Which grade the discussion card names: the gym's level to whoever sees levels, else the plain one.</summary>
public sealed class LevelDiscussionCardTests
{
    [Theory]
    [InlineData(true, true, "Open \u00b7 level 5")]
    [InlineData(false, true, "Open \u00b7 6B")] // chose Font or V
    [InlineData(true, false, "Open \u00b7 6B")] // a wall, or the gym's levels are off
    public async Task AnOpenRound_NamesTheLevel_OnlyToWhoSeesLevels(bool seesLevels, bool hasLevel, string expected)
    {
        var html = await RenderAsync(seesLevels, hasLevel, setGrade: "6B", settledOn: null);

        Assert.Contains($">{expected}<", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "6C", "Grade settled: level 5")]
    [InlineData(true, "6B", "Grade settled")] // graded anew since then
    [InlineData(false, "6C", "Grade settled: 6C")]
    [InlineData(false, "6B", "Grade settled: 6B")]
    public async Task AClosedRound_NamesTheLevel_WhileItsGradeStands(bool seesLevels, string settledOn, string expected)
    {
        var html = await RenderAsync(seesLevels, hasLevel: true, setGrade: "6C", settledOn);

        Assert.Contains($"<b>{expected}</b>", html, StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(bool seesLevels, bool hasLevel, string setGrade, string? settledOn)
    {
        var boulderId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var thread = new GradeDisputeThread(1, settledOn is null, "6B", now, settledOn is null ? null : now, settledOn, 0, false, []);
        var threads = Substitute.For<IGradeDisputeThreadService>();
        threads.GetAsync(boulderId, 1, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(thread);
        var levels = hasLevel ? new GradeLevelVotes(new GradeLevelName(Guid.NewGuid(), "5"), [], null, null, null, []) : null;
        var block = new GradeVoteBlock(1, setGrade, setGrade, settledOn is null, [], null, null, null, null, false, false, Levels: levels);
        await using var services = new ServiceCollection()
            .AddSingleton(threads)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(GradeDiscussion.BoulderId)] = boulderId,
            [nameof(GradeDiscussion.Blocks)] = new[] { block },
            [nameof(GradeDiscussion.SeesLevels)] = seesLevels,
        });
        return WebUtility.HtmlDecode(await renderer.Dispatcher.InvokeAsync(
            async () => (await renderer.RenderComponentAsync<GradeDiscussion>(parameters)).ToHtmlString()));
    }
}
