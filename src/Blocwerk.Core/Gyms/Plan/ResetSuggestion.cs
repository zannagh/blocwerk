// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>A day as long after a section's last reset as the time before.</summary>
/// <param name="Day">The day; never set by itself.</param>
/// <param name="Weeks">How many weeks lay between the last two resets.</param>
public sealed record ResetSuggestion(DateOnly Day, int Weeks);
