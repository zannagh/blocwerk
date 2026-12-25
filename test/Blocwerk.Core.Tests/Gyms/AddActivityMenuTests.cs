// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Sessions;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The + of the Activity page has the app's order: the session first, the trainings after a line, ending it last.</summary>
public sealed class AddActivityMenuTests
{
    [Theory]
    [InlineData(false, false, "Start session, Log by grade, Log a past session, -, Hangboard, Pull-ups")]
    [InlineData(true, false, "Go to session, Log by grade, Log a past session, -, Hangboard, Pull-ups, -, End session")]
    [InlineData(false, true, "Start session, -, Hangboard, Pull-ups")]
    [InlineData(true, true, "Go to session, -, Hangboard, Pull-ups, -, End session")]
    public async Task TheSessionComesFirst_AndEndingItLast(bool hasSession, bool isKiosk, string order)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        var html = await renderer.RenderAsync<AddActivityMenu>(new Dictionary<string, object?>
        {
            [nameof(AddActivityMenu.HasSession)] = hasSession,
            [nameof(AddActivityMenu.IsKiosk)] = isKiosk,
        });

        var shown = Regex.Matches(html, "class=\"dropdown-item[^\"]*\"[^>]*>([^<]+)<|role=\"separator\"")
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : "-");
        Assert.Equal(order, string.Join(", ", shown));
    }
}
