// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Attention;

/// <summary>
/// What waits for the signed-in person. Each entry comes from the service that owns it, under that service's rights, so
/// nobody reads here what they could not open or answer. Kiosk tablets, visitors and signed-out people get nothing.
/// </summary>
public interface IAttentionService
{
    /// <summary>The entries, in the page's order: by group, the longest waiting first.</summary>
    Task<AttentionList> ListAsync(CancellationToken ct = default);

    /// <summary>The <see cref="AttentionList.Count"/> of <see cref="ListAsync"/>, counted with few queries.</summary>
    Task<int> CountAsync(CancellationToken ct = default);
}
