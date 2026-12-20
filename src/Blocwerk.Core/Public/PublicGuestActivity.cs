// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Public;

/// <summary>One activity row a guest of a public wall may read: what a member who shares their info did, and when.</summary>
/// <param name="Type">What happened.</param>
/// <param name="At">When.</param>
/// <param name="Name">The member's name.</param>
public sealed record PublicGuestActivity(ActivityType Type, DateTimeOffset At, string Name);
