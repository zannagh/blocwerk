// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;

namespace Blocwerk.Core.Access;

/// <summary>
/// The instance switch for public walls as the code asks for it, handed to whatever opens something to a reader with no
/// grant: the public-only context factory, the <c>PublicRead</c> policy and the per-wall flag. Off, each of them behaves
/// as if no wall were public.
/// </summary>
/// <remarks>
/// An enabled switch is made only by <see cref="Of"/>, from settings whose read ran the start-up check
/// (<see cref="PublicWallsSettings"/>); the constructor is private and <see cref="On"/> is for this assembly's tests.
/// </remarks>
public sealed class PublicWallsSwitch
{
    private PublicWallsSwitch(bool enabled) => Enabled = enabled;

    /// <summary>Gets a switch that is off.</summary>
    public static PublicWallsSwitch Off { get; } = new(false);

    /// <summary>Gets a value indicating whether the instance runs public walls.</summary>
    public bool Enabled { get; }

    /// <summary>Gets a switch that is on, for tests: it ran no start-up check.</summary>
    internal static PublicWallsSwitch On { get; } = new(true);

    /// <summary>The switch for the instance's settings.</summary>
    /// <param name="settings">The settings, as read and checked at start-up.</param>
    /// <returns>A switch that is on exactly when the settings are.</returns>
    public static PublicWallsSwitch Of(PublicWallsSettings settings) => settings.Enabled ? On : Off;
}
