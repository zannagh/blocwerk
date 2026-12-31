// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Attention;

namespace Blocwerk.Web.Components.Pages.Attention;

/// <summary>An answer tapped on an entry.</summary>
/// <param name="Entry">The entry as it was shown.</param>
/// <param name="Answer">The answer.</param>
/// <param name="Reason">Why, where the answer needs it.</param>
public sealed record AttentionReply(AttentionEntry Entry, AttentionAnswer Answer, string? Reason = null);
