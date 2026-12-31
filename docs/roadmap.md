# The public roadmap

`/roadmap` on the official instance is made from this repository's GitHub issues and milestones. Nothing is edited on
the website.

## How an issue becomes a line

1. Open an issue with the **Roadmap item** form. A maintainer then adds the `roadmap` label. The form does not add it,
   on purpose: anybody can open the form, and strangers' issues could otherwise fill the pages that are read.
2. Fill in Area, Summary and, while something is happening, Now. Summary and Now are read by visitors. Details is not
   shown.
3. Give it a milestone. Its title decides the row: `Website 1.32.x` or `App 0.3.x`. Without a milestone it stands under
   "Later", in the app's row for Area "iPhone app" and in the website's otherwise. Other milestone titles are left out.
4. Tick the steps under Progress from top to bottom. The page calls them Decided, Built, Checked, Ready and Out, and
   counts the ticks up to the first empty one.

Only issues written by the repository's owner, members and collaborators are read. Pull requests are not. An issue that
is not written as the form writes it is left out, and the server logs it once.

## Closing

- A closed issue counts as done. One closed as "not planned" or "duplicate" is left out.
- A closed issue without a milestone is not listed.
- Closing an `App …` milestone makes it the app version that is out; set its due date to the day it came out. Its items
  are listed as what it brought.
- The website version that is out is the newest release that is not a prerelease, with its notes' list entries.
- A closed `Website …` milestone is not shown.

## Dates

A milestone's due date reads "planned for 2 January". Once that day is over it reads "soon", and without one "no date
yet". A release none of whose items has its first tick reads "still being discussed".

## How fresh it is

The server reads GitHub anonymously, at most once an hour (`Blocwerk:Releases`, the same settings as What's new), so a
change can take an hour to show. When GitHub cannot be reached the last answer stays.
