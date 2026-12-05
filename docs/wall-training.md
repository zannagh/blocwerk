# Wall Training

Users label photos of climbing walls so the hold detector can be trained on them. A training photo is its own thing (a *training project*). It is never a wall: no wall list, feed, offline cache or runner job sees it.

## Access

Off for everyone. An instance administrator switches a user on under **Administration → Wall Training**.

| Who | May |
|---|---|
| Switched-on user | upload, label and delete their own projects |
| Switched-off user | look at and delete their own projects |
| Anyone else, administrators included | not see another user's projects |
| Kiosk tablet, visitor link, API key, linked device | nothing |

## Photos

- File upload only. A photo is never fetched from a web address.
- JPEG, PNG, WebP or HEIC, at most 40 MB and the app's pixel limit, short side at least 800 pixels. Type and size are read from the file before it is decoded.
- The stored photo is drawn again from the pixels: upright, sRGB, with no EXIF, location, XMP, comments or colour profile.
- The same photo cannot be uploaded twice by one user. A similar one is pointed out to its owner only.
- Files live in `training/` under the wall-image storage root. Nothing but the owner's preview route serves them.

## Source

Before a photo can be confirmed its owner states where it comes from and accepts the statement:

| Source | Also needed |
|---|---|
| I took this photo | – |
| I have permission | who gave it |
| Open licence | CC0, CC BY or CC BY-SA, the licence text and the author to credit |
| Other | a description |

## Removing

Deleting a project removes its files at once. Deleting an account removes all its training projects. Merging accounts moves the projects to the surviving account; the switch does not move.

Database and file backups keep older data until they expire.

## Settings

| Environment | `Blocwerk:…` | Default |
|---|---|---|
| `TRAINING__QUOTABYTES` | `Training:QuotaBytes` | 2 GB per user |
| `TRAINING__MAXPROJECTSPERUSER` | `Training:MaxProjectsPerUser` | 100 |
| `TRAINING__MAXUPLOADBYTES` | `Training:MaxUploadBytes` | 40 MB |
| `TRAINING__PARALLELINTAKES` | `Training:ParallelIntakes` | 2 photos decoded at once, all users together |

One user has one upload in progress at a time. An upload is written to disk as it arrives and decoded only in its turn. A daily sweep removes files in `training/` that no project names and that are older than a day.

HEIC needs `heif-convert`, as wall photos do.
