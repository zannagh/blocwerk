// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>One mesh piece: its file and its box in wall-model mm.</summary>
/// <param name="Sha">The file, read through <c>/a/{sha}</c>.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="Min">The box's lower corner.</param>
/// <param name="Max">The box's upper corner.</param>
public sealed record ScanViewChunk(string Sha, long Bytes, double[] Min, double[] Max);
