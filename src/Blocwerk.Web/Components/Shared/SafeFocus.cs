// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Puts the focus on an element where that is still possible. Focusing is a nicety: an element that went away in the
/// meantime makes Blazor throw, and thrown from a render that ends the whole session.
/// </summary>
public static class SafeFocus
{
    public static async Task TryAsync(ElementReference element)
    {
        try
        {
            await element.FocusAsync();
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
        }
    }
}
