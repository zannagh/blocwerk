// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Blocwerk.Core.Tests.Guests;

/// <summary>
/// Walks every write route of the web and the device API as a read-only guest. A route that names the wall must be
/// refused; any other route must be listed here with the reason, so a route added later without a thought fails.
/// </summary>
public sealed class GuestWriteRouteTests
{
    /// <summary>The routes a guest may call although they name the wall (<see cref="AllowGuestAttribute"/>).</summary>
    private static readonly string[] AllowedToGuests =
    [
        "POST api/v1/walls/{wallId:guid}/leave",
        "POST api/v1/walls/{wallId:guid}/view3d/session",
    ];

    [Fact]
    public async Task EveryWriteRouteThatNamesTheWall_RefusesAGuest()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);
        var walked = 0;
        var passed = new List<string>();

        foreach (var (method, endpoint) in WallRoutes())
        {
            walked++;
            var (status, reached) = await InvokeAsync(h, s, s.Guest, method, endpoint);
            if (reached || status != StatusCodes.Status403Forbidden)
            {
                passed.Add(Key(method, endpoint));
            }
        }

        Assert.True(walked > 90, $"Only {walked} wall write routes found: the route table lost its registrations.");
        Assert.Equal(AllowedToGuests, passed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheSameRoutes_LetAMemberThrough()
    {
        using var h = new WallTestHarness();
        var s = await GuestScenario.SeedAsync(h);

        foreach (var (method, endpoint) in WallRoutes())
        {
            var (_, reached) = await InvokeAsync(h, s, h.Owner, method, endpoint);
            Assert.True(reached, Key(method, endpoint));
        }
    }

    [Fact]
    public void EveryOtherWriteRoute_IsListedWithItsReason()
    {
        var unlisted = WriteRouteTable.All()
            .Where(r => !NamesAWall(r.Endpoint))
            .Select(r => Key(r.Method, r.Endpoint))
            .Where(key => !GuestRoutesWithoutAWall.Reasons.ContainsKey(key))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            unlisted.Count == 0,
            "A write route that names no wall in its path is covered only by the data-layer guard. Check that it cannot "
            + "change a guest's wall past that guard, then add it to GuestRoutesWithoutAWall:" + Environment.NewLine
            + string.Join(Environment.NewLine, unlisted));
    }

    [Fact]
    public void EveryFileThatMapsAMinimalWriteRoute_IsInTheTable()
    {
        var web = Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src", "Blocwerk.Web");
        var mapping = Directory.EnumerateFiles(web, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"\.Map(Post|Put|Patch|Delete|Methods)\("))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(WriteRouteTable.MappingFiles, mapping);
    }

    private static IEnumerable<(string Method, RouteEndpoint Endpoint)> WallRoutes() =>
        WriteRouteTable.All().Where(r => NamesAWall(r.Endpoint));

    private static bool NamesAWall(RouteEndpoint endpoint) =>
        endpoint.RoutePattern.Parameters.Any(p => RouteWalls.Names.Contains(p.Name, StringComparer.OrdinalIgnoreCase));

    private static string Key(string method, RouteEndpoint endpoint) =>
        $"{method} {endpoint.RoutePattern.RawText!.TrimStart('/')}";

    private static async Task<(int Status, bool Reached)> InvokeAsync(
        WallTestHarness h, GuestScenario s, User caller, string method, RouteEndpoint endpoint)
    {
        h.ActingUser = caller;
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity("test")),
            Response = { Body = new MemoryStream() },
        };
        context.Request.Method = method;
        context.SetEndpoint(endpoint);
        foreach (var parameter in endpoint.RoutePattern.Parameters)
        {
            context.Request.RouteValues[parameter.Name] = Value(h, s, parameter.Name).ToString();
        }

        var reached = false;
        var middleware = new GuestWriteMiddleware(_ =>
        {
            reached = true;
            return Task.CompletedTask;
        });
        await middleware.InvokeAsync(context, h.CurrentUser, h.DbContextFactory);
        return (context.Response.StatusCode, reached);
    }

    private static Guid Value(WallTestHarness h, GuestScenario s, string name) => name switch
    {
        "wallId" => h.WallId,
        "boulderId" => s.BoulderId,
        "commentId" => s.CommentId,
        "captureId" => s.CaptureId,
        "refreshId" => s.RefreshId,
        _ => Guid.NewGuid(),
    };
}
