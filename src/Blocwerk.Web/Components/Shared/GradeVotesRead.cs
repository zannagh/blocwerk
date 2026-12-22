// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The votes of a boulder as its page read them.</summary>
/// <param name="BoulderId">Whose votes they are.</param>
/// <param name="Blocks">The votes.</param>
public sealed record GradeVotesRead(Guid BoulderId, IReadOnlyList<GradeVoteBlock> Blocks);
