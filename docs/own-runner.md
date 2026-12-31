# Your own runner

A wall's or gym's photos can be worked on by a computer of your own. It connects out to Blocwerk; no port has to be open.
While it is online, the wall's jobs go to it first. When it is offline, or busy for a while, the server's own runner takes
them.

1. Make the runner: on the wall's page under **Your own runners (3D view, finding holds)**, or on the gym's settings page under **The gym's own
   runners**. The key is shown once.
2. Put the key into `docker/own-runner/runner.env`, readable only by you (`chmod 600`), with this one line:

   ```
   RECOGNITION__RUNNERKEY=bwr_...
   ```

3. Put your Blocwerk address into `docker/own-runner/compose.yaml` and start it from that folder:

   ```
   docker compose up -d
   ```

This runner finds holds, traces their outlines, reads markers and matches photos. It runs on a normal computer (amd64 or
arm64), without a graphics card. It fetches the models it needs from your server.

For the 3D view and wall textures a machine with a graphics card is needed; the wall page shows the commands for it when
the runner is made.

Stop it with `docker compose down`. To take its key away, revoke the runner on the same page.

A runner of your own changes who does the work, not where the photos are: they stay stored on the server, which still
makes the smaller sizes it shows.

## Only your own runners

A wall's admin (or a gym's, for all its walls) can switch on "only my own runners". No photo of the wall is then searched,
outlined, measured or turned into 3D on the server or on anybody else's runner.

- Waits for your runner: finding holds, reading markers, outlining the holds of a new photo, matching photos to put holds
  on the 3D model. A phone scan is trained by your own 3D runner; a wall that already has holds takes no phone scan.
- Switched off: building or re-rendering a 3D view from photos or a video, the close-up zoom, colour and pull-direction
  suggestions, improving the outlines and 3D shapes of existing holds, updating a wall that has holds from new photos or a phone scan (starting it over still works), sorting a wall refresh's photos to panels (you
  choose each panel's photo yourself), the 3D help and look comparison in wall updates, training photos.

A re-detect is dropped if you close the page, and other work started from a page can lose its result then; a restart of
the server drops what waits. A search nobody takes within 24 hours is dropped, a phone scan after 14 days. The
photos stay stored on the server, which still makes smaller sizes of them.
