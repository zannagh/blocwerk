// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

/// <summary>
/// Computes the repository's version once and writes it to the marker file (build/Versioning.targets). Every project of
/// a build asks for it, on parallel build nodes, so the work happens under a lock file: one node restores the pinned
/// GitVersion (.config/dotnet-tools.json) and runs it; the others wait and find the marker written.
/// </summary>
public sealed class GitVersionOnce : Task
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromMinutes(5);

    /// <summary>The repository's root, where the tool manifest and GitVersion.yml are.</summary>
    [Required]
    public string RepositoryRoot { get; set; }

    /// <summary>The file the version is written to, as GitVersion's JSON.</summary>
    [Required]
    public string MarkerFile { get; set; }

    /// <summary>The commit the marker must be about, or empty when any marker will do (Debug builds).</summary>
    public string GitSha { get; set; }

    public override bool Execute()
    {
        using (var held = TakeLock(MarkerFile + ".lock"))
        {
            if (held == null)
            {
                Log.LogError("GitVersion: another build held {0} for more than {1} minutes.", MarkerFile + ".lock", LockTimeout.TotalMinutes);
                return false;
            }

            if (MarkerIsCurrent())
            {
                return true;
            }

            Log.LogMessage(MessageImportance.High, "Operating GitVersion in: {0}", RepositoryRoot);
            var restored = Run("dotnet", "tool restore", out var restoreOutput) == 0;
            if (!restored)
            {
                // As before the tool manifest: the GitVersion installed on the machine, if there is one.
                Log.LogMessage(MessageImportance.High, "GitVersion could not be restored from the tool manifest ({0}); trying the global dotnet-gitversion.", LastLine(restoreOutput));
            }

            int exit;
            string json;
            try
            {
                exit = restored ? Run("dotnet", "gitversion /output json", out json) : Run("dotnet-gitversion", "/output json", out json);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is IOException)
            {
                Log.LogError("GitVersion could not be started: {0}", e.Message);
                return false;
            }

            if (exit != 0)
            {
                Log.LogError("GitVersion exited with code {0}: {1}", exit, json.Trim());
                return false;
            }

            File.WriteAllText(MarkerFile, json, new UTF8Encoding(false));
            return true;
        }
    }

    private bool MarkerIsCurrent()
    {
        if (!File.Exists(MarkerFile))
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(GitSha) || File.ReadAllText(MarkerFile).Contains(GitSha.Trim());
    }

    // An exclusive handle on the lock file is the lock: another process's open fails until this one closes it.
    private static FileStream TakeLock(string path)
    {
        var until = DateTime.UtcNow + LockTimeout;
        while (DateTime.UtcNow < until)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(200);
            }
        }

        return null;
    }

    private int Run(string file, string arguments, out string output)
    {
        var start = new ProcessStartInfo(file, arguments)
        {
            WorkingDirectory = RepositoryRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using (var process = Process.Start(start))
        {
            // Read both to the end without blocking on either pipe.
            var error = process.StandardError.ReadToEndAsync();
            output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                output += error.Result;
            }

            return process.ExitCode;
        }
    }

    private static string LastLine(string text)
    {
        var lines = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        return lines.Length == 0 ? "no output" : lines[lines.Length - 1].Trim();
    }
}
