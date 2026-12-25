// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared.Toolbar;

/// <summary>The events of our own scripts. Blazor finds them by this class's name.</summary>
/// <remarks>Both switches are on: with the last one off, @ontoolpress:stopPropagation was compiled as plain text and did nothing.</remarks>
[EventHandler("ontoolpress", typeof(ToolPressEventArgs), enableStopPropagation: true, enablePreventDefault: true)]
public static class EventHandlers;
