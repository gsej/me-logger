# AGENTS.md

Guidance for working in this repo. Architecture and deployment are documented in
`README.md` — this file focuses on how to build/test/run and the conventions and
gotchas that aren't obvious from the code.

## What this is

A personal event logger: each user records when things happen, either as one of their own
event types (optionally with a quantity) or as free text, each with optional
notes. Started from `me-glipper` (a GLP-1 dose tracker, itself forked from the weight
tracker `me-tracker`); the structure and tooling are inherited from there — treat it as
production software. Clean, reusable patterns (test scaffolding, clear layering) are valued.

## Layout

- `code/dotnet/` — ASP.NET Core Web API (`Api/`) + xUnit tests (`Tests/`), `me-logger.sln`.
- `code/angular/` — Angular PWA frontend.
- `code/tests/rest/` — `.http` files for hitting the API by hand.

## Toolchain (current)

- **.NET 10** (`net10.0`) — both `Api` and `Tests`.
- **Angular 22**, **TypeScript ~6.0**. Uses the `@angular/build` application builder.
- **Node**: Angular 22 requires Node ≥ 22.22.3 (or ≥24.15.0 / ≥26). The frontend image builds with `node:22`.
- **`@angular/build` must track the Angular major** — after `ng update` it can get
  pinned to a newer major than core (e.g. 22 while on 19); fix it to match.

## Common commands

Backend (from `code/dotnet/`):
```bash
dotnet build
dotnet test                     # xUnit
dotnet run --project Api        # local API on http://localhost:5200
```

Frontend (from `code/angular/`):
```bash
npm start                       # ng serve on http://localhost:4200
npm run build                   # output to dist/me-logger/browser
npx ng test --watch=false --browsers=ChromeHeadless
```

Local dev: the API's `appsettings.json` uses a local SQLite file and an API key
of `apikey` (user `ApiUser`). The Angular app's `apiUrl` and UI git hash are
build-time constants (`ng build --define API_URL=… --define GIT_HASH=…`, see
`src/build-constants.d.ts`). Without them, as in local dev, it uses
`http://localhost:5200` and `local`.
New app versions are announced by an update banner (`AppUpdateService`, via
`SwUpdate`), which also checks for updates when the app returns to the foreground.
The service worker is off in `ng serve`, so the banner never shows in local dev.

## Testing conventions

- **xUnit + AwesomeAssertions** (a FluentAssertions fork — do **not** add
  FluentAssertions) + **NSubstitute** for mocks.
- **Integration tests** use `Tests/Integration/ApiTestFactory.cs` — a
  `WebApplicationFactory<Program>` that runs the API in-process against a
  throwaway temp SQLite file, with test API keys for users `alice`/`bob`. Reuse
  it for any endpoint/auth/per-user-scoping test. `Program` is a non-static
  class specifically so it can be the factory's entry point.
- **Repository tests** (`Tests/DataAccess/`) run against a temp SQLite file per
  test class.
- Angular: the default CLI scaffold specs were removed. There are currently **no**
  Angular specs, so `ng test` errors with `TS18003` until a real spec is added.
  There's no CI: the frontend is only compiled when the box builds its Docker image.

## Domain / API notes

- **Event types** (`EventTypes` table, `/api/event-types`) belong to a user: `Name`,
  `HasQuantity` with an optional `QuantityLabel` (e.g. "pills") and `DefaultQuantity` (≥ 0.01, at
  most 2 decimal places;
  the Log page pre-fills it, and with none the box starts empty), `HasText` with an optional
  `TextLabel` (e.g. "Which food?"; the input is distinct from `Notes`), `SortOrder` (the Log page's order) and `Archived`. `DELETE` **archives** a type rather than
  deleting it, because events refer to it; `PUT` with `archived: false` restores it. `GET`
  returns only active types unless `?includeArchived=true`. Two active types of one user
  can't share a name (ignoring case): that is a `409`. The label and default fields are
  only kept while their `Has…` flag is on; the API clears them otherwise.
- **Events** (`Events` table, `/api/events`): `OccurredAt` (defaults to now on the server
  when the request leaves it out), `EventTypeId` (NULL for a free-text event),
  `Description`, `Quantity` and `Notes`. For a typed event the server copies the type's
  name into `Description`, so renaming a type later doesn't rewrite history. A type with a
  quantity needs a number ≥ 0.01 with at most 2 decimal places; anything else must have no
  quantity (else `400`). Quantities (`Quantity` and `DefaultQuantity`) are decimals stored as
  invariant-culture TEXT with trailing zeros dropped (`2`, `2.5`, `0.25`; migration 0006), so
  whole numbers display as integers and fractional ones to at most 2 dp.
  `Text` is optional (blank is stored as `NULL`) and only allowed for a type with
  `HasText`; free-text events use `Description` instead. Only
  unarchived types of the caller can be logged. `Events.EventTypeId` is a foreign key,
  enforced because every repository adds `Foreign Keys=True` to its connection string
  (`ConnectionStrings.WithForeignKeys`).
- **Auth** (`ApiKeyAuthFilter`): an `X-API-Key` header if one is sent (keys come from the
  `ApiKeys` config value), otherwise the session cookie from a Keycloak sign-in
  (`OidcLogin.cs`, `AuthController`). Every request is scoped to the caller's `UserId`.
  Keys are for scripts and local dev; a blank key, in config or in a request, is no key.
  Sign-in is only on when `Oidc:Authority` is set, so not in local dev; the frontend offers it
  only when it shares the API's origin (`AuthService.canSignIn`), and otherwise sends the
  `apikey` from `appsettings.json` (`api.interceptor.ts`).
- **Sign-in routes** are all under `/api/auth/`, because the proxy sends only `/api/*` to the
  API. `ngsw-config.json` must keep `!/api/**` in `navigationUrls`, or the service worker answers
  the login link with the cached app. The callback URLs carry `?ngsw-bypass=1` so it stays out of
  them altogether: on Android it answered Keycloak's POST with a 504. The URLs allowed in
  `hosted-keycloak`'s `realm/main.tf` must match exactly.
- **Users and Keycloak**: `Users.OidcSubject` (migration 0005) is the token's `sub`, set at the
  first sign-in by matching the username (`UserRepository.LinkOidcSubjectAsync`). Backups include
  it; older ones without it keep the current links.
- **Users and admins.** A `Users` row (`UserId`, `IsAdmin`) is created the first time a
  user authenticates. `GET /api/me` returns the caller. Admins also get
  `GET /api/users` and `PUT /api/users/{userId}` (the admin flag; `AdminFilter` answers 403
  to anyone else); an admin can't remove their own admin flag. The first admin comes from
  `Admin__InitialUser`, applied at startup after the migrations, only while no user is an
  admin (`InitialAdmin.cs`). Backups include `isAdmin`; older backups without it keep the
  current flags. The frontend shows admins a 4th page, `admin` (`components/admin-page/`);
  everyone else gets a read-only 4th page, `me` (`components/me-page/`), showing their own
  details. `GET /api/backup` and `POST /api/backup/restore` are admin-only too.
  Users can't be created from the UI; that needs a Keycloak user or an API key in config. Same design
  as me-tracker and me-glipper.
- **"Manages" relationships** (`Manages` table, migration 0003: `ManagerUserId`,
  `ManagedUserId`, cascading on user delete) are set by an admin on the Users page via
  `PUT`/`DELETE /api/users/{managerId}/manages/{managedId}` (idempotent; managing yourself
  is a 400). `/api/me` and `/api/users` return each user's `manages` and `managedBy`.
  Backups include them; older backups without `manages` keep the current relationships, and
  a restore drops pairs whose users aren't in the backup.
- **Acting as a managed user.** An `X-Act-As: <userId>` header makes `ApiKeyAuthFilter` set
  `Items["UserId"]` to that user (and `Items["RealUserId"]` to the caller) if the caller
  manages them; otherwise 403. So every endpoint works as the managed user, read and write.
  Only the caller's own relationships count (no chains), and `AdminFilter` refuses all admin
  endpoints while `RealUserId` is set. `/api/me` adds `realUserId` (null unless acting as
  someone) and `canActAs` (the real user's managed users). Frontend: `ActAsService` keeps
  `act_as` in localStorage and reloads on switch; the interceptor sends the header; a people
  icon opposite π (`components/act-as/`) switches; an amber "Viewing as … · Stop" bar shows
  while acting as someone, and a 403 from `/api/me` then switches back. Same design as
  me-tracker and me-glipper.
- **Per-user isolation** is a real invariant — repositories filter by `userId`;
  one user must never read another's data. Keep it covered by tests.
- **Events are soft-deleted** (a `Deleted` flag); normal reads exclude them, the
  backup endpoint reads everything. Backups (`GET /api/backup`, `POST /api/backup/restore`)
  hold users, event types (archived too) and events (deleted too); a restore replaces the
  whole database.
- **Notes** are optional free text, capped at 500 chars (via `[MaxLength]` on the request
  records; `[ApiController]` turns that into an automatic `400`), with empty/whitespace
  normalised to `NULL` in the repository (`TextValues.NullIfBlank`). Use the name
  **`Notes`** consistently — never `Comment`.
- **Schema changes are DbUp migrations** — numbered SQL scripts in `Api/Migrations/`
  (`0002_AddSomething.sql`, …), embedded in the assembly and run in filename order on
  startup by `DataAccess.DatabaseMigrator` (also in the integration and repository
  tests). Applied scripts are recorded in the `SchemaVersions` table. **Never edit a
  script once it has been deployed** — add a new one. Startup fails if a script fails,
  so a bad migration fails the deploy's health check. SQLite's `ALTER TABLE` can only
  add, rename and drop columns; changing a column's type or constraints needs a table
  rebuild (create new table, copy rows, drop old, rename).
- **Dates are stored/returned as UTC** regardless of server timezone (there's a
  regression test guarding this) — preserve that when touching the data layer.
- SQLite persistence stores dates as ISO `"O"` (so they sort correctly as text).

## Conventions

- The `TODO` file at the repo root tracks ongoing work and known issues.
