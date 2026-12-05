// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>
/// bundle.json: the labels of one confirmed version and the facts about them. No user id or name is in it.
/// </summary>
public sealed record BundleDocument
{
    public const string FormatName = "blocwerk-training/1";

    public string Format { get; init; } = FormatName;

    public Guid BundleId { get; init; }

    public Guid ProjectId { get; init; }

    public int Version { get; init; }

    /// <summary>The version this one replaces; null for the first.</summary>
    public int? Replaces { get; init; }

    public DateTimeOffset ConfirmedAt { get; init; }

    public BundleImage Image { get; init; } = null!;

    public BundleRights Rights { get; init; } = null!;

    public TrainingModelInfo? Model { get; init; }

    public bool WholeImageChecked { get; init; }

    public IReadOnlyList<BundleHold> Holds { get; init; } = [];

    public IReadOnlyList<BundleArea> Areas { get; init; } = [];

    public IReadOnlyList<BundleRejection> Rejected { get; init; } = [];
}
