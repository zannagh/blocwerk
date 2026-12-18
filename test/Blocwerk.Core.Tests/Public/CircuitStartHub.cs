// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.SignalR;

namespace Blocwerk.Core.Tests.Public;

/// <summary>A hub with methods named as Blazor's circuit start and resume, for the cap filter's tests.</summary>
internal sealed class CircuitStartHub : Hub
{
    /// <summary>Stands in for the circuit start; its second argument is the page.</summary>
    /// <param name="baseUri">The app's base address.</param>
    /// <param name="uri">The page.</param>
    /// <param name="components">The components to start.</param>
    /// <param name="state">The application state.</param>
    /// <returns>The page.</returns>
    public string StartCircuit(string baseUri, string uri, string components, string state) => uri;

    /// <summary>Stands in for resuming a paused circuit.</summary>
    /// <param name="baseUri">The app's base address.</param>
    /// <param name="uri">The page.</param>
    /// <param name="components">The components to resume.</param>
    /// <param name="state">The application state.</param>
    /// <returns>The page.</returns>
    public string ResumeCircuit(string baseUri, string uri, string components, string state) => uri;
}
