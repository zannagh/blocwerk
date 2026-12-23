// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Which of the three answers the cards show as given, and which can still be picked.</summary>
public sealed class ProfileShownAsCardTests
{
    [Theory]
    [InlineData(false, false, false, 1, false)]
    [InlineData(false, false, true, 0, false)]
    [InlineData(true, true, false, 2, true)]
    [InlineData(false, true, false, 0, true)]
    public async Task TheAnswerThatHolds_IsPicked_InBothPlaces(bool shares, bool before, bool hidden, int picked, bool refused)
    {
        var user = new User
        {
            Identifier = "a@test", SharesInfoOnPublicWalls = shares, SharesInfoInGyms = shares, SharedInfoBefore = before,
            SharedInfoInGymsBefore = before, HiddenOnPublicWalls = hidden, HiddenInGyms = hidden,
        };

        foreach (var html in new[] { await HtmlAsync<ProfilePublicSharing>(user), await HtmlAsync<ProfileGymSharing>(user) })
        {
            var radios = Regex.Matches(html, "<input type=\"radio\"[^>]*>").Select(m => m.Value).ToList();
            Assert.Equal(3, radios.Count);
            Assert.Equal([picked], Enumerable.Range(0, 3).Where(i => radios[i].Contains(" checked", StringComparison.Ordinal)));
            Assert.Equal(refused ? [1] : [], Enumerable.Range(0, 3).Where(i => radios[i].Contains(" disabled", StringComparison.Ordinal)));
            Assert.Equal(refused, html.Contains("Not possible any more", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ASessionSignedInWithAnApiKey_SeesNoCard()
    {
        Assert.Equal(string.Empty, (await HtmlAsync<ProfilePublicSharing>(new User { Identifier = "a@test" }, apiKey: true)).Trim());
        Assert.Equal(string.Empty, (await HtmlAsync<ProfileGymSharing>(new User { Identifier = "a@test" }, apiKey: true)).Trim());
    }

    private static async Task<string> HtmlAsync<TCard>(User user, bool apiKey = false)
        where TCard : IComponent
    {
        var key = Substitute.For<IApiKeySessionContext>();
        key.IsApiKeySession.Returns(apiKey);
        await using var services = new ServiceCollection().AddLogging().AddSingleton(key)
            .AddSingleton(Substitute.For<ICurrentUserService>()).BuildServiceProvider();
        await using var renderer = new InteractiveHtmlRenderer(services);
        return await renderer.RenderAsync<TCard>(new() { [nameof(ProfilePublicSharing.User)] = user });
    }
}
