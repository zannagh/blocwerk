// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>The latest reset of a section that can still be undone.</summary>
/// <param name="At">When it was.</param>
/// <param name="Boulders">How many are in the archive because of it.</param>
public sealed record SectionLastReset(DateTimeOffset At, int Boulders);
