// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of a request to join a public wall.</summary>
public sealed class AccessRequestBody
{
    /// <summary>Gets or sets an optional note to the wall's admins, at most 280 characters.</summary>
    public string? Note { get; set; }

    /// <summary>Gets or sets an optional name to show the admins when the account does not share its info, at most 40 characters.</summary>
    public string? ShownName { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the client told the person that the wall's admins see their account's name and
    /// e-mail address; <c>shownName</c> is then ignored.
    /// </summary>
    public bool ShowsAccount { get; set; }
}
