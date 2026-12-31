// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>
/// The priority of an account (<see cref="Entities.User.JobPriority"/>, 0 to 5) and what it does to a queued job: it is
/// sorted as if it were made priority times a step earlier, so a high priority passes only jobs that are less than that older.
/// </summary>
public static class JobPriority
{
    /// <summary>The lowest priority.</summary>
    public const int Min = 0;

    /// <summary>The highest priority, and what administrators have while theirs is not set.</summary>
    public const int Max = 5;

    /// <summary>The priority an account with <paramref name="role"/> and the stored value has.</summary>
    public static int Effective(IdentityRole role, int? stored) =>
        Math.Clamp(stored ?? (role == IdentityRole.Admin ? Max : Min), Min, Max);

    /// <summary>Where a job made at <paramref name="createdAt"/> stands in its queue.</summary>
    public static DateTimeOffset SortAt(DateTimeOffset createdAt, int priority, TimeSpan step) => createdAt - (priority * step);
}
