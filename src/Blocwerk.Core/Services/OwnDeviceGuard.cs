// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Services;

/// <summary>Refuses what a person may only change in their own browser: never at a wall tablet, never with an API key.</summary>
public static class OwnDeviceGuard
{
    /// <summary>Throws where the session is a tablet's or a key's. A missing context means neither.</summary>
    /// <param name="kiosk">The tablet's context.</param>
    /// <param name="apiKeySession">The key's context.</param>
    /// <param name="message">What the tablet says.</param>
    public static void Ensure(IKioskContext? kiosk, IApiKeySessionContext? apiKeySession, string message)
    {
        if (kiosk?.IsKiosk == true)
        {
            throw new KioskRestrictedException(message);
        }

        ApiKeySessionGuard.EnsureNotApiKeySession(apiKeySession);
    }
}
