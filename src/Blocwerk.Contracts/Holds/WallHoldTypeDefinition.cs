// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>A hold type a wall added to the built-in ones.</summary>
/// <param name="Flag">Its bit in a boulder's hold-type value.</param>
/// <param name="Name">The name the wall's admins gave it.</param>
/// <param name="Hidden">Not offered for tagging or browsing; boulders that carry it keep it.</param>
public sealed record WallHoldTypeDefinition(BoulderHoldType Flag, string Name, bool Hidden);
