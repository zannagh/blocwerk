// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.Toolbar;

/// <summary>A press on a tool, with what the person saw when they pressed (wall-tool-press.js).</summary>
public sealed class ToolPressEventArgs : EventArgs
{
    /// <summary>
    /// Whether the button was shown as the tool in use. The server cannot know: it may have changed the tool by itself a
    /// moment before, and the press was on its way already.
    /// </summary>
    public bool WasOn { get; set; }
}
