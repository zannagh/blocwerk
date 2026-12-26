// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>A gym as somebody without an account reads it.</summary>
public sealed record PublicGym(Guid Id, string Name, string Address);
