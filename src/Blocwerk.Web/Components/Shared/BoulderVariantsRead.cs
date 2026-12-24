// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The rest of a boulder's family as its page read it.</summary>
/// <param name="BoulderId">Whose family it is.</param>
/// <param name="Family">The parent and the variants, without the boulder itself.</param>
public sealed record BoulderVariantsRead(Guid BoulderId, IReadOnlyList<BoulderVariantView> Family);
