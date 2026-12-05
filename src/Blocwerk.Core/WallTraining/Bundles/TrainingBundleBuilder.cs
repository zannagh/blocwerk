// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>Everything a bundle is made of, built from a project, its stored photo and the version facts.</summary>
public static class TrainingBundleBuilder
{
    /// <summary>The document, the image it describes and the summary of the confirm checks.</summary>
    public static (BundleDocument Document, byte[] Image, TrainingConfirmCheck Check) Build(
        TrainingProject project, byte[] storedImage, Guid bundleId, int version, int? replaces, DateTimeOffset confirmedAt)
    {
        var draft = TrainingLabels.Parse(project.DraftJson);
        var proposal = TrainingLabels.Parse(project.ProposalJson);
        var (image, painted) = BundleImagePainter.Paint(storedImage, draft.Areas);
        var geometry = new BundleGeometry(project.ImageWidth, project.ImageHeight);
        var (holds, areas, rejected) = BundleLabels.Build(draft, proposal, geometry);
        var document = new BundleDocument
        {
            BundleId = bundleId,
            ProjectId = project.Id,
            Version = version,
            Replaces = replaces,
            ConfirmedAt = confirmedAt,
            Image = new BundleImage(
                project.ImageWidth,
                project.ImageHeight,
                Convert.ToHexStringLower(SHA256.HashData(image)),
                project.SimilarityHash.ToString("x16"),
                project.MirrorSimilarityHash.ToString("x16"),
                Math.Round(project.Sharpness, 2),
                painted),
            Rights = new BundleRights(
                project.Source.ToString(),
                project.RightsDetail,
                project.LicenceName,
                project.LicenceText,
                project.AuthorCredit,
                project.StatementVersion,
                TrainingStatement.Text,
                project.StatementAcceptedAt),
            Model = proposal.Model,
            WholeImageChecked = draft.WholeImageChecked,
            Holds = holds,
            Areas = areas,
            Rejected = rejected,
        };
        return (document, image, TrainingConfirmGates.Check(project, draft, document));
    }
}
