// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>A browser with nobody signed in, on a Wall Training page.</summary>
internal sealed class FakeTrainingVisitor : ITrainingVisitor
{
    public bool IsGuest { get; init; } = true;

    public string? Secret { get; set; }

    public int? AcceptedNotice { get; set; } = TrainingNotice.Version;

    public string? UnclaimedSecret { get; init; }

    public void Remember(string secret) => Secret = secret;
}
