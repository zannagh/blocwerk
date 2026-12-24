// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Web.Controllers;

/// <summary>The answer of <c>GET …/grade-disputes</c>.</summary>
/// <param name="Disputes">The disputed grades, ordered by boulder and number of laps.</param>
public sealed record DeviceGradeDisputes(IReadOnlyList<DeviceGradeDispute> Disputes)
{
    /// <summary>The app's shape of what the reader found.</summary>
    public static DeviceGradeDisputes From(IReadOnlyList<GradeDispute> found) =>
        new(found.Select(d => new DeviceGradeDispute(d.BoulderId, d.Lap, d.CountsAs)).ToList());
}
