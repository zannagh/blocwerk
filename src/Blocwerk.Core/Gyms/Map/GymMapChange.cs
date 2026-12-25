// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Map;

/// <summary>One difference between two maps.</summary>
public sealed record GymMapChange(GymMapChangeKind Kind, string What, string? More);
