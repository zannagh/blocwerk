// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.OwnRunners;

/// <summary>
/// The wall whose photo the server reads itself, for the gate alone. Unlike <c>RecognitionWallScope</c> it sends nothing to
/// the recognition queue, so a wall without the switch is worked on exactly as before.
/// </summary>
internal static class ServerReadScope
{
    private static readonly AsyncLocal<Guid?> Ambient = new();

    public static Guid? Current => Ambient.Value;

    /// <summary>Opens the scope; dispose it when the server is done with that wall's photos.</summary>
    public static IDisposable Begin(Guid wallId)
    {
        var previous = Ambient.Value;
        Ambient.Value = wallId;
        return new ServerReadScopeHandle(previous);
    }

    /// <summary>For pictures that are no wall's photo (training uploads): the switch is not about them.</summary>
    public static IDisposable NotAWall() => Begin(Guid.Empty);

    internal static void Restore(Guid? previous) => Ambient.Value = previous;
}
