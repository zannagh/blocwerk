// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The answer of <c>GET …/grade-disputes</c>.</summary>
/// <param name="Disputes">The disputed grades, ordered by boulder and number of laps.</param>
public sealed record DeviceGradeDisputes(IReadOnlyList<DeviceGradeDispute> Disputes);
