// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>
/// Refused runner keys per address: past <see cref="MaxPerWindow"/> in a <see cref="Window"/>, the runner routes answer 429
/// before they look a key up, so callers without a valid key cannot drive one database lookup per request (the scan file
/// routes allow thousands of requests per address). Bounded to <see cref="MaxAddresses"/> addresses; the oldest windows go
/// first. In process, like the other runner limits.
/// </summary>
/// <param name="now">The clock.</param>
public sealed class RunnerRefusedKeys(Func<DateTimeOffset> now)
{
    /// <summary>The most refused keys an address may send in a window.</summary>
    public const int MaxPerWindow = 20;

    /// <summary>The most addresses tracked.</summary>
    public const int MaxAddresses = 10_000;

    /// <summary>The window.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly Lock sync = new();
    private readonly Dictionary<string, (DateTimeOffset Start, int Count)> refused = [];

    /// <summary>Whether the address has used up its refused keys for now: answer 429 without looking the key up.</summary>
    /// <param name="address">The caller's address.</param>
    /// <returns>True when it must wait.</returns>
    public bool Blocked(string address)
    {
        lock (sync)
        {
            return refused.TryGetValue(address, out var seen) && now() - seen.Start < Window && seen.Count >= MaxPerWindow;
        }
    }

    /// <summary>Counts one refused key from the address.</summary>
    /// <param name="address">The caller's address.</param>
    public void Record(string address)
    {
        lock (sync)
        {
            var at = now();
            if (!refused.TryGetValue(address, out var seen) || at - seen.Start >= Window)
            {
                if (refused.Count >= MaxAddresses)
                {
                    Prune(at);
                }

                refused[address] = (at, 1);
                return;
            }

            refused[address] = (seen.Start, seen.Count + 1);
        }
    }

    /// <summary>Drops the windows that are over, and if none is, the oldest half.</summary>
    private void Prune(DateTimeOffset at)
    {
        var over = refused.Where(r => at - r.Value.Start >= Window).Select(r => r.Key).ToList();
        if (over.Count == 0)
        {
            over = refused.OrderBy(r => r.Value.Start).Take(refused.Count / 2).Select(r => r.Key).ToList();
        }

        over.ForEach(key => refused.Remove(key));
    }
}
