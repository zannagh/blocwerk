// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Client.Store;

/// <summary>"Clear offline data". The result lives here, not in the button: a clear can change the state, and with it the notice the button is in.</summary>
public sealed partial class ClientStore
{
    private int clears;

    /// <summary>Gets what came of the last clear.</summary>
    public ClearResult Cleared { get; private set; }

    /// <summary>Gets how long a clear may take before the page answers. The browser's storage calls have no limit of their own.</summary>
    internal TimeSpan ClearLimit { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>The device's partition (and a locked one) go; the store then shows nothing.</summary>
    /// <returns>What came of it; also in <see cref="Cleared"/>, before the store is read again.</returns>
    public async Task<ClearResult> ClearAsync()
    {
        var mine = ++clears;
        Say(ClearResult.None);
        var clearing = source.ClearAsync();
        if (!await EndsInTimeAsync(clearing))
        {
            Say(ClearResult.Slow);
            _ = AnswerLateAsync(clearing, mine);
            return Cleared;
        }

        Say(await clearing);

        // The read can hang on the same storage; it lands whenever it ends.
        await EndsInTimeAsync(RefreshAsync());
        return Cleared;
    }

    private async Task AnswerLateAsync(Task<ClearResult> clearing, int asked)
    {
        var result = await clearing;
        if (asked == clears)
        {
            Say(result);
        }

        await RefreshAsync();
    }

    private async Task<bool> EndsInTimeAsync(Task work)
    {
        using var ended = new CancellationTokenSource();
        var first = await Task.WhenAny(work, Task.Delay(ClearLimit, ended.Token));
        await ended.CancelAsync();
        return first == work;
    }

    private void Say(ClearResult result)
    {
        if (result != Cleared)
        {
            Cleared = result;
            Changed?.Invoke();
        }
    }
}
