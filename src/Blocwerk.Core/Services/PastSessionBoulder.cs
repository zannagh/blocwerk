// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Services;

/// <summary>A boulder somebody ticks in a session they add afterwards.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="Type">What they did on it.</param>
public sealed record PastSessionBoulder(Guid BoulderId, AttemptType Type);
