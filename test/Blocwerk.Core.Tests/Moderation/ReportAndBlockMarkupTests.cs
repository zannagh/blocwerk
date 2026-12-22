// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;

namespace Blocwerk.Core.Tests.Moderation;

/// <summary>The report dialog, the content menu and Profile, Blocked people: what they offer and how they are labelled.</summary>
public sealed class ReportAndBlockMarkupTests
{
    private static readonly Guid Author = Guid.NewGuid();

    [Fact]
    public void TheReasonsOffered_AreEveryReasonButBlocked()
    {
        var offered = ReportReasonText.Offered.Select(r => r.Reason).ToList();

        Assert.DoesNotContain(ReportReason.Blocked, offered);
        Assert.Equal(Enum.GetValues<ReportReason>().Where(r => r != ReportReason.Blocked).Order(), offered.Order());
    }

    [Fact]
    public async Task TheDialog_IsALabelledModalWithOneRadioPerReason_AndABoundedNote()
    {
        var html = await RenderAsync<ReportDialog>(
            new Dictionary<string, object?>
            {
                [nameof(ReportDialog.Kind)] = ReportTargetKind.Comment,
                [nameof(ReportDialog.TargetId)] = Guid.NewGuid(),
                [nameof(ReportDialog.AuthorId)] = Author,
            });

        Assert.Contains("role=\"dialog\"", html);
        Assert.Contains("aria-modal=\"true\"", html);
        Assert.Contains("Report this comment", html);
        Assert.Contains("<legend", html); // scoped CSS adds an attribute to the tag
        Assert.Contains("<fieldset", html);
        Assert.Equal(ReportReasonText.Offered.Count, CountOf(html, "type=\"radio\""));
        Assert.Contains("maxlength=\"500\"", html);
        Assert.Contains("id=\"report-note\" class=\"form-input\"", html);
        Assert.DoesNotContain("Blocked", html);
        Assert.Contains("Send report", html);
    }

    [Theory]
    [InlineData(false, "Block Pia")]
    [InlineData(true, "Unblock Pia")]
    public async Task TheMenu_OffersBlockOrUnblockByAuthor(bool blocked, string label)
    {
        var html = await RenderAsync<ContentMenu>(MenuParameters(ReportTargetKind.Comment, Guid.NewGuid(), blocked));

        Assert.Contains(">Report</button>", html);
        Assert.Contains(label, html);
        Assert.Contains("aria-label=\"More actions for this comment\"", html);
    }

    [Fact]
    public void TheMenu_TakesItsColoursFromTheTheme()
    {
        // A name the theme does not define falls back to one fixed colour: white below light text in the dark theme.
        var css = Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src", "Blocwerk.Web");
        var theme = File.ReadAllText(Path.Combine(css, "wwwroot", "css", "app.css"));
        var used = Regex.Matches(File.ReadAllText(Path.Combine(css, "Components", "Shared", "ContentMenu.razor.css")), @"var\((--[\w-]+)")
            .Select(m => m.Groups[1].Value).Distinct().ToList();

        Assert.NotEmpty(used);
        Assert.All(used, name => Assert.Contains($"{name}:", theme, StringComparison.Ordinal));
    }

    /// <summary>On a gallery picture both stand inside the lightbox, whose text is white in either theme: they must not inherit it.</summary>
    [Theory]
    [InlineData("Components/Shared/ContentMenu.razor.css", ".content-menu-items")]
    [InlineData("wwwroot/css/pages.css", ".bw-modal")]
    public void TheMenuAndTheDialog_SetTheirOwnTextColour_BesideTheirBackground(string file, string selector)
    {
        var css = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src", "Blocwerk.Web", file));
        var rules = Regex.Matches(css, $@"(?m)^{Regex.Escape(selector)} \{{([^}}]*)\}}").Select(m => m.Groups[1].Value);

        var painted = Assert.Single(rules, r => r.Contains("background: var(--bg-surface)", StringComparison.Ordinal));
        Assert.Matches(@"(^|[\s;])color: var\(--text\);", painted);
    }

    [Fact]
    public void TheMenuOfAGalleryPicture_OpensUpwards_FromTheLastLineOfTheScreen()
    {
        var css = File.ReadAllText(Path.Combine(FeedBulkSiteScanner.RepoRoot(), "src", "Blocwerk.Web", "wwwroot", "css", "pages.css"));

        Assert.Matches(@"\.wall-lightbox-foot \.content-menu-items \{[^}]*bottom: 100%;", css);
    }

    [Fact]
    public async Task TheMenu_OffersNoReportOnAPersonWithoutASharedWall()
    {
        var html = await RenderAsync<ContentMenu>(MenuParameters(ReportTargetKind.Person, null, blocked: false));

        Assert.DoesNotContain(">Report</button>", html);
        Assert.Contains("Block Pia", html);
    }

    [Fact]
    public async Task TheMenu_OffersNoBlockOnAThingWithoutAnAuthor()
    {
        var html = await RenderAsync<ContentMenu>(
            new Dictionary<string, object?>
            {
                [nameof(ContentMenu.Kind)] = ReportTargetKind.GalleryImage,
                [nameof(ContentMenu.TargetId)] = Guid.NewGuid(),
                [nameof(ContentMenu.WallId)] = Guid.NewGuid(),
            });

        Assert.Contains(">Report</button>", html);
        Assert.DoesNotContain(">Block", html);
    }

    [Fact]
    public async Task BlockedPeople_ListsEachWithALabelledUnblock_OrSaysNoneAreBlocked()
    {
        var blocks = Substitute.For<IUserBlockService>();
        IReadOnlyList<BlockedPerson> first = [new BlockedPerson(Guid.NewGuid(), "Pia", DateTimeOffset.UtcNow)];
        IReadOnlyList<BlockedPerson> second = [];
        blocks.ListAsync(Arg.Any<CancellationToken>()).Returns(first, second);

        var listed = await RenderAsync<ProfileBlockedPeople>([], blocks);
        var empty = await RenderAsync<ProfileBlockedPeople>([], blocks);

        Assert.Contains("aria-label=\"Unblock Pia\"", listed);
        Assert.Contains("You have not blocked anyone.", empty);
        Assert.DoesNotContain("Unblock", empty);
    }

    private static Dictionary<string, object?> MenuParameters(ReportTargetKind kind, Guid? wallId, bool blocked) => new()
    {
        [nameof(ContentMenu.Kind)] = kind,
        [nameof(ContentMenu.TargetId)] = Guid.NewGuid(),
        [nameof(ContentMenu.WallId)] = wallId,
        [nameof(ContentMenu.AuthorId)] = Author,
        [nameof(ContentMenu.AuthorName)] = "Pia",
        [nameof(ContentMenu.Blocked)] = blocked,
    };

    private static int CountOf(string html, string needle) => (html.Length - html.Replace(needle, string.Empty).Length) / needle.Length;

    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters, IUserBlockService? blocks = null)
        where T : IComponent
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(Substitute.For<IContentReportService>())
            .AddSingleton(blocks ?? Substitute.For<IUserBlockService>())
            .AddSingleton(Substitute.For<IJSRuntime>())
            .AddSingleton(Substitute.For<Blocwerk.Core.Abstractions.IKioskContext>())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }
}
