// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Web.Controllers;

/// <summary>The newest comments of a boulder in a gym's section.</summary>
/// <param name="Comments">
/// Newest first, in the shape of a wall's comments document. <c>author.id</c> is set on the caller's own and on a deleted
/// account's only: everybody else comes under a name and no account.
/// </param>
/// <param name="Total">How many there are for the caller; more than listed means a larger <c>limit</c> answers more.</param>
public sealed record DeviceSectionComments(IReadOnlyList<CommentsDocumentComment> Comments, int Total);
