// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>The scan update was applied or discarded while its zoom data was being stored; none of it was kept.</summary>
public sealed class ScanViewerUpdateClosedException()
    : UserFacingException("The update was applied or discarded while its zoom data was being stored, so none of it was kept.");
