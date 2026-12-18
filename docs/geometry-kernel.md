# Geometry kernel: one set of rules for C# and Python

Where a facet really is, which side of a seam it keeps, and when a line of sight counts as blocked are
implemented twice:

- **C#**: the coverage report and the 3D view.
- **Python**: the wall textures.

The far-facet occlusion bug happened on both sides. These rules are therefore written down once (here), the constants
live in one place per language, and one set of golden cases checks that both languages give the same answers.

| | C# | Python |
|---|---|---|
| Constants and shared helpers | `src/Blocwerk.Core/Geometry/GeometryKernel.cs` | `docker/wall-geometry/wallgeometry/kernel.py` |
| Facet shape (occluder region) | `Capture/Coverage/CoverageOccluderSeams.cs`, `CoverageOccluder.cs` | `wallgeometry/occlusion.py` |
| Line of sight | `CoverageOccluder.Blocks` | `occlusion.hidden` |
| Golden test runner | `test/Blocwerk.Core.Tests/GeometryGoldenTests.cs` | `docker/wall-geometry/tests/test_geometry_golden.py` |

The golden cases are in `test/geometry-golden/*.json`. Each case is a small wall-geometry document plus:

- `expect.cuts`: per facet, its seam cuts and fold clips as unit half-planes `[alpha, beta, gamma]`. A point is kept
  where `alpha·a + beta·b ≥ gamma`.
- `queries`, of four kinds:
  - `inShape`: a point is in a facet's shape, optionally with an inset.
  - `blockedBy`: one facet blocks a camera's line of sight to a target.
  - `blocked`: any other facet blocks it.
  - `visible`: the camera faces the target and nothing blocks it.

There are ten walls: a flat wall, a triangle side wall, the same triangle with a stray marker, coplanar facets that
overlap, a 7° shallow fold, an arete, an overhang with a lip, a volume built from facets, a far facet behind the wall,
and an SfM model without markers.

Blocked queries are run both with the exact shape (`insetMm` 0, textures) and with the coverage report's 60 mm inset.
One overhang query checks the stricter near-target rule (rule 4): a hold 80 mm proud of the kickboard at the inside
fold, 50 mm below the overhang's plane, seen steeply from above. The line of sight crosses the overhang 75 mm from the
hold, so it is blocked even with the 60 mm inset. The old C# rule ignored any crossing within 80 mm along the ray, so it
called this hold seen.

CI runs both runners:

- `main.yml` runs `dotnet test`. The test project links the JSON files into `GeometryGolden/`.
- `wall-geometry.yml` runs the Dockerfile's `test` stage. That stage copies `test/geometry-golden/` to
  `tests/geometry-golden/`, and `Dockerfile.dockerignore` lets the folder into the build context. The workflow also
  triggers on changes under `test/geometry-golden/**`.

To change a rule, change the doc, both constant files and the golden cases together.

## Rules

### 1. Facet shape

A facet's shape is its region rectangle, cut by two kinds of half-planes:

- **Seam cuts.** The facet is cut along the seam with each neighbour where all of the facet's *voting* markers lie on
  one side (rule 3), and only when the cut removes some of the rectangle.
- **Fold clips.** These come from `outlineMm` (rule 7).

A facet blocks lines of sight only within this shape, never with its infinite plane. The coverage report also rates
cells only inside it.

### 2. Seams

The seam between facet g and facet h is the line in g's plane where it meets h's plane.

- **Angle threshold.** If the planes are closer to parallel than `MinPlaneAngleSin` = 0.17 (about 9.8°), there is no
  reliable seam line and no cut.
- **The neighbour must really be there.** A seam is used only when the seam line's part inside g's rectangle runs, on
  average, within `MaxSeamGapMm` = 800 of h's rectangle. This is measured with 11 samples, in h's plane.
- **Marker tolerance.** A marker corner within `MarkerSideTolMm` = 20 of the seam counts as being on either side of it.

### 3. Voting markers

All of a facet's own markers take part in two decisions, except the ones the solver explicitly left out of its extent:

- the seam-side test (rule 1);
- the marker centroid used by the 3D view's `TriangleKeptSide` and `FacetSeamTrim`.

A marker left out of the extent is a stray stuck on a coplanar neighbour (`extents.py`; The Attic's marker 39). It stays
a member of its facet for the solve, but it says nothing about the facet's shape. The solver marks it with
`"extentExcluded": true` on the marker. Documents older than that flag list it in `quality.facetDecisions` (kind
`extentExcluded`), and both languages read either source (`GeometryKernel.ExtentExcluded`, `kernel.extent_excluded`).
There is no geometric guess: a marker that the solver did not exclude always votes.

### 3b. Degenerate extents

An extent without area (or none at all) counts as no extent on both sides. `GeometryKernel` takes `PlaneRectMm?` with
`Area > 0`; `kernel.usable_extent` does the same check. The outline's side test then skips no edges.

### 4. Line of sight

A camera C's view of a target T is blocked by an occluder when all of these hold:

- The segment from T to C crosses the occluder's plane.
- T lies more than `NearPlaneMm` = 30 off that plane. A target this close to the plane is on the occluder's seam.
- C lies more than `OnPlaneMm` = 1e-6 off that plane. A camera on the plane crosses nothing.
- The crossing point lies in the occluder's shape (rule 1), shrunk by the consumer's inset (see "Consumer
  policies").

The target's own facet never blocks it.

### 5. Facing

A view counts only from the front of the surface: `cos(ray, outward normal) > MinFacingCos` = 0.05, which is about 87°.

### 6. Shallow folds

When two facets' normals are between `mergeDeg` (5°) and the seam threshold (about 9.8°) apart, rule 2 gives them no
seam. If their extents overlap in-plane, the solver clips both at their real fold (`overlaps.py`): the line where the
two planes meet, projected into the first facet, taken at both ends of the overlap.

- **Where the fold must be.** It must lie between the two marker clusters, within `mergeMm` of each cluster's facing
  edge. The ends of the midline between the clusters must also lie within `mergeMm` of the other plane (the
  marker-offset check). Otherwise the planes form a step or meet elsewhere, and nothing is clipped.
- **Bound.** An extent is a rectangle, so a fold that runs slanted to the cut axis is followed conservatively: each facet
  stops at the fold's nearer end. That leaves a thin wedge that neither facet covers. The wedge is at most the length
  of the overlap times the slant, and the fold may be at most 60° off the axis perpendicular to the cut.

Together, the coplanar clip, the shallow-fold clip and the seam cut leave no gap in angle between them.

### 7. SfM outlines

A model solved from photo features has no markers. Its facet extents are the bounding box of the 1–99 % inlier box after
the fold clip.

- **Export.** When a fold clip cut a corner off, `sfm/world.py` exports the clipped convex polygon as the facet's
  `outlineMm`.
- **Occlusion and coverage.** Both turn the outline's edges into half-planes, skipping edges that lie along the
  extent's sides (`OutlineEdgeTolMm` = 1).
- **3D view and ray casts.** Facets that have no plan-triangle outline use `outlineMm` as their outline
  (`Wall3DFacetOutlines.Apply`, `FacetShapes`).
- **Moving with the frame.** Every C# path that rewrites a facet's frame or extent goes through
  `FacetPlaneGeometry.Rewrite`, so the outline never stays behind in the old frame. The paths are:
  - scale and vertical corrections (`WallGeometryModelTransformer`);
  - the anchored registration's rebase (`WallFrameRegistrationWriter.RebaseClaimedFrames`);
  - an extent grown over carried markers (`CoverCarried`).

  `Rewrite` maps the fold clips into the new frame and cuts the new extent rectangle with them, so the outline's other
  sides are always the new extent's sides. An outline that no fold cuts any more is dropped.
  - **Paths that don't need it.** Dropping a surface removes the whole facet. A replay import copies documents
    verbatim. A registration's rigid world transform leaves plane coordinates unchanged.

## Consumer policies (deliberately not shared)

These choices depend on what each consumer knows or needs:

| Policy | Coverage (C#) | Textures (Python) | Why |
|---|---|---|---|
| Region | Extent, widened by the placed holds' bounds + 50. Without an extent: the markers' bounds + 100 | Extent | Only C# knows the holds and their model frame. |
| Inset of the shape for blocking | `EdgeMarginMm` = 60 | 0 | Coverage regions overreach by the hold margins, and coverage errs towards "seen". Textures must not paint an occluder. |
| View acceptance (besides facing) | In frame with a 1 % image-width margin; camera depth > 1e-6 | 16 photo-px margin (`imageMarginPx`); depth > 1e-3 | Texture sampling needs interpolation room. |
| Volumes as occluders | Ray-marched (`CoverageScene`) | None: the document has no volumes | Volumes live in the C# database. |
| 3D outline | Plan triangle, right-triangle completion, seam trim | — | A drawing, derived from the plan; the occluder shape stays the kernel's rule 1. |
| Ray-cast surfaces | 3D outline + 20 mm (proposals), + 150 mm (scale taps) | Texture grid: extent + 100 mm | Each consumer sets its own tolerance. |
