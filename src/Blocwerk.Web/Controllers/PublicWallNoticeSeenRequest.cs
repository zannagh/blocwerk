// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The person has read the notice.</summary>
/// <param name="AsOf">The <c>asOf</c> of the notice they read.</param>
public sealed record PublicWallNoticeSeenRequest(DateTimeOffset? AsOf);
