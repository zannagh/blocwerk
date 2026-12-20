// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Public;

/// <summary>One activity row a guest of a public wall may read: what a member who shares their info did, and on which day.</summary>
/// <param name="Type">What happened.</param>
/// <param name="On">The day (UTC) it happened; never the time.</param>
/// <param name="Name">The member's name.</param>
public sealed record PublicGuestActivity(ActivityType Type, DateOnly On, string Name);
