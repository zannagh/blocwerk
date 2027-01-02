// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.HoldScans;

/// <summary>One file of a scan as <c>record.json</c> names it. The hash is hex.</summary>
public sealed record HoldScanRecordFile(string Name, long Bytes, string Sha256);
