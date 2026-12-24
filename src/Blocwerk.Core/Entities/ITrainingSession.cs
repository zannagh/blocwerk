// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Entities;

/// <summary>What a hangboard and a pull-up session have in common: sets, saved one by one.</summary>
public interface ITrainingSession
{
    /// <summary>The row's id.</summary>
    Guid Id { get; }

    /// <summary>Whose it is.</summary>
    Guid UserId { get; set; }

    /// <summary>The added weight of the whole session.</summary>
    double AdditionalWeightKg { get; set; }

    /// <summary>How many sets it has.</summary>
    int Sets { get; set; }

    /// <summary>When its first set was.</summary>
    DateTimeOffset Timestamp { get; set; }

    /// <summary>The activity it is in.</summary>
    Guid? ActivityId { get; set; }

    /// <summary>The key its sets are sent under.</summary>
    Guid? ClientRequestId { get; set; }

    /// <summary>The number the client gave the state saved last.</summary>
    int Revision { get; set; }

    /// <summary>The activity it is in, when loaded.</summary>
    Activity? Activity { get; }
}
