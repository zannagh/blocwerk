// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// When the page is replaced by the community-rules agreement (<see cref="TermsNotice"/>): for a signed-in person who
/// has not agreed yet (<see cref="User.TermsAcceptedAt"/> null), on every page but the ones they need to read the rules,
/// reach us or sign out. Never on a kiosk tablet, which acts for somebody else; signed-out and share-link visitors have
/// no account to agree with, and the app's device sessions do not render web pages.
/// </summary>
internal static class TermsGate
{
    /// <summary>Pages that stay open without an agreement, by path segment prefix.</summary>
    private static readonly string[] OpenPaths = ["/terms", "/support", "/privacy", "/about", "/account", "/settings/delete-account"];

    /// <summary>True when <paramref name="user"/> must agree before seeing <paramref name="path"/>.</summary>
    /// <param name="user">The signed-in person, or null when nobody is.</param>
    /// <param name="isKiosk">Whether this is a kiosk tablet's session.</param>
    /// <param name="path">The page's path, base-relative with or without the leading slash.</param>
    /// <returns>Whether the agreement replaces the page.</returns>
    internal static bool Blocks(User? user, bool isKiosk, string path)
    {
        if (user is not { TermsAcceptedAt: null } || isKiosk)
        {
            return false;
        }

        var clean = "/" + path.Split('?', '#')[0].TrimStart('/');
        return !OpenPaths.Any(p => clean.Equals(p, StringComparison.OrdinalIgnoreCase)
                                   || clean.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase));
    }
}
