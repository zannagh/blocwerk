// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.WallUndo;

/// <summary>One hold of a boulder, with the boulder's mark on it.</summary>
public sealed record MarkState(Guid Hold, HoldType Type, HoldUsage Usage);
