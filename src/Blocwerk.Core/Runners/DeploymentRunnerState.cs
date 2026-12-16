// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>What the runner pages show of the deployment's own 3D runner, read-only: it is managed by configuration.</summary>
/// <param name="Name">Its name (<c>RUNNERS__DEPLOYMENT__NAME</c>).</param>
/// <param name="Online">It called within the online window.</param>
/// <param name="Paused">Its last hello said it takes no work (meaningful only while online).</param>
/// <param name="Busy">It holds a claimed or running 3D job.</param>
/// <param name="LastSeenAt">Its last call, or null when it never called.</param>
public sealed record DeploymentRunnerState(string Name, bool Online, bool Paused, bool Busy, DateTimeOffset? LastSeenAt);
