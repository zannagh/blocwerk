// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Web.Components.Layout;
using Blocwerk.Web.Components.Pages.Public;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Public;

/// <summary>The finished look of the static public pages: their head tags (a preview, "noindex", no person's name), the layout's links, and the 404. The rendered head is read in the browser run, not here (HeadContent writes to the outlet).</summary>
public sealed class PublicPageLookTests
{
    [Fact]
    public async Task TheWallTags_HaveTheWallsName_AnAbsolutePhoto_AndNoindex()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var view = await Pages(w).WallAsync(w.Harness.WallId);
        var wall = view!.Wall with { Description = "Slab\non the left. Steep on the right." };

        var tags = PublicPageMeta.ForWall(wall, "https://blocwerk.example").ToDictionary(t => t.Key, t => t.Value);

        Assert.Equal("noindex", tags["robots"]);
        Assert.Equal(wall.Name, tags["og:title"]);
        Assert.Equal("Slab on the left. Steep on the right.", tags["og:description"]);
        if (PublicPageMeta.PhotoUrl(wall) is { } photo)
        {
            Assert.Equal("https://blocwerk.example" + photo, tags["og:image"]);
        }
    }

    [Fact]
    public async Task TheWallPhoto_IsItsOwnElseTheFirstPanels_AndNoPhotoMeansNoImageTag()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var wall = (await Pages(w).WallAsync(w.Harness.WallId))!.Wall;
        var sha = new string('a', 64);
        var own = wall with { PhotoSha = sha };
        var none = wall with { PhotoSha = null, Panels = [] };

        Assert.Contains(sha, PublicPageMeta.PhotoUrl(own), StringComparison.Ordinal);
        Assert.Null(PublicPageMeta.PhotoUrl(none));
        Assert.DoesNotContain(PublicPageMeta.ForWall(none, null), t => t.Key == "og:image");
    }

    [Fact]
    public async Task AWallWithoutAPhoto_UsesTheFirstPanelsPhoto_InGridOrder()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var wall = (await Pages(w).WallAsync(w.Harness.WallId))!.Wall;
        var first = new string('1', 64);
        var second = new string('2', 64);
        var withPanels = wall with
        {
            PhotoSha = null,
            Panels = [new(Guid.NewGuid(), 1, 0, 1, second, "image/jpeg"), new(Guid.NewGuid(), 0, 0, 1, first, "image/jpeg")],
        };

        var tags = PublicPageMeta.ForWall(withPanels, "https://blocwerk.example").ToDictionary(t => t.Key, t => t.Value);

        Assert.Contains(first, PublicPageMeta.PhotoUrl(withPanels), StringComparison.Ordinal);
        Assert.Contains(first, tags["og:image"], StringComparison.Ordinal);
        Assert.DoesNotContain(second, tags["og:image"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALongDescription_IsCutAtAWholeCharacter_NeverInsideAnEmoji()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var wall = (await Pages(w).WallAsync(w.Harness.WallId))!.Wall;
        var family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

        foreach (var pad in new[] { 195, 196, 197, 198, 199 })
        {
            var text = new string('a', pad) + family + family;
            var cut = PublicPageMeta.ForWall(wall with { Description = text }, null).Single(t => t.Key == "og:description").Value;

            Assert.True(cut.Length <= 200, cut.Length.ToString());
            Assert.EndsWith("…", cut, StringComparison.Ordinal);
            var body = cut[..^1];
            Assert.True(body.Length == 0 || !char.IsHighSurrogate(body[^1]), "cut inside a surrogate pair");
            Assert.True(!body.EndsWith('\u200D'), "cut inside an emoji sequence");
            Assert.True(body.Length == pad || body == text[..body.Length] && (body.Length == pad + family.Length || body.Length == pad), $"half a family kept at {pad}");
        }
    }

    [Fact]
    public async Task TheBoulderTags_NameNoPerson_NotTheSetterNorACommenter()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await w.CommentAsync(w.Sharing, "Use the left heel");
        var view = (await Pages(w).BoulderAsync(w.Harness.WallId, w.BoulderId, null))!;

        var tags = PublicPageMeta.ForBoulder(view.Wall, view.Boulder, null);
        var all = string.Join(' ', tags.Select(t => t.Value));

        Assert.Contains(view.Boulder.Name, all, StringComparison.Ordinal);
        Assert.Contains(tags, t => t is { Key: "robots", Value: "noindex" });
        Assert.DoesNotContain(view.Boulder.SetBy, all, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Sharing.DisplayName, all, StringComparison.Ordinal);
        Assert.DoesNotContain("Use the left heel", all, StringComparison.Ordinal);
        Assert.DoesNotContain("()", all, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACircuitsTags_ShowItsRangeOfGrades()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        var view = (await Pages(w).BoulderAsync(w.Harness.WallId, w.BoulderId, null))!;
        var circuit = view.Boulder with { Name = "Round the wall", Grade = "5", LapGrades = ["6A", "6B"] };

        var tags = PublicPageMeta.ForBoulder(view.Wall, circuit, null).ToDictionary(t => t.Key, t => t.Value);

        Assert.StartsWith("Round the wall (5–6B) on ", tags["og:title"], StringComparison.Ordinal);
        Assert.StartsWith("Round the wall, a 5–6B circuit on ", tags["og:description"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheLayout_HasTheFooterLinks_AndOffersTheAppOrASignInThatComesBack(bool signedIn)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(signedIn ? new ClaimsIdentity("test") : new ClaimsIdentity()) };
        http.Request.Path = "/public/walls/abc";

        var html = await RenderAsync<PublicLayout>(http, new(), new ServiceCollection().AddSingleton<NavigationManager>(new OnAPublicWall()));

        foreach (var link in new[] { "href=\"/terms\"", "href=\"/privacy\"", "href=\"/support\"", "class=\"app-title\"" })
        {
            Assert.Contains(link, html, StringComparison.Ordinal);
        }

        Assert.Equal(signedIn ? 0 : 3, html.Split("class=\"nav-item\"").Length - 1);
        foreach (var marker in new[]
        {
            "href=\"/public/walls\"", "href=\"/tools\"", "href=\"/account/login?returnUrl=%2Fpublic%2Fwalls%2Fabc\" data-enhance-nav=\"false\"",
            ">Browse<", ">Tools<", ">Profile<", "tabbar-toggle", "tabbar-restore",
        })
        {
            Assert.Equal(!signedIn, html.Contains(marker, StringComparison.Ordinal));
        }

        Assert.Equal(signedIn, html.Contains("Open Blocwerk", StringComparison.Ordinal));
        Assert.Equal(!signedIn, html.Contains("/account/login?returnUrl=%2Fpublic%2Fwalls%2Fabc", StringComparison.Ordinal));
    }

    [Fact]
    public void ANotPublicPage_IsAnswered404_WhenTheResponseStarts_AndNeverKept()
    {
        var feature = new CapturingResponseFeature();
        var http = new DefaultHttpContext();
        http.Features.Set<IHttpResponseFeature>(feature);

        PublicResponse.Apply(http, found: false);

        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
        Assert.Equal(StatusCodes.Status200OK, http.Response.StatusCode);
        feature.Start();
        Assert.Equal(StatusCodes.Status404NotFound, http.Response.StatusCode);

        var found = new CapturingResponseFeature();
        var ok = new DefaultHttpContext();
        ok.Features.Set<IHttpResponseFeature>(found);
        PublicResponse.Apply(ok, found: true);
        found.Start();
        Assert.Equal(StatusCodes.Status200OK, ok.Response.StatusCode);
    }

    private sealed class OnAPublicWall : NavigationManager
    {
        public OnAPublicWall() => Initialize("http://localhost/", "http://localhost/public/walls/abc");
    }

    internal static async Task<string> RenderAsync<T>(HttpContext? http, Dictionary<string, object?> parameters, IServiceCollection? services = null)
        where T : IComponent
    {
        await using var provider = (services ?? new ServiceCollection()).BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            RenderFragment inner = b =>
            {
                b.OpenComponent<T>(0);
                var i = 1;
                foreach (var (key, value) in parameters)
                {
                    b.AddComponentParameter(i++, key, value);
                }

                b.CloseComponent();
            };
            RenderFragment root = http is null ? inner : b =>
            {
                b.OpenComponent<CascadingValue<HttpContext>>(0);
                b.AddComponentParameter(1, "Value", http);
                b.AddComponentParameter(2, "ChildContent", inner);
                b.CloseComponent();
            };
            var host = ParameterView.FromDictionary(new Dictionary<string, object?> { ["Content"] = root });
            return (await renderer.RenderComponentAsync<Host>(host)).ToHtmlString();
        });
    }

    private static PublicWallPages Pages(VisitorContentWorld w) =>
        new(new PublicOnlyDbContextFactory(w.Harness.RootContextFactory, PublicWallsSwitch.On), w.Harness.RootContextFactory, w.Visits);

    internal sealed class Host : ComponentBase
    {
        [Parameter]
        public RenderFragment? Content { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Content);
    }

    internal sealed class CapturingResponseFeature : IHttpResponseFeature
    {
        private readonly List<(Func<object, Task> Callback, object State)> starting = [];

        public int StatusCode { get; set; } = 200;

        public string? ReasonPhrase { get; set; }

        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        public Stream Body { get; set; } = Stream.Null;

        public bool HasStarted { get; private set; }

        public void OnStarting(Func<object, Task> callback, object state) => starting.Add((callback, state));

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }

        public void Start()
        {
            HasStarted = true;
            foreach (var (callback, state) in starting.AsEnumerable().Reverse())
            {
                callback(state).GetAwaiter().GetResult();
            }
        }
    }
}
