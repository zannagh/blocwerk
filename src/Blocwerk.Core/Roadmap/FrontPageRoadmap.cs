// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WhatsNew;

namespace Blocwerk.Core.Roadmap;

/// <summary>
/// The roadmap as the front page reads it. The front page never waits for GitHub: what was read last is answered at once,
/// and with nothing read yet it waits only <see cref="LongestWait"/>. The reading goes on meanwhile, for the next visitor.
/// </summary>
/// <param name="roadmap">The issues and milestones.</param>
/// <param name="releases">The releases.</param>
public sealed class FrontPageRoadmap(IRoadmapService roadmap, IReleaseNotesService releases)
{
    /// <summary>The longest the front page waits when nothing was read yet.</summary>
    public static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(300);

    private volatile Tuple<RoadmapData, ReleaseFeed>? kept;

    /// <summary>What there is to show, or null when GitHub has not answered in time.</summary>
    /// <returns>The roadmap and the releases.</returns>
    public async Task<(RoadmapData Data, ReleaseFeed Feed)?> GetAsync()
    {
        // No token: a visitor who goes away must not stop the reading. Each read has its own time limit and never throws.
        var read = ReadAsync();
        if (kept is null)
        {
            await Task.WhenAny(read, Task.Delay(LongestWait));
        }

        return kept is { } last ? (last.Item1, last.Item2) : null;
    }

    private async Task ReadAsync()
    {
        var feed = releases.GetAsync();
        if (await roadmap.GetAsync() is { } data)
        {
            kept = Tuple.Create(data, await feed);
        }
    }
}
