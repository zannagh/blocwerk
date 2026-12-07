// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Tests;

/// <summary>Finds the files of <c>tools/staging</c> from the test output directory.</summary>
internal static class StagingFiles
{
    public static string Path(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "tools", "staging", name)))
        {
            dir = dir.Parent;
        }

        return System.IO.Path.Combine(dir?.FullName ?? throw new FileNotFoundException($"tools/staging/{name}"), "tools", "staging", name);
    }
}
