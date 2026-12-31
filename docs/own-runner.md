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
