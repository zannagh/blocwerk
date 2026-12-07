// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;
using Blocwerk.Web.Components.Pages.Walls;

namespace Blocwerk.Web.Controllers;

/// <summary>A new runner with its key, shown once, and the web card's set-up lines.</summary>
/// <param name="Runner">The runner as the card lists it.</param>
/// <param name="Key">The runner's key; it is never shown again.</param>
/// <param name="EnvLine">The one line of <c>runner.env</c>.</param>
/// <param name="CudaCommand">NVIDIA: build the CUDA image, then run it with the env file.</param>
/// <param name="VulkanCommand">AMD or Intel on Linux: the published image with the GPU device.</param>
/// <param name="NativeCommand">Apple Silicon, natively.</param>
public sealed record DeviceRunnerCreatedResponse(
    GpuRunnerInfo Runner,
    string Key,
    string EnvLine,
    string CudaCommand,
    string VulkanCommand,
    string NativeCommand)
{
    /// <summary>The answer for <paramref name="created"/> on the server at <paramref name="server"/>.</summary>
    public static DeviceRunnerCreatedResponse From(GpuRunnerCreated created, string server) =>
        new(
            created.Runner,
            created.Key,
            GpuRunnerCommands.EnvLine(created.Key),
            GpuRunnerCommands.Cuda(server),
            GpuRunnerCommands.Vulkan(server),
            GpuRunnerCommands.Native(server));
}
