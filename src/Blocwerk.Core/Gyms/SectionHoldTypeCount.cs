// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A hold type climbers named on a boulder.</summary>
/// <param name="HoldType">The hold type.</param>
/// <param name="Count">How many named it.</param>
public sealed record SectionHoldTypeCount(BoulderHoldType HoldType, int Count);
