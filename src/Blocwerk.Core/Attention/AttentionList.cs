// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Attention;

/// <summary>What waits.</summary>
/// <param name="Entries">The entries, in the page's order.</param>
/// <param name="MoreReports">Open reports beyond the oldest ones in <paramref name="Entries"/>.</param>
public sealed record AttentionList(IReadOnlyList<AttentionEntry> Entries, int MoreReports = 0)
{
    /// <summary>Nothing waits.</summary>
    public static readonly AttentionList Empty = new([]);

    /// <summary>Gets how many wait; the same number the badge counts.</summary>
    public int Count => Entries.Count + MoreReports;
}
