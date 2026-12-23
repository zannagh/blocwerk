// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The newest comments of a boulder as its page read them.</summary>
/// <param name="BoulderId">Whose comments they are.</param>
/// <param name="Items">The first page of the list.</param>
/// <param name="Total">How many there are in all.</param>
public sealed record CommentsRead(Guid BoulderId, IReadOnlyList<BoulderComment> Items, int Total);
