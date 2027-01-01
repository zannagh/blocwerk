// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Keeps the components a renderer makes, so a test can reach one that the page alone cannot drive.</summary>
internal sealed class RecordingActivator : IComponentActivator
{
    public List<IComponent> Made { get; } = [];

    public IComponent CreateInstance(Type componentType)
    {
        var component = (IComponent)Activator.CreateInstance(componentType)!;
        Made.Add(component);
        return component;
    }
}
