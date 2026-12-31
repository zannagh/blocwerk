// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Entities;

/// <summary>
/// One photo a user labels as training data for the hold detector. It is not a wall and no part of one: no wall list,
/// feed, journal or job ever sees it. Only its owner can read it. One made from a wall's panel photo remembers where it
/// came from (<see cref="SourceWallId"/>), so it can be taken back with the wall's agreement.
/// </summary>
public class TrainingProject
{
    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// The account that owns it. Null for a visitor's photo (<see cref="OwnerGuestId"/>), and for one that stayed after
    /// its visitor was forgotten.
    /// </summary>
    public Guid? OwnerUserId { get; set; }

    public User? Owner { get; set; }

    /// <summary>The visitor without an account who owns it; never set together with <see cref="OwnerUserId"/>.</summary>
    public Guid? OwnerGuestId { get; set; }

    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    public TrainingProjectState State { get; set; }

    /// <summary>The stored photo: upright, re-encoded, without any metadata (bare name in the training store).</summary>
    [MaxLength(64)]
    public string ImageFile { get; set; } = string.Empty;

    /// <summary>The copy the editor shows, at most 4096 px wide or high.</summary>
    [MaxLength(64)]
    public string PreviewFile { get; set; } = string.Empty;

    /// <summary>SHA-256 of <see cref="ImageFile"/>, hex.</summary>
    [MaxLength(64)]
    public string ImageHash { get; set; } = string.Empty;

    public int ImageWidth { get; set; }

    public int ImageHeight { get; set; }

    /// <summary>Every byte stored for this project; counts against the owner's quota.</summary>
    public long StoredBytes { get; set; }

    /// <summary>64-bit perceptual hash of the photo, and of its mirror image.</summary>
    public long SimilarityHash { get; set; }

    public long MirrorSimilarityHash { get; set; }

    public double Sharpness { get; set; }

    public TrainingSource Source { get; set; }

    /// <summary>Who gave permission, or what applies for "other".</summary>
    [MaxLength(1000)]
    public string? RightsDetail { get; set; }

    [MaxLength(100)]
    public string? LicenceName { get; set; }

    [MaxLength(4000)]
    public string? LicenceText { get; set; }

    [MaxLength(300)]
    public string? AuthorCredit { get; set; }

    public int? StatementVersion { get; set; }

    public DateTimeOffset? StatementAcceptedAt { get; set; }

    public TrainingDetectionState DetectionState { get; set; }

    [MaxLength(500)]
    public string? DetectionError { get; set; }

    /// <summary>Detection runs started for this photo; past a few it is not tried again, so one photo cannot crash the app in a loop.</summary>
    public int DetectionAttempts { get; set; }

    /// <summary>The wall whose panel photo this is; null for an uploaded photo and once withdrawn.</summary>
    public Guid? SourceWallId { get; set; }

    /// <summary>That panel. There is one training photo per panel photo.</summary>
    public Guid? SourcePanelId { get; set; }

    /// <summary>What the model first said, stored once and never changed.</summary>
    public string? ProposalJson { get; set; }

    /// <summary>The labels as last saved.</summary>
    public string? DraftJson { get; set; }

    /// <summary>Goes up with every saved draft; a save made from an older one is refused.</summary>
    public int EditStamp { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
