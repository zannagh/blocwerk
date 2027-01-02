// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>One person's room for hold scans where an administrator set it apart from the setting.</summary>
public class HoldScanAllowance
{
    public Guid UserId { get; set; }

    public long Bytes { get; set; }
}
