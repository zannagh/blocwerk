// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

public sealed record TrainingUsage(int Projects, long Bytes, int MaxProjects, long MaxBytes)
{
    public static long Megabytes(long bytes) => bytes / (1024 * 1024);
}
