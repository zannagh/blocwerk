// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;

namespace Blocwerk.Core.Tests.PageReads;

/// <summary>The calls a page made into its services, in the order it made them.</summary>
internal sealed class CallLog
{
    private readonly ConcurrentQueue<string> calls = new();

    public void Add(string call) => calls.Enqueue(call);

    /// <summary>What was logged since the last take.</summary>
    public IReadOnlyList<string> Take()
    {
        var taken = new List<string>();
        while (calls.TryDequeue(out var call))
        {
            taken.Add(call);
        }

        return taken;
    }
}
