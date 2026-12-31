// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>The account runs as many gyms as it may add itself; the next one is suggested.</summary>
public sealed class GymLimitException() : UnauthorizedAccessException(GymService.LimitMessage);
