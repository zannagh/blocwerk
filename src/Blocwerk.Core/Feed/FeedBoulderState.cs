// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Feed;

/// <summary>A boulder's visibility state as it is when a row about it is delivered.</summary>
/// <param name="IsDraft">Whether it is a draft now.</param>
/// <param name="IsArchived">Whether it is archived now.</param>
/// <param name="CreatedByUserId">Who added it, who may see it while it is a draft in a gym's section.</param>
/// <param name="IsTakenDown">Whether it was taken down, which hides it in a section like a draft.</param>
public sealed record FeedBoulderState(bool IsDraft, bool IsArchived, Guid? CreatedByUserId = null, bool IsTakenDown = false);
