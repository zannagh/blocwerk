// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>An activity's start and end, and where they came from.</summary>
public readonly record struct ActivityTimeSpan(DateTimeOffset Start, DateTimeOffset End, ActivityTimeSource Source);
