// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests;

/// <summary>The old wall editor is gone unless the setting brings it back.</summary>
public class OldWallEditorSettingTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("true", true)]
    public void TheOldEditor_IsOffUnlessAskedFor(string? value, bool old)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:OldWallEditor"] = value })
            .Build();

        Assert.Equal(old, new BlocwerkSettings(configuration).OldWallEditor);
    }
}
