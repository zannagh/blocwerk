// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Public;

/// <summary>One activity row a guest of a public wall reads.</summary>
/// <param name="Type">What happened.</param>
/// <param name="On">The day (UTC) it happened, for a climb the day it was climbed; never the time.</param>
/// <param name="Person">Who did it, as this visit shows them.</param>
/// <param name="Tick">For a climb, how it went.</param>
/// <param name="Boulder">The boulder's name, which is public.</param>
/// <param name="Grade">The boulder's grade, or null.</param>
public sealed record PublicGuestActivity(ActivityType Type, DateOnly On, GuestIdentity Person, AttemptType? Tick, string Boulder, string? Grade);
