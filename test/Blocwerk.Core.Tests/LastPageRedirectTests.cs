using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Blocwerk.Web;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The homepage redirect follows a client-recorded cookie, so the validator that decides
/// which stored path is safe has to reject every shape that could bounce an authenticated
/// user to an external origin or back into a one-off auth/share flow.
/// </summary>
public class LastPageRedirectTests
{
    private const string Id = "11111111-1111-1111-1111-111111111111";
    private const string Alice = "u-abcdefghijklmnopqrst";

    [Theory]
    [InlineData(@"/\evil.com")] // backslash browsers normalise to "//evil.com"
    [InlineData("//evil.com")] // protocol-relative
    [InlineData("http://evil.com")] // absolute with scheme
    [InlineData("/")] // would loop back to the redirect origin
    [InlineData("/account/login")] // auth/account flow
    [InlineData("/join/abc")] // one-off invite link
    [InlineData("/walls/1/boulders/2/shared/tok")] // one-off share-token link
    [InlineData("/visit/tok")] // one-off visitor link
    [InlineData("/kiosk/approve/ABC123")]
    [InlineData("/signing-in?state=s&code=c")]
    [InlineData("/device-link?code_challenge=c")]
    [InlineData("/reset-password?email=a@b.c")]
    [InlineData("/walls/" + Id + "/shared/tok")]
    [InlineData("/walls/" + Id + "/3d/")]
    [InlineData("/walls/" + Id + "\n")]
    [InlineData("/walls?token=secret")] // a listed page, but not a query of its own
    [InlineData("/walls?view=boulders&code=c")]
    [InlineData("/walls#token")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void IsSafeTarget_RejectsUnsafeOrFlowPaths(string? raw)
    {
        Assert.False(LastPageRedirect.IsSafeTarget(raw));
    }

    [Theory]
    [InlineData("/walls")]
    [InlineData("/walls/" + Id + "?view=boulders&style=all")]
    [InlineData("/walls/" + Id + "?view=boulders&hold=http://x")] // a "://" in the query must not fool the check
    [InlineData("/training/hangboard?session=" + Id)]
    public void IsSafeTarget_AcceptsNormalLocalPaths(string raw)
    {
        Assert.True(LastPageRedirect.IsSafeTarget(raw));
    }

    [Fact]
    public void Resolve_ReturnsFallbackForUnsafeTarget()
    {
        Assert.Equal("/walls", LastPageRedirect.Resolve(Alice + @":/\evil.com", Alice, "/walls"));
    }

    [Fact]
    public void Resolve_ReturnsStoredTargetWhenSafe()
    {
        Assert.Equal("/gyms", LastPageRedirect.Resolve(Alice + ":/gyms", Alice, "/walls"));
    }

    /// <summary>Only the account that opened the page comes back to it; nobody, a tablet or a value without an account never does.</summary>
    [Theory]
    [InlineData(Alice + ":/gyms", "u-bbbbbbbbbbbbbbbbbbbb")]
    [InlineData(Alice + ":/gyms", "anon")]
    [InlineData("anon:/gyms", "anon")]
    [InlineData("none:/gyms", "none")]
    [InlineData("unknown:/gyms", "unknown")]
    [InlineData("k-abcdefghijklmnopqrst:/gyms", "k-abcdefghijklmnopqrst")]
    [InlineData("/gyms", Alice)]
    [InlineData(":/gyms", Alice)]
    [InlineData(Alice + ":", Alice)]
    [InlineData(Alice, Alice)]
    [InlineData(null, Alice)]
    public void Resolve_ReturnsFallbackForAnybodyElse(string? raw, string partition)
    {
        Assert.Equal("/walls", LastPageRedirect.Resolve(raw, partition, "/walls"));
    }

    /// <summary>
    /// Every page there is, against the list both sides share (prefs-last-page.test.mjs holds the browser's side to it). A new
    /// page is not reopened until somebody puts it on the list, and one with anything but ids in its address never may be.
    /// </summary>
    [Fact]
    public void OnlyTheListedPagesAreReopened()
    {
        var listed = JsonSerializer.Deserialize<string[]>(File.ReadAllText(ListPath()))!;
        var routes = new[] { typeof(LastPageRedirect).Assembly, typeof(Blocwerk.Client.Pages.WallListPage).Assembly }
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>(inherit: false))
            .Select(r => r.Template)
            .Distinct()
            .ToList();

        Assert.Contains("/visit/{Token}", routes);
        Assert.Equal(
            listed.Order(StringComparer.Ordinal),
            routes.Where(r => LastPageRedirect.IsSafeTarget(AddressOf(r))).Order(StringComparer.Ordinal));
        Assert.All(listed, r => Assert.DoesNotMatch(@"\{(?![A-Za-z]+:guid\})", r));
    }

    private static string AddressOf(string route) =>
        Regex.Replace(Regex.Replace(route, @"\{[^}]*:guid\}", Id), @"\{[^}]*\}", "aToken123");

    private static string ListPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Blocwerk.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir.FullName, "test", "js", "fixtures", "last-page-routes.json");
    }
}
