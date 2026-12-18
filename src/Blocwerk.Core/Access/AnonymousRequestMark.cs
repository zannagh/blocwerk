// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>
/// Whether the current request was marked anonymous by the request pipeline. Scoped: the context factory reads it when it
/// makes a context. Only the pipeline sets it, and only for anonymous reads; sign-in, pairing and every other request
/// that writes without a user is never marked.
/// </summary>
public sealed class AnonymousRequestMark
{
    /// <summary>True once the pipeline marked the request.</summary>
    public bool IsMarked { get; private set; }

    /// <summary>Marks the request: every context made from here on refuses saves.</summary>
    public void Mark() => IsMarked = true;

    /// <summary>
    /// Lifts the mark. Only a circuit does this, when its visitor leaves a share page for a page that may write (the circuit
    /// outlives one page, a request does not).
    /// </summary>
    public void Clear() => IsMarked = false;
}
