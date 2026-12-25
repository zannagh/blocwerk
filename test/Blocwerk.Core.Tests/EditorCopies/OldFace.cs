// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The old wall editor, for the tests that hold it against its stored copies.</summary>
internal static class OldFace
{
    /// <summary>Brings the old editor back, as <c>Blocwerk:OldWallEditor</c> does.</summary>
    public static void SwitchOn(IServiceCollection services) => services.AddSingleton(new BlocwerkSettings(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:OldWallEditor"] = "true" })
        .Build()));
}
