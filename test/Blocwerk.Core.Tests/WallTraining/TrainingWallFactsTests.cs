// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Walls;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>
/// What the owner reads beside the wall's switch. That the app is answered the same is in
/// <see cref="DeviceWallTrainingControllerTests"/>.
/// </summary>
public sealed class TrainingWallFactsTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task TheWebsitesCard_ShowsEveryLine()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.SeedPanelsAsync();
        await using var services = new ServiceCollection()
            .AddSingleton<ITrainingWallConsentService>(s.Consents())
            .AddSingleton<ITrainingAccessService>(s.Access())
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var parameters = ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(TrainingWallConsentCard.WallId)] = h.WallId });
            return (await renderer.RenderComponentAsync<TrainingWallConsentCard>(parameters)).ToHtmlString();
        });

        var shown = WebUtility.HtmlDecode(html);
        foreach (var list in new[] { TrainingWallFacts.Used, TrainingWallFacts.NotUsed })
        {
            Assert.Contains($">{list.Heading}</h3>", shown, StringComparison.Ordinal);
            Assert.All(list.Items, item => Assert.Contains($">{item}</li>", shown, StringComparison.Ordinal));
        }

        Assert.Contains(TrainingWallFacts.Note, shown, StringComparison.Ordinal);
    }

    [Fact]
    public void TheText_SaysWhatIsUsed_AndWhoLooks()
    {
        var used = string.Join(" ", TrainingWallFacts.Used.Items);
        var not = string.Join(" ", TrainingWallFacts.NotUsed.Items);

        foreach (var said in new[] { "outline", "colour", "kind", "direction to pull" })
        {
            Assert.Contains(said, used, StringComparison.Ordinal);
        }

        foreach (var said in new[] { "name of the wall", "place", "members", "Boulders", "comments", "videos" })
        {
            Assert.Contains(said, not, StringComparison.Ordinal);
        }

        Assert.Contains("What is written on the wall and the room around it stay visible.", TrainingWallFacts.Note, StringComparison.Ordinal);
        Assert.Contains("The administrators of this Blocwerk server look at every photo before it is used.", TrainingWallFacts.Note, StringComparison.Ordinal);
    }
}
