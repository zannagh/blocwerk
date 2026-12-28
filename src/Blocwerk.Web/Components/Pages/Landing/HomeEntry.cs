// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Landing;

/// <summary>What "/" does for a visitor.</summary>
public enum HomeAnswer
{
    /// <summary>A registered tablet goes to its wall.</summary>
    Kiosk,

    /// <summary>A signed-in person goes to their home gym or wall, or where they were last.</summary>
    SignedIn,

    /// <summary>A device that signed in before goes to the sign-in page.</summary>
    Login,

    /// <summary>The landing page of the official instance, for a first visit.</summary>
    Landing,

    /// <summary>The "Get Started" page every instance has.</summary>
    GetStarted,
}

/// <summary>Chooses what "/" shows. The official instance only changes what a first-time visitor sees; a device that signed in before still goes to sign-in.</summary>
public static class HomeEntry
{
    /// <summary>The answer for one request.</summary>
    /// <param name="officialInstance">The instance is the project's own server.</param>
    /// <param name="isKiosk">A registered tablet that may view a wall.</param>
    /// <param name="isSignedIn">The visitor is signed in.</param>
    /// <param name="returningDevice">The device signed in with "Keep me signed in" before.</param>
    public static HomeAnswer Decide(bool officialInstance, bool isKiosk, bool isSignedIn, bool returningDevice)
    {
        if (isKiosk)
        {
            return HomeAnswer.Kiosk;
        }

        if (isSignedIn)
        {
            return HomeAnswer.SignedIn;
        }

        if (returningDevice)
        {
            return HomeAnswer.Login;
        }

        return officialInstance ? HomeAnswer.Landing : HomeAnswer.GetStarted;
    }
}
