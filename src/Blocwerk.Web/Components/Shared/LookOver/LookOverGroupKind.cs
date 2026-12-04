// <copyright file="LookOverGroupKind.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.Components.Shared.LookOver;

/// <summary>Which grouped question a <see cref="LookOverGroup"/> is.</summary>
public enum LookOverGroupKind
{
    /// <summary>Holds the update could not find that look unchanged on the new photo: keep them all.</summary>
    LookUnchanged,

    /// <summary>Several old holds that lie on one new hold: keep them, or remove them.</summary>
    OnOneNewHold,
}
