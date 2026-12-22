// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The EXIF fields a scan's photo keeps: what the camera, the lens and the exposure were, how the picture is stored, and when it
/// was taken. Every other field is cleared, so one nobody thought of cannot carry a name.
/// </summary>
internal static class ExifKeptTags
{
    private static readonly HashSet<ushort> Tags =
    [
        0x8769, 0x8825, 0xA005, // Where the camera's, the GPS and the compatibility block are; the last two are emptied
        0x010F, 0x0110, 0xA431, // Make, model, serial number
        0xA432, 0xA433, 0xA434, 0xA435, // Lens: range, make, model, serial number
        0x0100, 0x0101, 0x0102, 0x0103, 0x0106, 0x0112, 0x0115, 0x011C, 0x0142, 0x0143, // Size, bits, orientation, tiles
        0x011A, 0x011B, 0x0128, 0xA002, 0xA003, 0xA20E, 0xA20F, 0xA210, // Resolution, picture and sensor
        0x0211, 0x0212, 0x0213, 0x0214, 0x013E, 0x013F, 0xA001, 0x9101, 0x9102, 0xA500, // Colours
        0x0132, 0x9003, 0x9004, 0x9010, 0x9011, 0x9012, 0x9290, 0x9291, 0x9292, // Times
        0x829A, 0x829D, 0x8822, 0x9201, 0x9202, 0x9203, 0x9204, 0x9205, 0xA215, // Exposure, f-number, brightness
        0x8827, 0x8830, 0x8831, 0x8832, 0x8833, 0x8834, 0x8835, // ISO
        0x9206, 0x9207, 0x9208, 0x9209, 0x9214, 0xA214, 0xA217, // Distance, metering, light, flash, subject, sensor type
        0x920A, 0xA404, 0xA405, // Focal length, digital zoom, 35 mm equivalent
        0xA401, 0xA402, 0xA403, 0xA406, 0xA407, 0xA408, 0xA409, 0xA40A, 0xA40C, 0xA460, 0xA461, // How it was processed
        0x9000, 0xA000, 0xA300, 0xA301, // EXIF's versions, and that a camera took the picture
    ];

    public static bool Contains(ushort tag) => Tags.Contains(tag);
}
