// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The grade discussion of a boulder as its page read it.</summary>
/// <param name="BoulderId">Whose discussion it is.</param>
/// <param name="Threads">One per disputed number of laps.</param>
public sealed record GradeDiscussionRead(Guid BoulderId, IReadOnlyList<GradeDisputeThread> Threads);
