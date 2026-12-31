// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Blocwerk.Core.Roadmap;
using Blocwerk.Core.WhatsNew;
using Blocwerk.Web.Components.Pages.Landing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.Tests;

/// <summary>What of GitHub's issues and milestones goes on the roadmap, and in which order. The files are answers GitHub gave.</summary>
public sealed class RoadmapTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);

    [Fact]
    public async Task TheRealAnswer_MakesTwoLanes_InTheOrderOfTheirNumbers()
    {
        var view = await ViewAsync(Issues(), Milestones());

        Assert.Equal(["Website", "iPhone app"], view.Lanes.Select(l => l.Title));
        Assert.Equal(["1.31.1", "1.32.x", "1.33.x", "1.34.x", "Later"], view.Lanes[0].Stops.Select(s => s.Name));

        // No app milestone is closed yet, so no app version is shown as out.
        Assert.Equal(["0.3.x", "0.4.x", "Later"], view.Lanes[1].Stops.Select(s => s.Name));
        Assert.Equal("website-1.32.x", view.Chosen(null)!.Id);
        Assert.Equal("website-1.32.x", view.Chosen("nothing-like-it")!.Id);
        Assert.Equal("app-0.4.x", view.Chosen("app-0.4.x")!.Id);
        Assert.NotEmpty(view.Lanes[0].Stops[0].Notes);
        Assert.DoesNotContain(view.Lanes[0].Stops[0].Notes, n => n.Contains('<'));
    }

    [Fact]
    public async Task OnlyTheRepositorysOwnPeople_PutTextOnThePage()
    {
        var issues = Issues();
        var count = (await ViewAsync(Issues(), Milestones())).Stops.Sum(s => s.Items.Count);
        issues.Add(Issue(9001, "CONTRIBUTOR"));
        issues.Add(Issue(9002, "NONE"));
        var pull = Issue(9003, "OWNER");
        pull["pull_request"] = new JsonObject();
        issues.Add(pull);

        var view = await ViewAsync(issues, Milestones());

        Assert.Equal(count, view.Stops.Sum(s => s.Items.Count));
    }

    [Fact]
    public async Task ABrokenBody_IsLeftOut_AndTheRestStands()
    {
        var issues = Issues();
        var broken = Issue(9001, "OWNER");
        broken["body"] = "Just some words.";
        var none = Issue(9002, "OWNER");
        none["body"] = null;
        var windows = Issue(9003, "MEMBER");
        windows["body"] = Body("_No response_", "xx ").Replace("\n", "\r\n", StringComparison.Ordinal);
        issues.Add(broken);
        issues.Add(none);
        issues.Add(windows);

        var items = (await ViewAsync(issues, Milestones())).Stops.SelectMany(s => s.Items).ToList();

        Assert.DoesNotContain(items, i => i.Number is 9001 or 9002);
        var item = Assert.Single(items, i => i.Number == 9003);
        Assert.Equal((2, null), (item.Done, item.Now));
    }

    [Fact]
    public async Task AClosedIssueIsDone_UnlessItWasNotPlanned()
    {
        var issues = Issues();
        var done = Issue(9001, "OWNER");
        done["state"] = "closed";
        done["state_reason"] = "completed";
        done["milestone"] = new JsonObject { ["title"] = "Website 1.33.x" };
        var dropped = Issue(9002, "OWNER");
        dropped["state"] = "closed";
        dropped["state_reason"] = "not_planned";
        dropped["milestone"] = new JsonObject { ["title"] = "Website 1.33.x" };
        issues.Add(done);
        issues.Add(dropped);

        var items = (await ViewAsync(issues, Milestones())).Stops.SelectMany(s => s.Items).ToList();

        Assert.Equal(5, Assert.Single(items, i => i.Number == 9001).Done);
        Assert.DoesNotContain(items, i => i.Number == 9002);
    }

    [Fact]
    public async Task ACollaboratorCounts_ADuplicateDoesNot_AndAMilestoneOfNeitherLaneLeavesItsIssueOut()
    {
        var helper = Issue(9001, "COLLABORATOR");
        var twice = Issue(9002, "OWNER");
        twice["state"] = "closed";
        twice["state_reason"] = "duplicate";
        twice["milestone"] = Milestone("Website 9.0", "open", null);
        var elsewhere = Issue(9003, "OWNER");
        elsewhere["milestone"] = Milestone("Someday", "open", null);
        var long_ = "Website " + new string('9', 100);
        var cut = Issue(9004, "OWNER");
        cut["milestone"] = Milestone(long_, "open", null);

        var view = await ViewAsync([helper, twice, elsewhere, cut], new JsonArray(Milestone(long_, "open", null)));

        // The long title is cut the same way on the milestone and on its issue, so the two still meet.
        Assert.Equal([9001, 9004], view.Stops.SelectMany(s => s.Items).Select(i => i.Number).Order());
        Assert.Contains(view.Stops, s => s.FullName.Length == 60 && s.Items.Single().Number == 9004);
    }

    [Fact]
    public async Task WhatTheAppBrought_IsOnlyWhatIsDone()
    {
        var done = Issue(9001, "OWNER");
        done["milestone"] = Milestone("App 0.2", "closed", null);
        done["state"] = "closed";
        var open = Issue(9002, "OWNER");
        open["milestone"] = Milestone("App 0.2", "closed", null);
        open["body"] = Body("_No response_", "xx ").Replace("One sentence.", "Still open.", StringComparison.Ordinal);

        var view = await ViewAsync([done, open], new JsonArray(Milestone("App 0.2", "closed", null)));

        Assert.Equal(["One sentence."], Assert.Single(view.Lanes[1].Stops).Notes);
    }

    [Fact]
    public void NotesForOperators_AreNoNewsOfTheWebsite()
    {
        var html = ReleaseMarkdown.ToSafeHtml("## Highlights\n* News for climbers\n\n### For people who run Blocwerk\n* Database: no migration\n");
        var view = RoadmapView.Of(new RoadmapData([], []), [new ReleaseNote("v2.0.0", "2.0.0", null, false, "https://github.com", html)]);

        Assert.Contains("whatsnew-operators", html, StringComparison.Ordinal);
        Assert.Equal(["News for climbers"], view.Lanes[0].Stops[0].Notes);
    }

    [Fact]
    public async Task ReleasesStandByNumber_AClosedOneIsNotComing_AndTheAppsLastClosedOneIsOut()
    {
        var milestones = new JsonArray(
            Milestone("Website 1.10", "open", null),
            Milestone("Website 1.9", "open", null),
            Milestone("Website 1.8", "closed", "2026-10-01T00:00:00Z"),
            Milestone("App 0.2", "closed", "2026-11-05T00:00:00Z"),
            Milestone("App 0.1", "closed", "2026-09-05T00:00:00Z"),
            Milestone("Someday", "open", null));

        var view = await ViewAsync([], milestones);

        Assert.Equal(["1.31.1", "1.9", "1.10"], view.Lanes[0].Stops.Select(s => s.Name));
        var app = Assert.Single(view.Lanes[1].Stops);
        Assert.Equal(("0.2", RoadmapStopKind.Out, new DateOnly(2026, 11, 5)), (app.Name, app.Kind, app.Day));
    }

    [Fact]
    public async Task ADay_IsSaidAsWritten_AndOneThatIsOverIsNeverNamed()
    {
        var view = await ViewAsync(Issues(), Milestones());
        var next = view.Chosen("website-1.32.x")!;

        Assert.Equal("planned for 2 January", RoadmapWords.When(next, Today));
        Assert.Equal("planned for 2 January", RoadmapWords.When(next, new DateOnly(2027, 1, 2)));
        Assert.Equal("soon", RoadmapWords.When(next, new DateOnly(2027, 1, 3)));
        Assert.DoesNotContain("January", RoadmapWords.About(next, new DateOnly(2027, 1, 3)), StringComparison.Ordinal);
        Assert.Equal("no date yet", RoadmapWords.When(view.Chosen("website-1.33.x")!, Today));
    }

    [Fact]
    public async Task AScriptInATitle_StaysText_AndLongTextIsCut()
    {
        var issue = Issue(9001, "OWNER");
        issue["title"] = "[ROADMAP] <script>alert(1)</script> " + new string('a', 300);

        var item = (await ViewAsync([issue], Milestones())).Stops.SelectMany(s => s.Items).Single();

        // Kept as plain text: the page's Razor encodes it, which the browser test looks at.
        Assert.StartsWith("<script>alert(1)</script> a", item.Title, StringComparison.Ordinal);
        Assert.Equal(120, item.Title.Length);
    }

    [Fact]
    public async Task WithoutAnAnswer_ThereIsNothing_AndAFailureIsNotAskedAgainAtOnce()
    {
        var github = new FakeGitHubReleases(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        using var service = Service(github);

        Assert.Null(await service.GetAsync());
        Assert.Null(await service.GetAsync());
        Assert.Equal(2, github.Requests.Count);
    }

    [Fact]
    public async Task TheRepositorySettingIsUsed_AndOnlyRoadmapIssuesAreAsked()
    {
        var github = new FakeGitHubReleases(_ => FakeGitHubReleases.Json(Array.Empty<object>()));
        using var service = Service(github, "someone/else");

        await service.GetAsync();

        var asked = github.Requests.Select(r => r.RequestUri!.PathAndQuery).Order().ToList();
        Assert.Equal("/repos/someone/else/issues?labels=roadmap&state=all&sort=updated&direction=desc&per_page=100&page=1", asked[0]);
        Assert.Equal("/repos/someone/else/milestones?state=all&per_page=100&page=1", asked[1]);
    }

    private static GitHubRoadmapService Service(FakeGitHubReleases github, string repository = ReleaseNotesOptions.DefaultRepository) =>
        new(github, Options.Create(new ReleaseNotesOptions { Repository = repository }), NullLogger<GitHubRoadmapService>.Instance);

    private static async Task<RoadmapView> ViewAsync(JsonArray issues, JsonArray milestones)
    {
        var github = new FakeGitHubReleases(request => FakeGitHubReleases.Json(
            request.RequestUri!.AbsolutePath.EndsWith("/issues", StringComparison.Ordinal) ? issues
            : request.RequestUri.AbsolutePath.EndsWith("/milestones", StringComparison.Ordinal) ? milestones
            : Fixture("releases")));
        using var service = Service(github);
        using var releases = new GitHubReleaseNotesService(
            github, Options.Create(new ReleaseNotesOptions()), NullLogger<GitHubReleaseNotesService>.Instance);

        return RoadmapView.Of((await service.GetAsync())!, (await releases.GetAsync()).Releases);
    }

    private static JsonArray Issues() => Fixture("roadmap");

    private static JsonArray Milestones() => Fixture("milestones");

    private static JsonArray Fixture(string name) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Roadmap", $"{name}.json")))!.AsArray();

    private static JsonObject Issue(int number, string association) => new()
    {
        ["number"] = number,
        ["title"] = $"[ROADMAP] Item {number}",
        ["body"] = Body("Now it is being built.", "x   "),
        ["state"] = "open",
        ["author_association"] = association,
    };

    // The second and third marks: "xx " ticks two steps, "x   " one.
    private static string Body(string now, string marks)
    {
        var ticks = marks.PadRight(5)[..5];
        var names = new[] { "Agreed", "Built", "Reviewed", "On main", "Released" };
        var progress = string.Join('\n', names.Select((name, i) => $"- [{ticks[i]}] {name}"));
        return $"### Area\n\nWebsite\n\n### Summary\n\nOne sentence.\n\n### Now\n\n{now}\n\n### Progress\n\n{progress}\n\n### Details\n\n_No response_\n";
    }

    private static JsonObject Milestone(string title, string state, string? due) =>
        new() { ["title"] = title, ["state"] = state, ["due_on"] = due };
}
