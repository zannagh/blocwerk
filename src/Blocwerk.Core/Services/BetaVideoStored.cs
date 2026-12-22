// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services;

/// <summary>What a clip's row says about its file.</summary>
/// <param name="StoragePath">The name in the store, or null for a legacy clip.</param>
/// <param name="FileName">What the uploader's device called it.</param>
/// <param name="HasData">Whether the row itself holds the bytes.</param>
/// <param name="IsClean">Whether the file is known to be free of the device's metadata.</param>
internal sealed record BetaVideoStored(string? StoragePath, string? FileName, bool HasData, bool IsClean);
