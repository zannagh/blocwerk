// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>A gym's one map: its floors.</summary>
public sealed record GymMapDocument(IReadOnlyList<GymMapFloor> Floors);
