// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A maker of climbing holds, shared by every wall. Its <see cref="MatchKey"/> makes "Euro Holds" and "EuroHolds" one
/// manufacturer when typed; near duplicates are merged by an app admin, which keeps the merged row and points it at
/// the one it became (<see cref="MergedIntoId"/>), so an old id still resolves.
/// </summary>
public class HoldManufacturer
{
    public const int NameMaxLength = 64;

    private string name = string.Empty;

    [Key]
    public Guid Id { get; set; } = Guid.NewGuid();

    [MaxLength(NameMaxLength)]
    public required string Name
    {
        get => name;
        set => (name, MatchKey) = (value, HoldMatchKey.Of(value));
    }

    /// <summary>The name's upper-case letters and digits only (<see cref="HoldMatchKey"/>). Unique among unmerged rows.</summary>
    [MaxLength(NameMaxLength)]
    public string MatchKey { get; private set; } = string.Empty;

    /// <summary>The manufacturer this one was merged into, or null for a current one. Never a chain: merges flatten.</summary>
    public Guid? MergedIntoId { get; set; }

    /// <summary>Whether it is shared: one typed in by someone who is not an app admin waits for one (<see cref="Enums.HoldApproval"/>).</summary>
    public Enums.HoldApproval Approval { get; set; }

    /// <summary>Who typed it in first, or null once that account is gone.</summary>
    public Guid? CreatedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
