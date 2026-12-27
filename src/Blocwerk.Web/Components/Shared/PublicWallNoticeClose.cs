// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Public;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// What the card of the public wall notice shows while "Got it" is pressed. The card goes at the first press, before the
/// server has answered: a phone that applies the page late would otherwise show a card that is already closed, and the next
/// press would find nothing to close. A press with nothing to close does nothing; a failed close brings the card back.
/// </summary>
internal sealed class PublicWallNoticeClose
{
    private PublicWallNotice? closing;

    /// <summary>Gets the notice that is shown, or null when there is none.</summary>
    public PublicWallNotice? Shown { get; private set; }

    /// <summary>Gets a value indicating whether the last close failed and the card is back.</summary>
    public bool Failed { get; private set; }

    /// <summary>
    /// Gets the number of the card that is shown: it changes when a failed close brings the card back, so that the page gets a new
    /// element (the old one may have been hidden in the browser at the press) and not the same one with the line added.
    /// </summary>
    public int Attempt { get; private set; }

    /// <summary>Shows a notice that was read.</summary>
    public void Show(PublicWallNotice? notice) => Shown = notice;

    /// <summary>Takes the card away and returns what is to be closed, or null when nothing is shown or a close is under way.</summary>
    public PublicWallNotice? Begin()
    {
        if (Shown is not { } notice || closing is not null)
        {
            return null;
        }

        Failed = false;
        closing = notice;
        Shown = null;
        return notice;
    }

    /// <summary>The server closed it.</summary>
    public void Succeeded() => closing = null;

    /// <summary>The server did not: the card comes back, with a line that says so.</summary>
    public void Fail()
    {
        Shown = closing;
        closing = null;
        Failed = true;
        Attempt++;
    }
}
