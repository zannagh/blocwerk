// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.ModelCheck;

namespace Blocwerk.Core.Tests.Scan.ModelCheck;

/// <summary>The answers about a scan's 3D model: none is given by itself, and what the browser kept is believed only when it fits.</summary>
public sealed class ModelCheckAnswersTests
{
    [Fact]
    public void NoPieceHasAnAnswerByItself()
    {
        var answers = Create();

        Assert.Equal(["u0", "u1"], answers.Open.Select(p => p.Id));
        Assert.Null(answers["u0"]);
    }

    [Fact]
    public void TheDecision_NamesTheModelAndThePiecesToKeep_AndAnAngleOnlyWhenItWasChanged()
    {
        var answers = Create();
        answers.Answer("u1", true);
        answers.Answer("u0", false);

        var measured = answers.ToConfirmation();
        answers.Turn(31);
        var changed = answers.ToConfirmation();

        Assert.Empty(answers.Open);
        Assert.Equal((null, answers.ModelId), (measured.AngleDeg, measured.ModelId));
        Assert.Equal(["u1"], measured.KeepUnsure!);
        Assert.Equal(31, changed.AngleDeg);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(95, 90)]
    [InlineData(45, 45)]
    public void TheAngle_StaysWithinWhatTheServiceTakes(int asked, int set)
    {
        var answers = Create();

        answers.Turn(asked);

        Assert.Equal(set, answers.Angle);
    }

    [Fact]
    public void AnAngleTheScanDidNotFind_IsOpen_AndSentAlsoWhenItIsWhatTheSliderBeganWith()
    {
        var proposal = ModelCheckProposals.With() with { AngleDeg = 0 };
        var answers = new ModelCheckAnswers(proposal, askAngle: true, startAngle: 25);
        var untouched = new ModelCheckAnswers(proposal, askAngle: true, startAngle: 25);
        Assert.True(untouched.Read(answers.Write()));
        Assert.True(answers.AngleOpen && untouched.AngleOpen);

        answers.Turn(25);

        Assert.Equal((false, 25), (answers.AngleOpen, answers.ToConfirmation().AngleDeg));
        Assert.True(untouched.Read(answers.Write()));
        Assert.Equal((false, 25), (untouched.AngleOpen, untouched.Angle));
        Assert.False(new ModelCheckAnswers(proposal).Read(new ModelCheckAnswers(proposal, askAngle: true).Write()));
    }

    [Fact]
    public void KeptAnswers_ComeBack()
    {
        var proposal = ModelCheckProposals.With(ModelCheckProposals.Piece("u0"), ModelCheckProposals.Piece("u1"), ModelCheckProposals.Piece("u2"));
        var before = new ModelCheckAnswers(proposal);
        before.Answer("u0", false);
        before.Answer("u2", true);
        before.Turn(41);
        var after = new ModelCheckAnswers(proposal);

        Assert.True(after.Read(before.Write()));

        Assert.Equal((false, null, true, 41), (after["u0"], after["u1"], after["u2"], after.Angle));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["u0"]}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["u0"],"leave":null}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":[null],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":"20","keep":["u0"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":20.5,"keep":["u0"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":-1,"keep":["u0"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":91,"keep":["u0"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["u7"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["U0"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["u0","u0"],"leave":[]}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["u0"],"leave":["u0"]}""")]
    [InlineData("""{"model":"MODEL","angle":20,"keep":["u0"],"leave":[],"more":1}""")]
    [InlineData("""{"model":"5d0d7c0e-5a53-4a6e-9f0c-0d8b0c7f2a11","angle":20,"keep":["u0"],"leave":[]}""")]
    public void AnythingThatDoesNotFit_IsIgnoredAsAWhole(string? kept)
    {
        var answers = Create();
        answers.Answer("u1", true);

        Assert.False(answers.Read(kept?.Replace("MODEL", answers.ModelId.ToString())));

        Assert.Equal((null, true, 30), (answers["u0"], answers["u1"], answers.Angle));
    }

    [Fact]
    public void TheSameText_FitsWhenItIsAboutThisModel()
    {
        var answers = Create();

        Assert.True(answers.Read($$"""{"model":"{{answers.ModelId}}","angle":20,"keep":["u0"],"leave":[]}"""));

        Assert.Equal((true, 20), (answers["u0"], answers.Angle));
    }

    private static ModelCheckAnswers Create() => new(ModelCheckProposals.With(ModelCheckProposals.Piece("u0"), ModelCheckProposals.Piece("u1")));
}
