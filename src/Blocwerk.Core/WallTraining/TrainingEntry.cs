// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallTraining;

/// <summary>What the signed-in person, or a visitor without an account, sees of Wall Training.</summary>
/// <param name="Enabled">It is on for them: new work is allowed.</param>
/// <param name="HasProjects">They hold projects, also while it is off.</param>
/// <param name="Guest">Nobody is signed in: the photos belong to this browser.</param>
/// <param name="NoticeUnread">It is on, but they have not read the current <see cref="TrainingNotice"/>: no new work until then.</param>
public readonly record struct TrainingEntry(bool Enabled, bool HasProjects, bool NoticeUnread = false, bool Guest = false)
{
    public bool Visible => Enabled || HasProjects;

    /// <summary>Whether they can add or change work now.</summary>
    public bool CanWork => Enabled && !NoticeUnread;
}
