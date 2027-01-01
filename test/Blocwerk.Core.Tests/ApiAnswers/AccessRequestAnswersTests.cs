// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;
using Blocwerk.Core.Public.AccessRequests;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.AccessRequestKit;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the app is answered about requests to join a public wall.</summary>
public sealed class AccessRequestAnswersTests
{
    [Fact]
    public async Task TheAskersCalls_AnswerAsDescribed()
    {
        using var h = await WallAsync();
        var sam = await StrangerAsync(h, "sam");
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IWallAccessRequestService>(ServiceAs(h, sam)));
        var requests = $"/api/v1/walls/{h.WallId}/access-requests";

        await host.AnswersAsDescribedAsync("GET", requests);
        await host.AnswersAsDescribedAsync("POST", requests, """{"note":"I climb here","shownName":"Sam"}""");
    }

    [Fact]
    public async Task AnswersWithNamesAndAddresses_StayInNoCache()
    {
        using var h = await WallAsync();
        var attention = Substitute.For<IAttentionService>();
        attention.ListAsync(Arg.Any<CancellationToken>()).Returns(AttentionList.Empty);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IWallAccessRequestService>(ServiceAs(h, h.Owner))
            .AddSingleton(attention));
        var requests = $"/api/v1/walls/{h.WallId}/access-requests";

        foreach (var path in new[] { requests, $"{requests}/pending", "/api/v1/me/attention" })
        {
            Assert.Equal("no-store", await host.CacheControlAsync(path));
        }
    }

    [Fact]
    public async Task TheAdminsCalls_AnswerAsDescribed()
    {
        using var h = await WallAsync();
        await BlockedAsync(h, "sam");
        var blocked = Assert.Single(await RowsAsync(h)).Id;
        var ada = await StrangerAsync(h, "ada");
        await ServiceAs(h, ada).RequestAsync(h.WallId, "I climb here", "Ada");
        var pending = await PendingIdAsync(h, ada.Id);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IWallAccessRequestService>(ServiceAs(h, h.Owner)));
        var requests = $"/api/v1/walls/{h.WallId}/access-requests";

        await host.AnswersAsDescribedAsync("GET", $"{requests}/pending");
        await host.AnswersAsDescribedAsync("GET", $"{requests}/blocked");

        // These two answer an empty object, which the description cannot say anything about.
        Assert.Equal(200, await host.StatusAsync("POST", $"{requests}/{pending}/decision", """{"action":"approve"}"""));
        Assert.Equal(200, await host.StatusAsync("POST", $"{requests}/{blocked}/unblock"));
    }
}
