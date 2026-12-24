// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services;

/// <summary>A pull-up session as it stands.</summary>
public sealed record PullupTotals : TrainingTotals<PullupSession>
{
    /// <summary>The repetitions of all sets together.</summary>
    public required int Repetitions { get; init; }

    /// <inheritdoc/>
    internal override void WriteTo(PullupSession session)
    {
        base.WriteTo(session);
        session.Repetitions = Repetitions;
    }
}
