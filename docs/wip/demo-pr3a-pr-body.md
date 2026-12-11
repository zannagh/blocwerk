First of three stacked PRs for the demo copy, part 2. This one: refresh in place, the 3D and scan view copy, and the privacy fixes from the review of #502. Next: the app-admin card and look-over (3b), then the demo audience and share-token reads (3c).

## Refresh in place
- `DemoWallCopy.RefreshAsync(demoWallId)` copies the demo's source again into the **same wall**: same id, same share token, same owner, new content.
- The demo now remembers its source (`Wall.DemoSourceWallId`).
- `DemoWallClear` empties the demo first (boulders with their ticks, ratings, setters and holds; holds, links, panels, segments, styles, hold types, 3D and scan rows). It also deletes the **old demo's made-up climbers**: they hang off no wall once their rows are gone. The wall row, its owner and its feed stay.
- Readers get **one `wall.resync`** (reason `demo-refresh`), through a `FeedScope`. Open apps and pages reload. The source wall gets no feed row.
- **Serialised:** one run at a time per process (a static gate). On PostgreSQL the refresh also locks the demo's wall row (`FOR UPDATE`) in its transaction. Each run is one transaction: a failed refresh leaves the old content.
- Create and refresh share one fill (`DemoWallContent`), so both copy exactly what `DemoWallCopyPlan.Copied` lists.

## 3D view and scan view
They are copied **by reference**: the demo's rows name the same stored files, and no byte is copied. The capture sweep keeps a file while any row names it, so the source's retention can't take the demo's files away.
- `DemoModelCopy`: the active geometry model with its textures and photo-real scene. Left behind: who made the model, its notes, what it was derived from, and the scene's uncleaned copy.
- `DemoScanViewCopy`: the live scan mesh with its pieces, and for each copied panel the newest zoom made for exactly that photo, with its tiles. The zoom is filed under the hash of the demo's **cleaned** photo, because the scan view finds a zoom by the photo it belongs to.
- Who may *see* the scan imagery is unchanged here: share links still get none. That opens for the demo in 3c, after the look-over exists.
- `DemoWallCopyPlan`, the column test and the user-column test now cover these six tables.

## Fixes from the #502 review
- **One day shift per source wall.** Before this, every copy drew a fresh random offset, so comparing several copies revealed the real day. Now the shift is drawn once, at the wall's first copy, and stored on the source wall (`Wall.DemoDayShift`). Every later copy and refresh uses it. The draw is written only where none is stored yet and then read back, so two first copies at once agree.
- **The Ghost fold.**
  - The threshold now counts **separate days** with ticks (3), not ticks. Five attempts in one session were one visit.
  - Occasional climbers fold into the Ghost only when at least **two** of them fold together. A lone one's ticks are dropped, since the Ghost would otherwise be that one person.
  - Ratings still come over only from regulars. Ticks already credited to the Ghost on the source (erased accounts) stay the Ghost's and don't count as a folded climber.
- **Photo formats.** A photo that isn't JPEG, PNG or WebP is no longer copied: the sanitizer hands those back unchanged.
- **Accepted limit, documented** on `DemoDates`: the order of days and the gaps between them are kept. Someone who knows two of a person's climbing days could line them up on a tiny wall.

## Migration
`AddWallDemoSource`: two nullable columns on `Walls` (`DemoSourceWallId uuid`, `DemoDayShift integer`). Additive only. Both are plain types, so the staging anonymiser needs no entry.

## Tests
- `DemoWallRefreshTests`:
  - same id and token, and the source as it is now;
  - old pseudonyms deleted, owner kept;
  - refreshing again leaves the same content (and the same as a fresh copy);
  - exactly one `wall.resync`, and none on the source;
  - two refreshes at once;
  - only a demo is refreshed.
- `DemoDayShiftTests`: the first copy stores the shift; every copy and refresh uses the stored one; seven runs show the same days.
- `DemoClimberFoldTests`: a lone occasional climber is left out; two fold together; the threshold counts days, not ticks; the Ghost's own ticks stay.
- `DemoScanCopyTests`: model, textures, scene, live mesh and live zoom copied by reference under the clean hash; a stale zoom, an older model, notes and creator stay behind; a refresh replaces the rows and keeps the source's.
- Updated: the scenario uses a real JPEG and spreads Anna's ticks over days; `APhotoInAFormatTheSanitizerDoesNotClean_IsNotCopied`; the column and coverage tests list the new tables.

Locally: the `Demo`, `Staging`, `Migration` and `Guests` tests pass (TESTRESULT).
