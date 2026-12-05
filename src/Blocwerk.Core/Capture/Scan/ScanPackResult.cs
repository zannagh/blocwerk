// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The answer to a pack: every file of it the server now holds (also those it held before). A pack with a file that
/// did not match is 422 with that file named, after the others were kept.
/// </summary>
/// <param name="ScanId">The scan.</param>
/// <param name="Received">The pack's files the server holds.</param>
public sealed record ScanPackResult(Guid ScanId, IReadOnlyList<string> Received);
