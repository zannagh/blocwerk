// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Web.Controllers;

/// <summary>The answer of every grade discussion route.</summary>
/// <param name="Discussion">The open discussion of the grade, else the last closed one (its messages only when asked for); null where the grade was never disputed.</param>
public sealed record DeviceGradeDiscussion(GradeDisputeThread? Discussion);
