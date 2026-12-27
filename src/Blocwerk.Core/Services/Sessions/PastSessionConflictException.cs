// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Sessions;

/// <summary>A change of a past session that kept losing to another change of it or its entry. Nothing was written.</summary>
/// <param name="inner">The last conflict, if one was thrown.</param>
public sealed class PastSessionConflictException(Exception? inner)
    : InvalidOperationException(Text, inner)
{
    /// <summary>What the climber is told.</summary>
    public const string Text = "The session changed meanwhile. Please try again.";
}
