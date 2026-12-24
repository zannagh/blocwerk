// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Web.Components.Shared.ModelCheck;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>Where the surfaces, names and numbers stand in the drawing of a scan's 3D model, and what is said about them.</summary>
public sealed class ModelCheckDrawingTests
{
    [Fact]
    public void TheView_HoldsThePiecesToo_AndUpIsUp()
    {
        var piece = ModelCheckProposals.Piece("u0", front: [[-500, 2600], [0, 2600], [0, 3600], [-500, 3600]]);
        var view = new ModelCheckView(ModelCheckProposals.With(piece));

        Assert.Equal((3500, 3600), (view.Width, view.Height));
        Assert.Equal("0,1000 500,1000 500,0 0,0", view.Corners(piece));
        var at = view.Middle(piece)!.Value;
        Assert.Equal((7.14, 13.89, 14.29), (Math.Round(at.X, 2), Math.Round(at.Y, 2), Math.Round(at.Width, 2)));
    }

    [Fact]
    public void ASurfaceSeenFromItsEdge_HasAMiddle_AndOneWithoutAnOutlineHasNone()
    {
        var edge = ModelCheckProposals.Piece("u0", front: [[3000, 0], [3000, 0], [3000, 2000], [3000, 2000]]);
        var none = ModelCheckProposals.Piece("u1", front: []);
        var view = new ModelCheckView(ModelCheckProposals.With(edge, none));

        var at = view.Middle(edge)!.Value;
        Assert.Equal((100, 61.54, 0), (at.X, Math.Round(at.Y, 2), at.Width));
        Assert.Null(view.Middle(none));
        Assert.Empty(view.Corners(none));
    }

    [Fact]
    public void AModelWithoutAnyOutline_StillHasAView()
    {
        var view = new ModelCheckView(ModelCheckProposals.With() with { Facets = [] });

        Assert.Equal((1, 1), (view.Width, view.Height));
    }

    [Fact]
    public void Numbers_HaveAPoint_WhateverTheLanguage()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            Assert.Equal("12.35", ModelCheckView.N(12.346));
            Assert.Equal("1.00 × 2.00 m", ModelCheckWords.Size(ModelCheckProposals.Piece("u0")));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(30.2, "30° overhang")]
    [InlineData(0.4, "vertical")]
    [InlineData(-8.0, "8° slab")]
    [InlineData(null, "3.00 × 2.60 m")]
    public void ASurface_SaysHowItLeans(double? angle, string end) =>
        Assert.EndsWith(end, ModelCheckWords.Surface(ModelCheckProposals.Facet("0", "Main surface", 3000, 2600, [], angle)));

    [Fact]
    public void APiece_SaysWhyItIsAsked_AndWhyItMayLookNarrow()
    {
        Assert.Equal("The scan is not sure: no holds.", ModelCheckWords.Doubt(ModelCheckProposals.Piece("u0")));
        Assert.Equal("The scan is not sure about it.", ModelCheckWords.Doubt(ModelCheckProposals.Piece("u0", " ")));
        Assert.EndsWith("It is turned to the side, so it looks narrow in the picture.", ModelCheckWords.Doubt(ModelCheckProposals.Piece("u0", front: [[0, 0], [400, 0], [400, 2000]])));
        Assert.EndsWith("It cannot be shown in the picture.", ModelCheckWords.Doubt(ModelCheckProposals.Piece("u0", front: [])));
    }

    [Fact]
    public void Warnings_NameTheSurface_AndLeaveOutWhatAPieceAsksAnyway()
    {
        var proposal = ModelCheckProposals.With() with
        {
            Warnings = ["surface 0: the scan stops along 2.6 m of its edge; the wall may go on there", "surface 9: unknown", "not sure if wall: 2.0 m2 (no holds)", " "],
        };

        Assert.Equal(
            ["Main surface: the scan stops along 2.6 m of its edge; the wall may go on there.", "Surface 9: unknown."],
            ModelCheckWords.Warnings(proposal, []));
    }

    [Fact]
    public void EveryState_HasItsSentence()
    {
        Assert.Null(ModelCheckWords.Sentence(ScanModelCheckState.Waits));
        var said = Enum.GetValues<ScanModelCheckState>().Where(s => s != ScanModelCheckState.Waits).Select(ModelCheckWords.Sentence).ToList();
        Assert.All(said, s => Assert.False(string.IsNullOrEmpty(s)));
        Assert.Equal(said.Count, said.Distinct().Count());
    }
}
