// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.State;

/// <summary>
/// Creates every component, as the framework's activator does (constructor injection included), and refuses any page
/// but the 3D page while the session holds a 3D view grant: a 3D session's circuit can host <see cref="Wall3D"/> and
/// the layout's islands, never <c>WallDetail</c>, <c>BoulderDetail</c> or any other page with whole-wall reads.
/// </summary>
/// <remarks>
/// The 3D grant is only honoured on the 3D paths (KioskContext), and <c>/_blazor</c> is one of them; this closes the
/// circuit side, where a crafted start could otherwise name another root component. A refused page throws, which ends
/// the circuit.
/// </remarks>
public sealed class View3DComponentActivator(IServiceProvider services, IKioskContext kioskContext) : IComponentActivator
{
    private static readonly ConcurrentDictionary<Type, ObjectFactory> Factories = new();

    /// <inheritdoc/>
    public IComponent CreateInstance(Type componentType)
    {
        if (IsRefused(componentType))
        {
            throw new InvalidOperationException($"A 3D view session cannot open {componentType.Name}.");
        }

        var factory = Factories.GetOrAdd(componentType, type => ActivatorUtilities.CreateFactory(type, Type.EmptyTypes));
        return (IComponent)factory(services, null);
    }

    /// <summary>True for a page other than the 3D page in a session that holds a 3D view grant.</summary>
    public bool IsRefused(Type componentType) =>
        componentType != typeof(Wall3D)
        && componentType.IsDefined(typeof(RouteAttribute), inherit: false)
        && KioskViewing.IsVisitor(kioskContext)
        && kioskContext.VisitorScope == WallVisitScope.View3D;
}
