// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>One session of an activity: live, or added afterwards as a past one. <see cref="EndedAt"/> is null while it is open.</summary>
public record ActivitySession(Guid Id, bool AddedAfterwards, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);
