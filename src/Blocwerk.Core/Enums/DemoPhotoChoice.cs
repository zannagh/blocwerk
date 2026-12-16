// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What the demo shows for a photo the app admin looked over.</summary>
public enum DemoPhotoChoice
{
    /// <summary>The photo as it is (cleaned of metadata). The default: no choice is stored for it.</summary>
    Keep,

    /// <summary>
    /// The same panel's earlier photo on the source wall (the newest older one of that cell), for a photo with a person
    /// in it; no photo when there is none. Panels only.
    /// </summary>
    EarlierPhoto,

    /// <summary>No photo: the demo shows the panel or wall without one.</summary>
    LeaveOut,
}
