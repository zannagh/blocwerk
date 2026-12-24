// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>
/// The status the app gets for each refusal of a grade vote or decision. They are all <see cref="UserFacingException"/>,
/// so the cases by message have to stand before the one that answers every other such refusal with 400.
/// </summary>
public class GradeRefusalStatusTests
{
    [Theory]
    [InlineData(BoulderMemberGuard.NotAMember, 404)]
    [InlineData(BoulderService.GradeDecisionMessage, 403)]
    [InlineData(GradeVoteService.NeedsLogMessage, 403)]
    [InlineData(GradeVoteService.SetterMessage, 403)]
    [InlineData(GradeVoteService.ChangedMessage, 409)]
    [InlineData(BoulderService.WholeGradesOnlyMessage, 400)]
    public void ARefusal_KeepsItsStatusAndItsText(string message, int status)
    {
        var answer = Assert.IsType<ObjectResult>(DeviceBoulderActionRefusal.From(new UserFacingException(message)));

        Assert.Equal(status, answer.StatusCode);
        Assert.Equal(message, Assert.IsType<ApiErrorResponse>(answer.Value).Message);
    }
}
