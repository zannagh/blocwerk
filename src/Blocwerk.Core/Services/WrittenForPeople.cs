// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;

namespace Blocwerk.Core.Services;

/// <summary>
/// Which errors carry a sentence written for the person using the app. The one list for the pages and for work in the
/// background that keeps its reason for a page. Any other error's text can carry database text, paths or ids.
/// </summary>
public static class WrittenForPeople
{
    /// <summary>Whether the message of <paramref name="ex"/> is always such a sentence; most of the types share no base.</summary>
    public static bool Is(Exception ex) => ex
        is UserFacingException
        or KioskRestrictedException
        or GuestReadOnlyException
        or AnonymousWriteException
        or KioskSettingRefusedException
        or TermsNotAcceptedException
        or ImageRecognitionUnavailableException
        or ContentReportLimitException;

    /// <summary>The sentence of <paramref name="ex"/>, or a general one; the caller logs the error itself.</summary>
    public static string Reason(Exception ex) => Is(ex) ? ex.Message : UserFacingException.GenericMessage;
}
