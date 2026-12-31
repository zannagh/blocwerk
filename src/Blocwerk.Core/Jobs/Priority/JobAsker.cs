// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Jobs.Priority;

/// <summary>
/// Who asked for the work the current flow does, as far as the flow knows: their priority counts for the jobs it queues. It
/// follows the async flow; a background worker sets it from what it was handed.
/// </summary>
public static class JobAsker
{
    private static readonly AsyncLocal<Guid?> Ambient = new();

    /// <summary>Gets who asked, or null.</summary>
    public static Guid? Current => Ambient.Value;

    /// <summary>
    /// Notes who asked for the current flow from here on; null or an empty id (a background flow) keeps whoever is noted.
    /// Disposing puts back who was noted before.
    /// </summary>
    public static Scope Begin(Guid? userId)
    {
        var scope = new Scope(Ambient.Value);
        if (userId is { } id && id != Guid.Empty)
        {
            Ambient.Value = id;
        }

        return scope;
    }

    /// <summary>Restores the asker of the enclosing flow.</summary>
    public readonly struct Scope(Guid? previous) : IDisposable
    {
        public void Dispose() => Ambient.Value = previous;
    }
}
