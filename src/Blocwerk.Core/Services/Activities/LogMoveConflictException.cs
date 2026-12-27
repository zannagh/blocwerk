// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>A move that kept losing to another change of the same climb or entry. Nothing was written.</summary>
/// <param name="inner">The last conflict, if one was thrown.</param>
public sealed class LogMoveConflictException(Exception? inner)
    : InvalidOperationException(Text, inner)
{
    /// <summary>What the climber is told.</summary>
    public const string Text = "The climb changed meanwhile. Please try again.";
}
