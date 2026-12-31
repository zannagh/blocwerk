# Wall Training

Users label photos of climbing walls so that Blocwerk's models that read wall photos can be trained on them: they find the holds, their outlines and the direction to pull on them. A training photo is its own thing (a *training project*). It is never a wall: no wall list, feed, offline cache or runner job sees it. One can be uploaded, or made [from a wall's own photos](#photos-of-a-wall) once the wall's owner agreed.

## Access

An instance administrator chooses under **Administration → Wall Training** who it is open to:

| Level | Who |
|---|---|
| everybody, also without an account (the default) | every signed-in person, and visitors without an account |
| signed-in people | every signed-in person |
| named people only | the people an administrator switched on |

Until an administrator chooses, `TRAINING__OPENTOEVERYBODY` decides: unset or `true` means everybody, `false` means named people. Each version still needs an administrator's approval.

An administrator's answer about one person wins over the level. "Switch off" is kept (`TrainingAccesses.SwitchedOffAt`), so the person stays out at every level; "Keep off" does the same for somebody who was never on. The list shows **on (switched on)**, **on (open to everybody)** or **on (open to signed-in people)**, **switched off** and **off (not named)**. Before opening an instance:

- Whoever was switched off before this was kept (1.29 and older) has no row and would be in. Search for them and press "Keep off".
- Check the total limit ([Settings](#settings)). The volume enforces nothing by itself.

A person who deletes their account and makes a new one is a new person here.

Before the first use a dialogue explains what the photos are used for: what is used, who sees it, people painted grey, taking a photo back. The server stores when a person read which version of the text (`TrainingNoticeReads`). Until then nothing can be uploaded or changed, on the website and through the app's routes; looking at, withdrawing and deleting one's own photos always works. A changed text (`TrainingNotice.Version`) is shown to everybody again.

| Who | May |
|---|---|
| Switched-on user | upload, label and delete their own projects |
| Switched-off user | look at and delete their own projects |
| Anyone else, administrators included | not see another user's projects |
| The owner's linked iPhone (device key) | the same as the owner in the browser, through `/api/v1/me/wall-training` ([companion-api.md](companion-api.md#wall-training)) |
| A visitor without an account | only the photos of this browser, [below](#without-an-account) |
| Kiosk tablet, visitor link, a browser signed in with an API key, any other API key | nothing |

## Without an account

While Wall Training is open to everybody, a visitor can upload without an account. Their first upload stores a guest (`TrainingGuests`: a hash of a random secret, the last visit, the notice accepted) and sets the secret as the cookie `__Host-bw_training_guest` (HttpOnly, Secure, SameSite=Lax). Looking at the page stores nothing. A guest is no user: the cookie counts only on Wall Training's own pages, `/tools`, the live connection and the browser's upload and preview routes, never on an app or API route, and not on a tablet or a visitor link.

| Limit | Guest |
|---|---|
| Photos | 5 |
| Bytes | 500 MB, or `TRAINING__QUOTABYTES` when that is less |
| Uploads per client address (IPv6: per /64) | 10 an hour, one at a time, counted in memory |
| All guests together | `TRAINING__GUESTTOTALQUOTABYTES`, checked at upload and at confirm; confirming again replaces the version nobody has decided on |
| Uploads received at the same moment, all guests together | 4 |
| Sending a version | 10 tries an hour per guest, in memory; 20 versions per photo for everybody |
| Waiting for recognition | a new one is refused while 20 photos of guests wait; signed-in people's photos are read first |

A cleared cookie makes a new guest, so the total limit is the real guard. The address limit needs the real client address: behind a proxy see `BLOCWERK__SERVER__TRUSTEDPROXIES__0`.

**Guests upload only where the client's address can be believed**: `BLOCWERK__SERVER__TRUSTEDPROXIES__0` lists the reverse proxy, no listed network is wider than /8 (IPv4) or /16 (IPv6), or `BLOCWERK__PUBLICWALLS__ALLOWUNTRUSTEDPROXY=true` says the app is reachable only through its proxy. Otherwise the page offers signing in and the start logs a warning. Accounts are not affected. A request with an `Authorization` header is never a guest's.

Signing in moves nothing by itself. The Wall Training page asks a signed-in person once whether this browser's photos are theirs. "Move them to my account" moves all of them and removes the cookie; when the account has no room for all of them, none moves and the page says what to delete. "Not mine" leaves them with the guest and is remembered until sign-out. 30 days after the last visit a daily job deletes the guest and their photos. Of a photo with an approved version only the approved versions stay, without an owner; the original, preview, draft and other versions go. If no approval is left, the same job deletes the rest.

## Photos

- File upload, or a panel photo of the owner's own wall ([below](#photos-of-a-wall)). A photo is never fetched from a web address.
- JPEG, PNG, WebP or HEIC, at most 40 MB and the app's pixel limit, short side at least 800 pixels. Type and size are read from the file before it is decoded.
- The stored photo is drawn again from the pixels: upright, sRGB, with no EXIF, location, XMP, comments or colour profile.
- The same photo cannot be uploaded twice by one user. A similar one is pointed out to its owner only.
- Files live in `training/` under the wall-image storage root. Nothing but the owner's preview route serves them.

## Photos of a wall

Per wall there is a switch, "Offer this wall's photos for training". It is off by default. On the website the owner finds it in the wall's settings ("Help improve hold detection"). While it is on, the owner is offered to make the training photos where they finish a wall update themselves (the finished look-over, or the update's last page when there is none), and on the settings card. A look-over finished by another admin brings no offer. The crop dialogue says to whoever may crop, admins of the wall included, when saving also takes a training photo back. The app can do the same over `/api/v1/walls/{id}/training` from app API 1.8.0 ([companion-api.md](companion-api.md#a-walls-own-photos)).

- Only the wall's owner sees and changes it, in their own browser session or with their linked iPhone, not at a kiosk. Switching on also needs Wall Training for that account and the current notice read; an unread notice does not hide the switch. Switching off needs neither. Gym sections and the demo wall have no switch.
- Stored: who agreed, when, and the version of the text (`TrainingWallStatement`; a test holds the text to its version). When the text changes, no new photos are made until the owner agrees to the new one.
- Beside the switch the owner reads what of the wall is used and what is not (`TrainingWallFacts`). The website and the app take it from there.
- Switching on makes nothing. While no look-over waits, the owner can make one training photo from each current panel photo with one tap (`OfferAsync`, `MakeAsync`). A second tap makes no second one. Photos somebody had removed are left out, and so are 3D scans. A wall that has only the old single photo, no panels, gets no offer.
- A panel picture the owner already uploaded by hand is not made a second time: the first tap ties the upload to the panel. It stays an upload, so nothing that happens to the wall takes it back.
- The photo goes through the same steps as an upload: drawn again without metadata, quota, then the detector. The owner still states the source, checks and confirms it, and an administrator still approves it.

| In the draft | From |
|---|---|
| Holds | the live holds of that panel, without virtual holds and names, and under new ids, so that a bundle does not lead back to the wall |
| Checked from the start | holds a person added on this photo, and holds answered one by one in the look-over (one tap that settles many findings counts for none of them, and neither does any answer from before 31 December 2026, when the two could not be told apart) |
| Not checked | every other hold: found by the detector, carried over from an older photo, or kept without being found again. Changing its label here checks it, and so does **Right**; a new name or a save that changes nothing does not. |
| Proposal | a fresh detection on the photo. Each wall hold is tied to the detected one on the same spot (boxes overlap by at least 0.3); a detected volume becomes a volume area. |
| Known wrong | detections on a spot answered "not a hold" on the wall (one by one, as above), and detected holds the owner deletes here |

A detection the wall has no hold for, and nobody was asked about, is neither a label nor known wrong. A spot answered "not a hold" that the fresh detection does not propose again is not listed.

Switching off takes back every training photo made from the wall, in one transaction: photos with confirmed versions are [withdrawn](#withdrawing), drafts are deleted. A photo being stored at that moment is taken back too; a detection or a confirm still running writes nothing. Deleting the wall does the same. A new owner has not agreed: the agreement counts only for the person who gave it, and it goes with their account and their photos. Code that ever gives a wall to somebody else must call `TrainingWallConsents.EndAsync`.

Removing an earlier wall photo for good takes back the training photo made from it as well; the switch stays on. So does cropping a panel photo, since the part cut off is not to be shown any more, uploading a new main photo in its place, and emptying the wall after its first scan to start again. The same picture kept by an update counts as the same photo. The next tap makes a new one from the photo as it is then.

## Labelling

After an upload the hold detector runs in the background, one photo at a time, on the full photo and behind the app's recognition gate. It also outlines the holds and reads their colours. Closing the page does not stop it; after a restart the waiting photos are taken up again. If it fails, the owner can try again or mark the holds by hand.

- Photos take turns by owner, so one person's many uploads do not hold up everyone else's. A photo is tried at most three times in all, "Detect again" included (runs a restart cut short count); after that the button is gone and the owner labels it by hand.
- What the detector proposed is stored once and never changed. The detector's only label, "white" for a volume, is kept as a volume hint.
- The first draft is that proposal. The project page opens it in the wall editor with only the hold tools (add, move, shape, colour, name, delete): no virtual holds, no "changed" marks, no wall border.
- Under the editor, "Next not checked" steps through the holds nobody vouched for yet (ignored parts left out); the photo zooms onto each. Those the detector was unsure of (confidence below 0.45) come first. **Right** says a hold needs no change: it counts as checked, is saved at once and apart from other changes, and the next hold comes. A "Right" within half a second of the last one is not counted, so a double tap never answers for a hold nobody has seen; the page says so when it was about another hold. "Not sure after all" takes back what was said about the hold the walk stands at, and about no other. A hold with an unsaved edit has nothing to say "Right" to: the edit counts once it is saved. In the editor's window the highlight "Not checked yet" does the same, with "Right" on the picked hold's card; going back takes it back. Phone: the editor's tools sit in a dock at the bottom of the screen; the page leaves room to scroll past it.
- The labels are one JSON draft on the project, never hold rows. The editor's holds exist only in the page.
- Each save carries the draft's edit stamp. A save from an older page (another tab) is refused and writes nothing. The refused change stays unsaved in that page until the newest labels are loaded; the pre-deploy save reports it as not saved.
- Shapes are checked on the server: finite numbers, at most 256 points and 16 holes per hold, at most 3000 holds.

## Source

**Finish** on the project page asks three things and sends the photo: whether every hold has an outline (yes is "whole image checked"), whether a person is in it (then they have to be marked first), and who took it. The statement stands beside the button and stays in sight; sending accepts it. The sheet also says what confirm warns about.

Before a photo can be confirmed its owner states where it comes from and accepts the statement:

| Source | Also needed |
|---|---|
| I took this photo | – |
| I have permission | who gave it |
| Open licence | CC0, CC BY or CC BY-SA, the licence text and the author to credit |
| Other | a description |

## Areas, merge and split

Next to the holds, the project page has an area layer (the **Areas** tab). One drag on the photo draws a box of the chosen kind:

| Kind | Meaning |
|---|---|
| Volume | A volume, labelled as its own class. What the detector called a volume starts as one. |
| Ignore | Pixels left out of training, with a reason (a person, a mat, another wall, blurred, other). |
| Checked | Every hold in here is labelled, so a spot without a hold has none. |

- "Whole image checked" says the same for the whole photo outside the ignored parts.
- An edit to a hold inside a checked area marks that area as changed since it was checked, and clears "whole image checked". The owner checks it again before it counts.
- Areas are at most 200 per photo, 64 points each, kept inside the photo.
- Merge and split work as on a wall, with the same outline maths, but on the draft: a merged hold remembers both proposed holds it came from, a cut-off part the one it was cut from. Undo works while nothing was saved since.
- The app does the same over `…/me/wall-training/projects/{id}/holds` (merge, split, their previews and undo), with the draft's stamp: a merge or split on labels saved meanwhile is 409. Its undo steps are kept in the server's memory, the newest one per user, for an hour; after a restart there is nothing to undo.
- **Right** and "Not sure after all" are there for the app too (`PUT …/projects/{id}/holds/{holdId}/right`, from app API 1.7.0), one hold at a time and with the draft's stamp.

## Pull direction and squeeze

- The **Pull direction** tool is the wall editor's own: a hold's pull direction, and in its squeeze mode a pinch's axis. A photo made from a wall brings the wall's arrows along; photos made before that do not get them later.
- An arrow says nothing about the outline, wherever it came from. It makes no hold checked, and a save that changes only arrows leaves the checked areas and "Whole image checked" as they were.
- No arrow means that nobody said a direction, never that there is none, also where the whole image is checked. Learn only from holds that have one, and turn the arrows with the picture when it is mirrored or turned.
- A merge takes an arrow the kept hold has not from the other one; both parts of a split keep it.

## Confirm and versions

**Finish** (in the app: confirm) freezes the saved labels as the next version: a zip that never changes (format `blocwerk-training/1`).

| File | Content |
|---|---|
| `bundle.json` | ids, version, the version it replaces, image facts, source statement, model facts, holds, areas, rejected detections |
| `image.jpg` | the stored photo, upright and without metadata; areas marked as a person painted grey |
| `proposal.json` | what the detector proposed, unchanged |
| `manifest.json` | SHA-256 and size of the three files above |

- A hold's `pull` and `squeeze` in `bundle.json` are `[x, y]`, a direction of length 1 in pixels of `image.jpg` (x right, y down); for `squeeze`, `[-x, -y]` is the same. They are left out where nobody said one, as in every bundle from before. The format stays `blocwerk-training/1`: old bundles read as before.
- Coordinates in `bundle.json` are pixels of `image.jpg`; `proposal.json` is the detector's answer as stored, in photo fractions. No user id or name is in the bundle, and neither is who gave permission (that stays on the server for the administrator); the author credit is in it, as the licence asks.
- A bundle is byte-for-byte the same for the same input on the same runtime and system; JPEG and zip encoders of other versions may differ, the hashes in `manifest.json` always describe the files as written.
- What happened to each hold (accepted, moved, reshaped, relabelled, added, merged, split) is worked out on the server by comparing draft and proposal. A hold still as it came from a wall is `from-wall`, also when somebody said **Right** to it. Moves and reshapes under 2 pixels or 1 % of the hold's size do not count.
- Checked: whole image checked (outside ignored parts), inside a checked area, or edited by the person or said to be right by them (`checkedBy`: `whole-image`, `area`, `edited`). An untouched detection with nothing said is not checked; a deleted detection is listed as a known wrong one.
- Confirm is refused without a complete source statement, with nothing checked, with an outline off the photo, or from a page whose labels were saved meanwhile. It warns about blur, unchecked detections and a photo less than half checked.
- Name and source change only on a draft. **Edit labels** opens a new draft; the confirmed versions stay. The next confirm is the next version.
- Nothing enters training until an instance administrator approves that very version: **Administration → Wall Training** lists the versions waiting, with the bundle image (people already grey), its outlines, and the source statement as it was confirmed with that version, including who gave permission (kept on the server, never in the bundle). *Approve* or *Do not use*; either can be changed later (**Decided**), and a withdrawn version is out of reach. Administrators see neither drafts nor who uploaded.

- **One by one** (a phone starts here) or **Grid** (a wide window starts here), where several ticked photos are approved together; each approval is recorded on its own version. **Undo** puts what was just decided back to waiting.
- *Do not use* takes a reason (or none). The owner reads it next to the version.
- A decision from the list counts only while the version still waits. One that was decided or withdrawn meanwhile, or replaced by a newer version of the photo, is left alone and said so; a replaced version is no longer listed, and its owner reads that it was replaced. Several ticked photos are decided all or none. A change under **Decided** counts only while the decision shown is still the latest.
- The grid and the decided list show small copies (people grey), loaded as they come into view, for administrators only and `no-store` like the large image. Outlines and small copies are kept in memory for up to 30 minutes, so that a version's bundle is not read again on every click.
- Keys on a keyboard, one by one: A approve, N do not use, L later, U undo.

## Download for training

**Administration → Wall Training → Download for training** (`GET /api/wall-training/admin/export?since=…`, instance administrators in their own browser session, no API key, `no-store`). Per photo it takes the newest approved version that is not withdrawn, when a version of it was approved in the window; the window uses approval and withdrawal times. Every download is recorded, and its end (`until`, also in the `X-Training-Until` header and `report.json`) is the start for the next one.

| Path | Content |
|---|---|
| `bundles/<id>.zip` | the frozen bundles |
| `images/<split>/<id>.jpg` | the photo with pixels nobody checked, and ignored ones, painted grey |
| `labels/<split>/<id>.txt` | YOLO segmentation: class, then the outline as fractions; holes filled |
| `coco/<split>.json` | COCO: box and polygon, or an uncompressed run-length mask (with `iscrowd: 0`, which pycocotools reads) for an outline with holes; `area` leaves the holes out. An annotation also has the hold's `pull` and `squeeze` as in the bundle, where there is one |
| `label-studio/` | `tasks-01.json`, `tasks-02.json`, … for Label Studio, about 25 MB each (the checked labels as annotations, the detector's proposal as predictions, holes filled), the matching `config.xml`, and a `README.txt` on how to open it with the pictures in `images/` |
| `data.yaml` | YOLO layout (paths relative to the file; all three split folders exist, also when empty) and classes: `0 hold`, `1 volume` (check the order against the training workspace) |
| `split.json` | bundle, photo, group, split and `trainFor`: what the photo may be trained for |
| `README.txt` | how many photos were given for finding holds alone, and what their labels leave out |
| `credits.txt` | author credits of open-licence photos |
| `withdrawn.json` | versions withdrawn in the window, with their SHA-256, to drop earlier copies |
| `report.json` | counts (also of labels with a pull direction or a squeeze axis), labels dropped at the painted edge, unchecked holds not used, photos left out (blurry, missing, damaged, withdrawn while the download ran, like photos in different splits) |

- **What a photo may be trained for** goes by the statement its owner accepted with that version: `["holds","outlines","directions"]` from statement version 2, `["holds"]` before, when it named the hold detector alone. It is said per photo as `trainFor` in `split.json` and in the Label Studio tasks, as `train_for` with each image in `coco/`, and counted in `report.json` (`photosForHoldsOnly`). **A photo for `holds` alone gives no outline to any label file**, and no arrows: `coco/` has its box without a segmentation, `labels/` the four corners of the box, `label-studio/` a rectangle, also for what the detector proposed. Its frozen bundle still has the outlines, so do not take them from there; `README.txt` in the download says so, with the number of such photos. An app that does not say which text it showed counts as the first. Confirming the photo again under the new statement gives a version for all three.
- Kept, not grey: the whole photo when it was checked as a whole, else the checked areas and the holds the person edited or said to be right; ignored areas are always grey. Only checked holds and the volumes are labels; one with less than half left inside is dropped.
- Splits are by group, never by image, and **a photo's split never changes once it was exported**; stored splits are never rewritten. Each exported photo's split is stored with its 64-bit perceptual hash (and that of its mirror image).
  - A photo exported before goes out in its stored split.
  - New photos whose hashes (also mirrored) differ in at most 10 bits are one group. A group is compared with every stored photo, from all earlier downloads: like stored photos of one split, it takes that split; like stored photos of different splits, it is left out of this download and listed in `report.json`.
  - Any other group is wholly train (80 %), val (10 %) or test (10 %), decided by its key.
  - Users never learn that someone else uploaded a similar photo.
- Photos measured blurrier than `TRAINING__EXPORTMINSHARPNESS` (default 20) are left out and named in the report.

## Withdrawing

**Withdraw** takes a photo back for good: every version leaves later downloads, and the photo and bundle files are removed at once. Only ids, hashes and dates stay (the title becomes "Withdrawn photo"; the source text, licence and credit are cleared), so a trainer can drop old copies. A switched-off user can still withdraw. Deleting a project that has versions withdraws it; deleting a withdrawn one succeeds and leaves the same. Withdrawn projects do not count against the quota.

## The owner's list

Each photo says what became of it:

| Text | Meaning |
|---|---|
| Not finished | not sent yet, or opened again with no version approved |
| Waiting for an administrator | sent, not decided |
| Approved for training | a version is approved, in no download yet |
| Used for training | a download was made that took it (it has a split and is not blurrier than the limit). The server does not know what was trained with it |
| Not used | no version is approved, the newest was kept out; the administrator's reason stands below |
| Withdrawn | withdrawn by its owner |

As in the download, the newest approved version counts. A second line says what else there is: the photo was opened again and the changes are not sent, a newer version waits, a newer version was not taken, or a photo already downloaded has no approved version left, so later downloads leave it out (and whether a newer version waits).

## Removing

Deleting a project removes its files at once. Deleting an account removes all its training projects. Merging accounts moves the projects and the agreements for walls to the surviving account; the account's own switch does not move, unless it is off: if either account was switched off, the surviving one is.

Database and file backups keep older data until they expire.

What stays differs: withdrawing keeps the ids, hashes and dates of every photo that was confirmed, downloaded or not. Deleting the account removes those too and leaves only the stored split of each downloaded photo (`TrainingSplits`: its perceptual hashes, split, group and time, under an id that no longer leads to anybody).

## Settings

| Environment | `Blocwerk:…` | Default |
|---|---|---|
| `TRAINING__OPENTOEVERYBODY` | `Training:OpenToEverybody` | unset: everybody. `false`: named people. A level chosen on the Wall Training page wins |
| `TRAINING__QUOTABYTES` | `Training:QuotaBytes` | 2 GB per user |
| `TRAINING__TOTALQUOTABYTES` | `Training:TotalQuotaBytes` | 20 GB, 0: no limit. All users together, a number of bytes, e.g. `5368709120` for 5 GB. Anything else (`5GB`, a negative number) stops the start |
| `TRAINING__GUESTTOTALQUOTABYTES` | `Training:GuestTotalQuotaBytes` | 5 GB, 0: no limit of their own. All visitors without an account together, inside the total. |
| `TRAINING__MAXPROJECTSPERUSER` | `Training:MaxProjectsPerUser` | 100 |
| `TRAINING__MAXUPLOADBYTES` | `Training:MaxUploadBytes` | 40 MB |
| `TRAINING__PARALLELINTAKES` | `Training:ParallelIntakes` | 2 photos decoded at once, all users together |
| `TRAINING__EXPORTMINSHARPNESS` | `Training:ExportMinSharpness` | 20; blurrier photos stay out of downloads |

**A person's bytes** count for a new photo and for each version sent, because every version is a file of its own. A version that does not fit is refused, which the page says before the last questions, and the labels stay saved; the person deletes a photo they no longer need and sends again.

**The total** stops new photos only, uploaded or made from a wall, for everybody. Photos already there can still be labelled and sent, so nobody loses work; their versions, and photos arriving at the same moment, can take it somewhat over the limit. Leave room on the volume for that. Administrators see how much is used above the list of people, marked from 80 percent on. Withdrawn photos take nothing.

The Helm chart sets `TRAINING__OPENTOEVERYBODY` and `TRAINING__TOTALQUOTABYTES` in `web.env`, and that wins over the same keys in the app's Secret: set them in the chart's values, not in the Secret.

One user has one upload in progress at a time. An upload is written to disk as it arrives and decoded only in its turn. A daily sweep removes files in `training/` that no project names and that are older than a day.

HEIC needs `heif-convert`, as wall photos do.

## Going back to an older version

A version before `AddTrainingGuests` cannot read a photo that has no user (a guest's, or an approved one whose guest is gone): its administrator pages and the training download fail on such a row. Download what you want to keep, then run this before starting it:

```sql
DELETE FROM "TrainingProjects" WHERE "OwnerUserId" IS NULL;
```

Their versions go with them, their files within a day. Guests' photos are lost by this. Undoing the migration deletes the rows by itself.

A version before the three levels (`AddTrainingAccessLevel`) knows only `TRAINING__OPENTOEVERYBODY` and ignores what was chosen on the page: set it to `true` or `false` to match before starting the older one. It also has no total limit unless `TRAINING__TOTALQUOTABYTES` is set.

A version before `AddTrainingSwitchedOff` (1.29 and older) reads every row of `TrainingAccesses` as "on", also those switched off here. Before starting one on this database, run:

```sql
DELETE FROM "TrainingAccesses" WHERE "SwitchedOffAt" IS NOT NULL;
```

Those people are then without an answer: off, unless the instance is open to everybody. The older version cannot leave anybody out, so set `TRAINING__OPENTOEVERYBODY` to `false` as well. Undoing the migration deletes the rows by itself.
