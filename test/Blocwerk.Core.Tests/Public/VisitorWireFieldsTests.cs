// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Web.Endpoints;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// What an app is sent about the people of a public wall (<see cref="VisitorWallEndpoint"/>), field by field: a field
/// added to one of these records fails here until somebody decides it. None is an id, and none is a time of day.
/// </summary>
public sealed class VisitorWireFieldsTests
{
    private static readonly Type[] Sent =
    [
        typeof(VisitorWallResponse), typeof(VisitorBoulderResponse), typeof(VisitorActivityRow), typeof(VisitorCommentRow), typeof(VisitorScoreRow),
    ];

    private static readonly string[] Decided =
    [
        "VisitorWallResponse.Activity", "VisitorWallResponse.Members", "VisitorWallResponse.Leaderboard", "VisitorWallResponse.View3D",
        "VisitorBoulderResponse.Comments", "VisitorBoulderResponse.Activity",

        // Name is the person's by consent, else this answer's made-up one; MadeUp says which. On is a day.
        "VisitorActivityRow.Type", "VisitorActivityRow.On", "VisitorActivityRow.Name", "VisitorActivityRow.MadeUp",
        "VisitorActivityRow.Tick", "VisitorActivityRow.Boulder", "VisitorActivityRow.Grade",
        "VisitorCommentRow.Name", "VisitorCommentRow.MadeUp", "VisitorCommentRow.Text", "VisitorCommentRow.On",
        "VisitorScoreRow.Name", "VisitorScoreRow.MadeUp", "VisitorScoreRow.HardestSend", "VisitorScoreRow.Score",
    ];

    [Fact]
    public void EveryFieldSent_IsDecided_AndNoneIsAnIdOrATime()
    {
        var fields = Sent.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (Key: $"{t.Name}.{p.Name}", Type: Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType))).ToList();

        Assert.Equal(Decided.Order(), fields.Select(f => f.Key).Order());
        Assert.DoesNotContain(fields, f => f.Type == typeof(Guid) || f.Type == typeof(DateTime) || f.Type == typeof(DateTimeOffset) || f.Type == typeof(TimeOnly));
    }
}
