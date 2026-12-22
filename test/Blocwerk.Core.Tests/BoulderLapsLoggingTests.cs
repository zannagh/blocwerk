// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Shared.Ui.Styles;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Picking the laps of a circuit when logging: the list shows each number with the grade it counts at, only the results
/// that finish laps read it, any other boulder has none, and the kiosk carries the number through the sign-in.
/// </summary>
public sealed class BoulderLapsLoggingTests
{
    private static readonly Guid Boulder = Guid.NewGuid();

    [Fact]
    public async Task ACircuit_ListsTheLapsWithTheirGrades_AndSendAndFlashReadTheList()
    {
        var html = await BarAsync(["6A", "6B"]);

        Assert.Contains(">1 lap · 5<", Decoded(html));
        Assert.Contains(">2 laps · 6A<", Decoded(html));
        Assert.Contains(">3 laps · 6B<", Decoded(html));
        Assert.Contains(">4 laps · 6B<", Decoded(html)); // more than graded: the last grade
        Assert.Contains($"id=\"bw-laps-{Boulder}\"", html);
        Assert.Equal(2, html.Split($"data-bw-laps=\"#bw-laps-{Boulder}\"").Length - 1); // Send and Flash, not Attempt
        Assert.DoesNotContain("data-bw-laps", html[..html.IndexOf("data-bw-type=\"Send\"", StringComparison.Ordinal)]);
    }

    [Fact]
    public async Task AnyOtherBoulder_ShowsNoLaps()
    {
        foreach (var lapGrades in new List<string>?[] { null, [] })
        {
            var html = await BarAsync(lapGrades);

            Assert.Contains("data-bw-type=\"Send\"", html);
            Assert.DoesNotContain("lap", html);
        }
    }

    [Theory]
    [InlineData("5", "6A,6B", "5–6B")]
    [InlineData(null, "6A", "6A")]
    [InlineData("5", null, "5")]
    [InlineData(null, null, null)]
    public void AShortLabel_ShowsACircuitsRange(string? grade, string? lapGrades, string? expected) =>
        Assert.Equal(expected, LapGrades.Label(grade, lapGrades?.Split(',')));

    [Fact]
    public async Task TheBoulderPage_ListsAGradePerLap_ForACircuitOnly()
    {
        static Task<string> Table(List<string>? lapGrades) => OverlaySnapshotRenderer.RenderAsync<LapGradeTable>(new()
        {
            [nameof(LapGradeTable.Grade)] = "5",
            [nameof(LapGradeTable.LapGrades)] = lapGrades,
        });

        var html = await Table(["6A", "6B"]);

        Assert.Equal(3, html.Split("<dt>").Length - 1);
        Assert.Contains("<dt>3 laps</dt>", html);
        Assert.DoesNotContain("<dl", await Table(null));
    }

    [Fact]
    public void TheKiosksPendingAscent_KeepsItsLapsInTheUrl()
    {
        var user = Guid.NewGuid();

        Assert.Equal(
            $"&pendingBoulderId={Boulder}&pendingType=Send&pendingUserId={user}&pendingLaps=3",
            new KioskPendingAction(Boulder, user, "Send", 3).QueryTail());
        Assert.DoesNotContain("pendingLaps", new KioskPendingAction(Boulder, user, "Send").QueryTail());
    }

    private static string Decoded(string html) => System.Net.WebUtility.HtmlDecode(html);

    private static Task<string> BarAsync(List<string>? lapGrades) => OverlaySnapshotRenderer.RenderAsync<BoulderAttemptBar>(new()
    {
        [nameof(BoulderAttemptBar.BoulderId)] = Boulder,
        [nameof(BoulderAttemptBar.Grade)] = "5",
        [nameof(BoulderAttemptBar.LapGrades)] = lapGrades,
    });
}
