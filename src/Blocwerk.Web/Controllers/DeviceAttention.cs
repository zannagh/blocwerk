// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The entries that wait for the caller.</summary>
/// <param name="Count">How many wait.</param>
/// <param name="Entries">The entries, grouped, the longest waiting first.</param>
/// <param name="MoreReports">Open reports beyond the oldest ones among the entries.</param>
public sealed record DeviceAttention(int Count, IReadOnlyList<DeviceAttentionEntry> Entries, int MoreReports);
