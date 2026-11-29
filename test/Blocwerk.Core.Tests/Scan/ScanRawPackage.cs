// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary><see cref="ScanPackageBuilder"/>'s package with the raw streams the app writes.</summary>
internal static class ScanRawPackage
{
    public const string Gyro = "raw/imu-gyro.csv";

    public const string Events = "raw/events.jsonl";

    public static (ScanManifest Manifest, Dictionary<string, byte[]> Files) Build(Guid wallId)
    {
        var (manifest, files) = ScanPackageBuilder.Build(wallId);
        files[Gyro] = "t,x,y,z\n1,0,0,0\n"u8.ToArray();
        files[Events] = "{\"t\":1,\"event\":\"recording\"}\n"u8.ToArray();
        return (manifest with { RawFiles = [Entry(Gyro, files[Gyro]), Entry(Events, files[Events])] }, files);
    }

    public static ScanFileEntry Entry(string name, byte[] bytes) => new(name, bytes.Length, ScanPackageBuilder.Sha(bytes));
}
