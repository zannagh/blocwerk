// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>Limits on adding gyms, bound from the <c>Gyms</c> configuration section (env <c>GYMS__MAXPERUSER</c>).</summary>
public sealed class GymCreationOptions
{
    /// <summary>The configuration section name.</summary>
    public const string Section = "Gyms";

    /// <summary>
    /// The most gyms one account may run and still add another itself; 0 or less leaves adding to app admins, who have no
    /// limit. Default 3.
    /// </summary>
    public int MaxPerUser { get; set; } = 3;
}
