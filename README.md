# me-logger

A personal app for logging when things happen, with an Angular frontend and a .NET backend
API. Each user keeps a list of their own **event types** (e.g. "Took laxative", with a
quantity, or "Was constipated", without one; a type can also have a short text field, e.g.
"Ate" with "What?") and logs one with a tap. Anything else can be
logged as free text. There is no reporting yet: this is just the data entry. Started from
`me-glipper` (itself forked from `me-tracker`).

The app has three pages, swiped between:

- **Log** — when (now, unless changed), then a row per event type: a quantity box for types
  that have one (whole or fractional, up to 2 decimal places; starting at the type's default, or
  empty if it has none), a text box for
  types that have one (optional), an optional note, and a Log button. Below them, a free-text "Something else"
  row.
- **History** — every event logged, newest first and grouped by day. An event logged in
  error can be deleted.
- **Event types** — add, edit (name; quantity with optional label and default; text field
  with optional label), reorder and archive the event types. An archived type no
  longer appears on the Log page, but the events already logged against it keep it; it can
  be restored.

Ongoing work and known issues are tracked in `TODO`.

## Architecture

| Component | Technology | Location |
|-----------|-----------|----------|
| Frontend | Angular (PWA) | `code/angular/` |
| Backend API | .NET 10 (ASP.NET Core) | `code/dotnet/Api/` |
| Database | SQLite, schema managed by DbUp migrations | mounted from a private directory outside the repo |

Both run on a home server, each in its own Docker container: the API, and nginx serving the built Angular app. A reverse proxy (the `hosted-caddy` repo) serves them together at `https://me-logger.gsej.co.uk`, sending `/api/*` to the API and everything else to the frontend.

The API reads and writes a SQLite database file that lives outside the repo in a private directory, which also holds the API keys in a `.env` file written by the deploy (see [Secrets](#secrets)).

The schema is created and changed by numbered SQL migrations in `code/dotnet/Api/Migrations/`, which the API runs on startup (DbUp).

## Admin users

Admins see a 4th page, **Users**, where they can make other users admins (or not) and set
which users each user manages. Other users see a read-only **Me** page with their own
details instead. Backup and restore are admin-only.

A user who manages others gets a people icon at the left of the footer, opposite π. It
switches the app to a managed user: you see and change their data as they would, under an
amber "Viewing as …" bar with a Stop button. Admin pages are unavailable while viewing as
someone else.

The
first admin is set by `Admin__InitialUser`, which the deploy writes to the box's `.env` from
`melogger_initial_user` in `ansible/roles/melogger/defaults/main.yml` (`gsej`). At startup, if no user is an admin, the API makes that user
one (creating their user row if needed). Once any admin exists the setting does nothing,
so it only matters for a new database, or one where every admin has been removed (a
restart then restores it). In local development `appsettings.Development.json` makes
`ApiUser` the initial admin.

## Signing in

Users sign in through Keycloak (the `hosted-keycloak` repo, realm `gsej`), which me-glipper
and me-tracker will share, so signing in to one app covers them all. The API runs the OpenID
Connect exchange (`Api/OidcLogin.cs`) and gives the browser an HttpOnly session cookie, which
lasts 30 days and is renewed with use. The keys that encrypt it are in `keys/` beside the
database.

At their first sign-in a Keycloak user is linked to the app user with the same name, or a new
user is created. After that the link is by Keycloak's permanent ID, so a rename there is
harmless. Signing out also ends the Keycloak session. Disabling someone in Keycloak doesn't end
a session they already have here.

**API keys** are for scripts (such as the backup scripts) and local development, in the
`X-API-Key` header; the deployed app doesn't use them. A key gives everything its user can do and
doesn't expire. It takes precedence over a session. Users don't need one: a user with no entry in
`me-logger.apikeys`, or a blank key, can only sign in. Sign-in is off unless `Oidc__Authority` is set, which `docker-compose.yml` does.

## Secrets

No secrets are stored in this repo or as files on the control machine. The deploy
scripts read them from **KeePassXC** through Secret Service (`secret-tool`), and the SSH
deploy key comes from KeePassXC's SSH agent. KeePassXC must be unlocked to deploy. Setting
KeePassXC up is covered in the `osinstall` repo: `linux/arch/common/keepassxc.md`.

| KeePassXC entry (`homelab` group) | What | Used by |
|---|---|---|
| `me-logger.apikeys` | API keys as JSON, one object per user, e.g. `[{"UserId":"gsej","Key":"…"}, …]`. Only for users whose scripts need one; a blank key counts as none. Each key must be unique or the API won't start. | `deploy.sh` → `/opt/me-logger-data/.env` on the box |
| `me-logger.oidc.client-secret` | This app's client secret in Keycloak. `hosted-keycloak`'s `realm/` sets the same value on the client. | `deploy.sh` → `/opt/me-logger-data/.env` on the box |
| `me-logger.deploy-key` | SSH deploy private key, as an attachment loaded into the agent. The public half is committed as `ansible/secrets/deploy_key.pub`. | Ansible (SSH); Terraform injects the public key |
| `proxmox-m900.root.password` | Proxmox `root@pam` password | `infra/plan-m900.sh`, `infra/apply-m900.sh` |

To add a Secret Service entry on a new machine (it prompts for the value, input hidden):

```bash
secret-tool store --label=me-logger.apikeys Title me-logger.apikeys
secret-tool store --label=proxmox-m900.root.password Title proxmox-m900.root.password
```

Check one is there without printing it:
`secret-tool lookup Title me-logger.apikeys >/dev/null && echo found`.

The deploy key is added in the KeePassXC UI: attach the private key to the entry, then on
its **SSH Agent** tab select that attachment. Check with `ssh-add -l` (`me-logger-lxc`).

## Deployment

Both parts are deployed to a **Proxmox** LXC as Infrastructure-as-Code:

- **`infra/`** — Terraform builds an unprivileged Ubuntu 24.04 LXC on the Proxmox
  host (M900), with a dedicated persistent volume for the SQLite DB. See
  `infra/README.md`.
- **`ansible/`** — Ansible installs Docker, clones this repo, and builds/starts
  the API and the frontend from `docker-compose.yml`. See `ansible/README.md`.

To deploy, push to `master` (the box builds from its own clone), then run:

```bash
./deploy.sh
```

`docker-compose.yml` has two services:

- **`api`** builds from `code/dotnet/Api/Dockerfile` and runs on port 5200,
  mounting the DB volume and `.env` from `/opt/me-logger-data` (provisioned by
  Terraform/Ansible).
- **`web`** builds the Angular app with `code/angular/Dockerfile` and serves it
  with nginx on port 5201. The build bakes in the commit hash and an empty API
  URL (`ng build --define API_URL=''`), so the app calls `/api/...` on whichever
  site served it. Without these defines, as in local development, the app uses
  `http://localhost:5200` and shows `local` as the UI version in the π settings
  modal.

The proxy in `hosted-caddy` is what makes them public; nothing on this box is
exposed to the internet directly.

Because `docker-compose.yml` uses those absolute paths, it is a
**deployment** compose — for local dev run the API directly with
`dotnet run --project code/dotnet/Api` instead.

Database migrations run when the API starts, so take a backup before deploying a change that
adds one. If a migration fails, its transaction rolls back and the API doesn't start, so the
deploy's health check fails and the data is left as it was.

### Verifying the running build

The health endpoint returns the git hash the image was built from:

```bash
curl https://me-logger.gsej.co.uk/api/healthz
# {"status":"Healthy","gitHash":"abc1234"}
```

Compare against `git rev-parse --short HEAD` to confirm the new image is serving.
