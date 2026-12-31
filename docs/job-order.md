# Which job goes first

Accounts have a job priority from 0 to 5. While none is set, site admins have 5 and everybody else 0. A site admin changes it
on the account's page (`/profile/{id}`); the account itself is not shown it anywhere.

A job takes the highest of: who asked, the owner of the wall, and the owner of its gym. It is written on the job when the job
is made, so a later change counts for new jobs only.

The order in a queue:

1. A runner takes the jobs of its own walls first, whatever the priorities.
2. Recognition: somebody waiting at the screen comes before background work.
3. Then by `created at minus priority × step`. So a high priority passes only jobs that are less than `priority × step` older,
   and nothing waits forever. A running job is never interrupted.

| Queue | Env var of the step | Default | Priority 5 passes jobs up to |
|---|---|---|---|
| Recognition (photos) | `RECOGNITION__PRIORITYSTEPMINUTES` | 30 | 2.5 hours older |
| 3D and scans, captures, wall updates | `RUNNERS__PRIORITYSTEPHOURS` | 6 | 30 hours older |

## Who counts, and since when

- A job takes the priority of who asked for it now (a retrain, a re-run, a search), not of who made the capture.
- Captures and wall updates waiting in the app stand by when they were put in line, so an old capture trained again
  does not pass newer work.
- A background recognition job is not given up while a runner that may take it is online, however long others pass it.
- Joining two accounts keeps the staying account's setting; if it has none, the other's. Deleting an account removes it.
