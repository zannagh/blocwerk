// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using Blocwerk.Core.Access;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Blocwerk.Web.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The web routes of Request Access through authentication and the app's own authorization (<see cref="PublicReadPipeline"/>):
/// who reaches the service at all, and the status each refusal of the service becomes.
/// </summary>
public sealed class WallAccessRequestRouteTests
{
    private static readonly Guid Wall = Guid.NewGuid();

    private static readonly Guid Request = Guid.NewGuid();

    private static string Path => $"/api/access-requests/{Wall}";

    private static Task<PublicReadPipeline> StartAsync(IWallAccessRequestService service) =>
        PublicReadPipeline.StartAsync(
            PublicWallsSwitch.On,
            s =>
            {
                s.AddSingleton(service);
                s.AddSingleton(Substitute.For<Blocwerk.Core.Abstractions.IKioskContext>());
                s.AddSingleton(Substitute.For<Blocwerk.Core.Abstractions.ICurrentUserService>());
                s.AddAccessRequestRateLimit();
            },
            app => app.MapWallAccessRequests());

    private static HttpRequestMessage Post(string who, string path, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body ?? new { note = "hi" }) };
        request.Headers.Add(HeaderSignInHandler.Header, who);
        return request;
    }

    [Fact]
    public async Task Anonymous_AndEveryKeyPrincipal_NeverReachTheService_OnAnyOfTheFourRoutes()
    {
        var service = Substitute.For<IWallAccessRequestService>();
        await using var server = await StartAsync(service);
        var paths = new[] { ("GET", Path), ("POST", Path), ("GET", Path + "/pending"), ("POST", $"{Path}/{Request}/decision") };

        foreach (var (method, path) in paths)
        {
            foreach (var who in new[] { null, "wall", "personal", "device" })
            {
                var message = new HttpRequestMessage(new HttpMethod(method), path) { Content = method == "POST" ? JsonContent.Create(new { action = "approve" }) : null };
                if (who is not null)
                {
                    message.Headers.Add(HeaderSignInHandler.Header, who);
                }

                using var response = await server.Client.SendAsync(message);
                Assert.True(
                    response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
                    $"{method} {path} as {who ?? "nobody"} answered {(int)response.StatusCode}");
            }
        }

        Assert.Empty(service.ReceivedCalls());
    }

    [Fact]
    public async Task ASignedInUser_ReachesTheService_WithTheNoteAndTheNameOnly()
    {
        var service = Substitute.For<IWallAccessRequestService>();
        service.RequestAsync(Wall, "hi", "Sam", false, Arg.Any<CancellationToken>()).Returns(new AccessRequestState(AccessRequestPhase.Pending));
        await using var server = await StartAsync(service);

        using var response = await server.Client.SendAsync(Post("user", Path, new { note = "hi", shownName = "Sam" }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"phase\":\"pending\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheWebsitesRoutes_ThatNamePeople_AreNotStored()
    {
        var service = Substitute.For<IWallAccessRequestService>();
        service.MyStateAsync(Wall, Arg.Any<CancellationToken>()).Returns(new AccessRequestState(AccessRequestPhase.CanRequest));
        service.PendingAsync(Wall, Arg.Any<CancellationToken>()).Returns([]);
        await using var server = await StartAsync(service);

        foreach (var path in new[] { Path, Path + "/pending" })
        {
            using var response = await server.Client.SendAsync(PublicReadPipeline.SignedIn(path));
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        }
    }

    [Theory]
    [InlineData("unavailable", HttpStatusCode.NotFound)]
    [InlineData("limit", HttpStatusCode.TooManyRequests)]
    [InlineData("words", HttpStatusCode.BadRequest)]
    [InlineData("decided", HttpStatusCode.Conflict)]
    [InlineData("notadmin", HttpStatusCode.Forbidden)]
    public async Task ARefusalOfTheService_IsTheSameStatusEverywhere(string refusal, HttpStatusCode expected)
    {
        var service = Substitute.For<IWallAccessRequestService>();
        Exception thrown = refusal switch
        {
            "unavailable" => new AccessRequestsUnavailableException(),
            "limit" => new AccessRequestLimitException(),
            "words" => new UserFacingException("no"),
            "decided" => new UserFacingException(WallAccessRequestService.AlreadyDecided),
            _ => new UnauthorizedAccessException("no"),
        };
        service.DecideAsync(Wall, Request, Arg.Any<AccessRequestAction>(), Arg.Any<CancellationToken>()).Returns<Task>(_ => throw thrown);
        await using var server = await StartAsync(service);

        using var response = await server.Client.SendAsync(Post("user", $"{Path}/{Request}/decision", new { action = "decline" }));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task ADecisionWithAnUnknownWord_Is400_AndNoDecisionIsMade()
    {
        var service = Substitute.For<IWallAccessRequestService>();
        await using var server = await StartAsync(service);

        using var response = await server.Client.SendAsync(Post("user", $"{Path}/{Request}/decision", new { action = "approveEveryone" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(service.ReceivedCalls());
    }

    [Fact]
    public async Task OneAddress_IsLimited_OnTheFourRoutesTogether()
    {
        var service = Substitute.For<IWallAccessRequestService>();
        service.MyStateAsync(Wall, Arg.Any<CancellationToken>()).Returns(new AccessRequestState(AccessRequestPhase.CanRequest));
        await using var server = await StartAsync(service);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < AccessRequestRateLimit.PerWindow + 1; i++)
        {
            using var response = await server.Client.SendAsync(PublicReadPipeline.SignedIn(Path));
            statuses.Add(response.StatusCode);
        }

        Assert.All(statuses.Take(AccessRequestRateLimit.PerWindow), s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }
}
