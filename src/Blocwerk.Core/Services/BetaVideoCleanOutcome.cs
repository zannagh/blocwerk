// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What came of cleaning a clip.</summary>
public enum BetaVideoCleanOutcome
{
    /// <summary>The clip is gone, or was clean already.</summary>
    NotNeeded,

    /// <summary>The file is clean now.</summary>
    Cleaned,

    /// <summary>This file cannot be cleaned: only its uploader has it from now on.</summary>
    Refused,

    /// <summary>It could not be tried (no ffmpeg, a full disk, the database): nothing changed, and the next start tries again.</summary>
    Postponed,
}
