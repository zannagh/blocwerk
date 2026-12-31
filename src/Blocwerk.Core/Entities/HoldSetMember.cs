// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>
/// One hold of a set. A hold on a wall names it by <paramref name="Id"/> (<see cref="Hold.SetMemberId"/>), never by name or
/// position: a rename keeps the id, a removed one is never used again, so no hold is ever silently moved to another one.
/// </summary>
/// <param name="Id">Stable for as long as the member is in the set.</param>
/// <param name="Name">Free text, such as "Hold A" or "3/12".</param>
public sealed record HoldSetMember(Guid Id, string Name);
