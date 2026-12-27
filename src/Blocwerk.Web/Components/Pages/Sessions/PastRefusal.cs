// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Sessions;

/// <summary>A refusal of a past session's day or length, in the words the web page shows.</summary>
internal static class PastRefusal
{
    /// <summary>The server's sentence, or a plainer one where the server's is written for the app.</summary>
    /// <param name="refusal">The server's sentence.</param>
    /// <returns>The sentence to show.</returns>
    public static string Words(string refusal) => refusal switch
    {
        SessionService.PastLengthMessage => "A session lasts between 10 minutes and 12 hours.",
        SessionService.PastEndMessage => "This session would end in the future. Please check the start and the length.",
        _ => refusal,
    };
}
