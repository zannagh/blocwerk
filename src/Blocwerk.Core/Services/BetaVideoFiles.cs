// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What a deleted clip had in the store (<see cref="BetaVideoDeletion"/>). Its preview was in the row.</summary>
/// <param name="VideoId">The clip, which names the folder of its HLS ladder.</param>
/// <param name="StoragePath">The stored file name, or null for a clip kept in the database.</param>
internal sealed record BetaVideoFiles(Guid VideoId, string? StoragePath);
