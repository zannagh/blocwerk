// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.State;

/// <summary>
/// Whether one live boulder page is just being replaced by the next. Blazor then disposes the old one and starts the new one
/// in the same step, and the old boulder stays on the screen, under the new address, until the new page draws. Per visitor.
/// </summary>
public sealed class BoulderPageTurn
{
    /// <summary>Gets a value indicating whether a boulder page was left in this very step.</summary>
    public bool LeftJustNow { get; private set; }

    /// <summary>Called by the page that goes, on the renderer's dispatcher.</summary>
    /// <returns>Done when the step is over: what waits on the dispatcher runs after it.</returns>
    public async Task LeaveAsync()
    {
        LeftJustNow = true;
        await Task.Yield();
        LeftJustNow = false;
    }
}
