// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>
/// A post refused because the acting account has not agreed to the community rules
/// (<see cref="Entities.User.TermsAcceptedAt"/> is null). Retrying cannot succeed until the person agrees.
/// </summary>
public sealed class TermsNotAcceptedException : Exception
{
    /// <summary>The stable problem code the API answers with (403), for a client to branch on.</summary>
    public const string Code = "terms-not-accepted";

    /// <summary>The refusal as the web and the app show it.</summary>
    public const string Refusal = "Agree to the community rules to post.";

    public TermsNotAcceptedException()
        : base(Refusal)
    {
    }
}
