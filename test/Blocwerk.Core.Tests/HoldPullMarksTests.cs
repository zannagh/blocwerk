// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Tests.OverlaySnapshots;
using Blocwerk.Shared.Ui.Overlay;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The wall editor's Pull tool on a crowded wall: where a tap goes while a hold is chosen, the direction a tap gives, the
/// notch on the outline, and which marks are drawn.
/// </summary>
public sealed class HoldPullMarksTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();

    [Theory]
    [InlineData(false, false, false, PullTap.None)]
    [InlineData(false, true, false, PullTap.Choose)]
    [InlineData(true, false, false, PullTap.Aim)]
    [InlineData(true, true, false, PullTap.Aim)]
    [InlineData(false, true, true, PullTap.Choose)]
    [InlineData(true, true, true, PullTap.Choose)]
    [InlineData(true, false, true, PullTap.None)]
    public void ATap_GoesToTheChosenHold_NeverToTheHoldUnderIt(bool chosen, bool onHold, bool squeeze, PullTap expected)
    {
        Assert.Equal(expected, PullTapRouting.Route(chosen ? A : null, onHold ? B : null, squeeze));
    }

    [Fact]
    public void ATapOnTheChosenHoldItself_StillBelongsToIt()
    {
        Assert.Equal(PullTap.Aim, PullTapRouting.Route(A, A, squeeze: false));
    }

    [Fact]
    public void ATap_AimsFromTheCentreTowardIt()
    {
        var aim = PullTapRouting.AimAt(0.5, 0.5, 0.02, 0.56, 0.47);

        Assert.NotNull(aim);
        Assert.Equal(0.06, aim.Value.Dx, 9);
        Assert.Equal(-0.03, aim.Value.Dy, 9);
    }

    [Fact]
    public void ATapNearTheCentre_SetsNothing()
    {
        Assert.Null(PullTapRouting.AimAt(0.5, 0.5, 0.02, 0.505, 0.5));
        Assert.Null(PullTapRouting.AimAt(0.5, 0.5, 0.02, double.NaN, 0.5));
        Assert.NotNull(PullTapRouting.AimAt(0.5, 0.5, 0.02, 0.511, 0.5));
    }

    [Fact]
    public void TheOutline_IsReachedOnTheCircle_TheFootsSquare_AndATracedPolygon()
    {
        var d = Math.Sqrt(0.5);
        Assert.Equal(0.02, HoldOutlineReach.Along(null, 0.02, foot: false, d, d), 9);
        Assert.Equal(0.02, HoldOutlineReach.Along(null, 0.02, foot: true, 1, 0), 9);
        Assert.Equal(0.02 / d, HoldOutlineReach.Along(null, 0.02, foot: true, d, d), 9);

        var square = Ring((-0.01, -0.01), (0.03, -0.01), (0.03, 0.01), (-0.01, 0.01));
        Assert.Equal(0.03, HoldOutlineReach.Along(square, 0.02, foot: false, 1, 0), 9);
        Assert.Equal(0.01, HoldOutlineReach.Along(square, 0.02, foot: false, -1, 0), 9);
        Assert.Equal(0.01, HoldOutlineReach.Along(square, 0.02, foot: false, 0, 1), 9);
    }

    [Fact]
    public void AConcaveOutline_IsReachedAtItsOuterEdge()
    {
        // A U open to the top, its centre in the gap: to the right and down the ray crosses an arm or the bar twice, and
        // the outer crossing counts.
        var u = Ring((-0.03, -0.03), (-0.01, -0.03), (-0.01, 0.01), (0.01, 0.01), (0.01, -0.03), (0.03, -0.03), (0.03, 0.03), (-0.03, 0.03));
        Assert.Equal(0.03, HoldOutlineReach.Along(u, 0.02, foot: false, 1, 0), 9);
        Assert.Equal(0.03, HoldOutlineReach.Along(u, 0.02, foot: false, 0, 1), 9);
    }

    [Fact]
    public void TheNotch_SitsOnTheOutline_AndPointsAlongThePull()
    {
        var points = HoldPullGeometry.Notch(0.5, 0.5, 0.02, 0.3, 0, 1.0)!
            .Split(' ').Select(p => p.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).ToArray();

        Assert.Equal(3, points.Length);
        Assert.Equal(53, points[1][0], 6);
        Assert.Equal(50, points[1][1], 6);
        Assert.True(points[0][0] < 52 && points[2][0] < 52, "the base lies on the outline, at x = 52");
        Assert.Null(HoldPullGeometry.Notch(0.5, 0.5, 0.02, 0, 0, 1.0));
    }

    [Fact]
    public async Task OnlyTheChosenHold_HasItsArrowShown_OthersANotchAndAHiddenArrow()
    {
        var c = Guid.NewGuid();
        var html = await RenderMarks(chosen: A, dots: true,
            Mark(A, new DocumentPoint(0, 0.04)), Mark(B, new DocumentPoint(0.04, 0)), Mark(c, null));

        Assert.Single(Occurrences(html, "data-pull-chosen"));
        Assert.Contains($"data-pull-chosen=\"{A}\"", html);
        Assert.Contains($"data-pull-for=\"{B}\"", html);
        Assert.DoesNotContain($"data-pull-for=\"{c}\"", html);
        Assert.Single(Occurrences(html, "class=\"hold-pull-notch\""));
        Assert.Equal(3, Occurrences(html, "data-pull-dot=").Count);
        Assert.Contains("hold-pull-dot chosen", html);
        Assert.Contains("data-pull-layer", html);
    }

    [Fact]
    public async Task ChoosingAnotherHold_RendersAgainWithoutAKeyClash()
    {
        // A hold's hidden arrow and its centre dot are keyed by the hold's id: a re-render (the diff) must not see them
        // as siblings with the same key, which ended the editor's connection on the first drag.
        var html = await OverlaySnapshotRenderer.RenderInStateAsync<HoldPullMarks>(
            new()
            {
                [nameof(HoldPullMarks.Marks)] = new[] { Mark(A, new DocumentPoint(0, 0.04)), Mark(B, new DocumentPoint(0.04, 0)) },
                [nameof(HoldPullMarks.ChosenId)] = A,
                [nameof(HoldPullMarks.Dots)] = true,
                [nameof(HoldPullMarks.DotClick)] = (Func<Guid, EventCallback<MouseEventArgs>>)(_ => default),
            },
            ($"<{nameof(HoldPullMarks.ChosenId)}>k__BackingField", (Guid?)B));

        Assert.Contains($"data-pull-chosen=\"{B}\"", html);
        Assert.Contains($"data-pull-for=\"{A}\"", html);
    }

    [Fact]
    public async Task InSqueezeMode_NoDotsAreDrawn()
    {
        var html = await RenderMarks(chosen: null, dots: false, Mark(A, new DocumentPoint(0, 0.04)));

        Assert.DoesNotContain("data-pull-dot", html);
        Assert.Contains("hold-pull-notch", html);
    }

    [Fact]
    public async Task TheMissingMark_IsCalmForNoColour_AndAmberWhileTheOverlayLooksForIt()
    {
        var calm = await OverlaySnapshotRenderer.RenderAsync<HoldMissingMark>(new()
        {
            [nameof(HoldMissingMark.X)] = 0.5, [nameof(HoldMissingMark.Y)] = 0.5, [nameof(HoldMissingMark.Radius)] = 0.02,
        });
        var strong = await OverlaySnapshotRenderer.RenderAsync<HoldMissingMark>(new()
        {
            [nameof(HoldMissingMark.X)] = 0.5, [nameof(HoldMissingMark.Y)] = 0.5, [nameof(HoldMissingMark.Radius)] = 0.02,
            [nameof(HoldMissingMark.Strong)] = true,
        });

        Assert.Contains("class=\"hold-missing-mark\"", calm);
        Assert.Contains("class=\"hold-missing-mark strong\"", strong);
        Assert.Contains("pointer-events=\"none\"", calm);
        Assert.Contains("role=\"img\" aria-label=\"No colour set\"", calm);
        Assert.Contains("aria-label=\"Missing information\"", strong);

        // On the circle's upper left: 50 - 2·√½.
        Assert.Contains("cx=\"48.59\"", calm);
        Assert.Contains("cy=\"48.59\"", calm);
    }

    [Fact]
    public void Escape_LetsGoOfTheChosenHold()
    {
        var editor = new WallPhotoEditor { CanEdit = true };
        var chosen = typeof(WallPhotoEditor).GetField("pullHoldId", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var escape = typeof(WallPhotoEditor).GetMethod("TryEscape", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var cancellable = typeof(WallPhotoEditor).GetMethod("HasCancellableSubMode", BindingFlags.Instance | BindingFlags.NonPublic)!;
        chosen.SetValue(editor, (Guid?)A);

        Assert.True((bool)cancellable.Invoke(editor, [])!);
        Assert.True((bool)escape.Invoke(editor, ["Escape"])!);
        Assert.Null(chosen.GetValue(editor));
        Assert.False((bool)cancellable.Invoke(editor, [])!);
    }

    private static HoldPullMark Mark(Guid id, DocumentPoint? pull) => new(id, 0.3 + (id.GetHashCode() % 10 * 0.01), 0.5, 0.02, false, null, pull);

    private static IReadOnlyList<DocumentPoint> Ring(params (double X, double Y)[] points) => [.. points.Select(p => new DocumentPoint(p.X, p.Y))];

    private static Task<string> RenderMarks(Guid? chosen, bool dots, params HoldPullMark[] marks) =>
        OverlaySnapshotRenderer.RenderAsync<HoldPullMarks>(new()
        {
            [nameof(HoldPullMarks.Marks)] = marks,
            [nameof(HoldPullMarks.ChosenId)] = chosen,
            [nameof(HoldPullMarks.Dots)] = dots,
            [nameof(HoldPullMarks.DotClick)] = (Func<Guid, EventCallback<MouseEventArgs>>)(_ => default),
        });

    private static List<int> Occurrences(string html, string text)
    {
        var found = new List<int>();
        for (var i = html.IndexOf(text, StringComparison.Ordinal); i >= 0; i = html.IndexOf(text, i + 1, StringComparison.Ordinal))
        {
            found.Add(i);
        }

        return found;
    }
}
