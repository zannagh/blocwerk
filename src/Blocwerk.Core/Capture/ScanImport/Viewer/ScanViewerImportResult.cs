// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>What <see cref="ScanViewerImporter"/> stored.</summary>
/// <param name="Photos">The photos whose tiles were stored.</param>
/// <param name="SkippedPhotos">The photos no live panel of the wall shows.</param>
/// <param name="Tiles">How many tiles.</param>
/// <param name="Chunks">How many mesh pieces.</param>
public sealed record ScanViewerImportResult(IReadOnlyList<string> Photos, IReadOnlyList<string> SkippedPhotos, int Tiles, int Chunks);
