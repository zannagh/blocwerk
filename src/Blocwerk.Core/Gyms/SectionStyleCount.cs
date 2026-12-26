// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A style climbers named on a boulder.</summary>
/// <param name="Style">The style.</param>
/// <param name="Count">How many named it.</param>
public sealed record SectionStyleCount(BoulderStyle Style, int Count);
