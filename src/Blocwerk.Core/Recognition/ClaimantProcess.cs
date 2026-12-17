// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition;

/// <summary>What <see cref="RecognitionClaimants"/> knows of one worker process of the instance runner (one claim token).</summary>
internal sealed record ClaimantProcess(
    Guid RunnerId, DateTimeOffset First, DateTimeOffset Last, bool Outlines, bool Paused, int? MemoryBudgetMb);
