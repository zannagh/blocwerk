// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.ComponentModel.DataAnnotations.Schema;

namespace Blocwerk.Core.Entities;

/// <summary>
/// A runner made on a gym's page: it serves every wall of the gym, sections included, as long as the runner's owner is an
/// admin of the gym.
/// </summary>
public class GpuRunnerGym
{
    public Guid RunnerId { get; set; }

    [ForeignKey(nameof(RunnerId))]
    public GpuRunner Runner { get; set; } = null!;

    public Guid GymId { get; set; }

    [ForeignKey(nameof(GymId))]
    public Gym Gym { get; set; } = null!;
}
