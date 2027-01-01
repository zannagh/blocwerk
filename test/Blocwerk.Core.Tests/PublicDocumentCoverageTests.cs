// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Contracts.Documents;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Every document type and field is decided for the public audience, as <c>DemoWallCopyCoverageTests</c> decides the demo's:
/// a type or field added to the data documents fails here until someone says whether a visitor may read it.
/// </summary>
public sealed class PublicDocumentCoverageTests
{
    /// <summary>Document types a visitor reads whole: their fields hold no person.</summary>
    private static readonly string[] PublicTypes =
    [
        nameof(WallDocument), nameof(WallDocumentPanel), nameof(WallDocumentSegment), nameof(HoldsDocument), nameof(HoldsDocumentHold),
        nameof(HoldsDocumentProduct), nameof(HoldsDocumentSetHold), nameof(HoldsDocumentPrice), nameof(HoldsDocumentModel), nameof(BouldersDocument), nameof(BouldersDocumentBoulder), nameof(BouldersDocumentHold),
        nameof(BouldersDocumentHoldType), nameof(BouldersDocumentStats), nameof(BouldersDocumentStyle), nameof(DocumentPoint),
        nameof(DataDocumentIndex), nameof(DataDocumentEntry), nameof(DataDocumentKinds), nameof(DataDocumentSchema),
    ];

    /// <summary>Document types a visitor never reads: they are people (comments, authors), photos with
    /// people in them (gallery) or a model's guess that nobody has confirmed (a suggested pull).</summary>
    private static readonly string[] NotPublicTypes =
    [
        nameof(CommentsDocument), nameof(CommentsDocumentComment), nameof(GalleryDocument), nameof(GalleryDocumentImage),
        nameof(ProposedPull),
    ];

    /// <summary>
    /// Fields that exist in a public document but carry no person for a visitor: the builder empties or replaces them
    /// (the maintainer's id, the hold products and suggested pulls are left out, the byline reads "a setter", drafts, archived boulders
    /// and stats are not shown, and a parent the visitor cannot see is not named).
    /// </summary>
    private static readonly string[] ReducedFields =
    [
        $"{nameof(WallDocument)}.{nameof(WallDocument.MaintenanceByUserId)}",
        $"{nameof(BouldersDocumentBoulder)}.{nameof(BouldersDocumentBoulder.SetBy)}",
        $"{nameof(BouldersDocumentBoulder)}.{nameof(BouldersDocumentBoulder.Draft)}",
        $"{nameof(BouldersDocumentBoulder)}.{nameof(BouldersDocumentBoulder.Stats)}",
        $"{nameof(BouldersDocumentBoulder)}.{nameof(BouldersDocumentBoulder.ArchivedAt)}",
        $"{nameof(BouldersDocumentBoulder)}.{nameof(BouldersDocumentBoulder.IsArchived)}",
        $"{nameof(BouldersDocumentBoulder)}.{nameof(BouldersDocumentBoulder.ParentBoulderId)}",
        $"{nameof(HoldsDocument)}.{nameof(HoldsDocument.Products)}",
        $"{nameof(HoldsDocumentHold)}.{nameof(HoldsDocumentHold.Product)}",
        $"{nameof(HoldsDocumentHold)}.{nameof(HoldsDocumentHold.ProposedPull)}",
        $"{nameof(HoldsDocumentHold)}.{nameof(HoldsDocumentHold.SetMember)}",
        $"{nameof(HoldsDocumentModel)}.{nameof(HoldsDocumentModel.SetMember)}",
        $"{nameof(HoldsDocumentHold)}.{nameof(HoldsDocumentHold.Mount)}",
    ];

    [Fact]
    public void EveryDocumentType_IsDecidedForThePublic()
    {
        var types = DocumentTypes().Select(t => t.Name).ToList();

        var undecided = types.Except(PublicTypes).Except(NotPublicTypes).Order().ToList();
        var gone = PublicTypes.Concat(NotPublicTypes).Except(types).Order().ToList();

        Assert.True(undecided.Count == 0, $"decide for the public: {string.Join(", ", undecided)}");
        Assert.Empty(gone);
    }

    [Fact]
    public void EveryFieldOfAPublicType_IsPlain_OrListedAsReduced()
    {
        var reduced = DocumentTypes().Where(t => PublicTypes.Contains(t.Name))
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => $"{t.Name}.{p.Name}"))
            .Where(ReducedFields.Contains)
            .Order()
            .ToList();

        // Every field named in the reduced list exists, and none of the other fields is person-shaped.
        Assert.Equal(ReducedFields.Order().ToList(), reduced);
        var personShaped = DocumentTypes().Where(t => PublicTypes.Contains(t.Name))
            .SelectMany(t => t.GetProperties().Select(p => $"{t.Name}.{p.Name}"))
            .Where(n => !ReducedFields.Contains(n))
            .Where(n => n.Contains("User", StringComparison.Ordinal) || n.Contains("Author", StringComparison.Ordinal)
                || n.Contains("Email", StringComparison.Ordinal) || n.Contains("Avatar", StringComparison.Ordinal)
                || n.Contains("Creator", StringComparison.Ordinal) || n.Contains("Member", StringComparison.Ordinal))
            .ToList();
        Assert.Empty(personShaped);
    }

    [Fact]
    public void ThePublicKinds_AreExactlyTheDocumentsOfThePublicTypes()
    {
        Assert.Equal(
            new[] { DataDocumentKinds.Boulders, DataDocumentKinds.Holds, DataDocumentKinds.Wall }.Order(),
            Blocwerk.Core.Assets.DataDocs.DocumentAudiences.Kinds(Blocwerk.Core.Assets.DataDocs.DocumentAudience.Public).Order());
    }

    private static IEnumerable<Type> DocumentTypes() =>
        typeof(DataDocumentKinds).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(DataDocumentKinds).Namespace && t.IsPublic && !t.Name.Contains('<', StringComparison.Ordinal));
}
