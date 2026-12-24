// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>What the grade card says when a vote is not saved: a refusal as it is, anything else without its text.</summary>
public class GradeVotesErrorTextTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    public static TheoryData<Exception, string> Failures => new()
    {
        { new UserFacingException(GradeVoteService.ChangedMessage), "That could not be saved: " + GradeVoteService.ChangedMessage },
        { new InvalidOperationException("relation GradeVotes"), "That could not be saved. Try again." },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AFailedVote_IsSaid_WithoutInternals(Exception error, string expected)
    {
        var votes = Substitute.For<IGradeVoteService>();
        var card = new GradeVotes();
        typeof(GradeVotes).GetProperty("Votes", Hidden)!.SetValue(card, votes);
        typeof(GradeVotes).GetProperty("Logger", Hidden)!.SetValue(card, NullLogger<GradeVotes>.Instance);
        Func<Task> save = () => Task.FromException(error);

        await (Task)typeof(GradeVotes).GetMethod("SaveAsync", Hidden)!.Invoke(card, [save])!;

        Assert.Equal(expected, typeof(GradeVotes).GetField("_refusal", Hidden)!.GetValue(card));
    }
}
