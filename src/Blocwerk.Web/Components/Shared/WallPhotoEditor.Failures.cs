// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>A script the editor called failed: the editor goes on, and the log says so, once per editor. Not where the photo is only looked at.</summary>
public partial class WallPhotoEditor
{
    private bool scriptFailureLogged;

    private void LogScriptFailure(JSException failure)
    {
        if (scriptFailureLogged || !CanEdit)
        {
            return;
        }

        scriptFailureLogged = true;
        MergeSplitLogger.LogWarning("A script the wall editor needs failed on wall {WallId}: {Message}", WallId, BrowserErrorText.Clean(failure.Message));
    }
}
