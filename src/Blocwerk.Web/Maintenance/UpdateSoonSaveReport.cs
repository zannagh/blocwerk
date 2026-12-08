// <copyright file="UpdateSoonSaveReport.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Web.Maintenance;

/// <summary>What one "updating soon" save of a page's open editors did, for the page to say so plainly.</summary>
/// <param name="Saved">Editors whose state was saved on the server (a draft, or the wall editor's batch).</param>
/// <param name="KeptOnDevice">Editors whose state was kept on this device, because saving would publish for the user.</param>
/// <param name="NotSaved">Editors that could not save; their edits are at risk and their leases keep holding the deploy.</param>
public sealed record UpdateSoonSaveReport(int Saved, int KeptOnDevice, int NotSaved);
