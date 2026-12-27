# HoopTacToe

Two-player, real-time NBA knowledge Tic-Tac-Toe web game.
Graduation project at Işık University — Kaan Berk Kıral (22COMP1014), Mert Volkan (218SE2123).

## Prerequisites
- .NET SDK 10 (version pinned in `global.json`), Windows, Linux or macOS
- Docker Desktop (Windows/macOS) or Docker Engine with the compose plugin (Linux), for SQL Server 2022
- Python 3.11+ (dataset download and the demo package script; standard library only)

## Install (about 10 minutes)
Measured on a fresh clone: about 2 minutes once the SQL Server image (2.3 GB) and the NuGet packages are downloaded;
the first download takes most of the time. Run every command from the repository root.

```bash
# 1. SQL Server password: copy the example and set a strong MSSQL_SA_PASSWORD (upper, lower, digit, symbol)
cp .env.example .env

# 2. Start SQL Server (first run downloads the image)
docker compose up -d sqlserver

# 3. Connection string (stored in user-secrets, never in git); use the password from .env
dotnet user-secrets set "ConnectionStrings:HoopTacToe" "Server=localhost,1433;Database=HoopTacToe;User Id=sa;Password=<your password>;TrustServerCertificate=True" --project src/HoopTacToe.Web

# 4. Development HTTPS certificate (once per machine; on Linux trust it as the .NET docs describe)
dotnet dev-certs https --trust

# 5. Database: either restore the offline demo package (A) or build it from the dataset (B)
#    A) delivered with the thesis: dist/demo-package/HoopTacToe.bak (players, sync history, demo users)
python tools/demo_package.py restore dist/demo-package/HoopTacToe.bak
dotnet tool restore
dotnet ef database update -p src/HoopTacToe.Persistence -s src/HoopTacToe.Web   # only applies migrations newer than the backup
#    B) from scratch: schema, NBA dataset, demo users
dotnet tool restore
dotnet ef database update -p src/HoopTacToe.Persistence -s src/HoopTacToe.Web
python tools/download_dataset.py
dotnet run --project src/HoopTacToe.Web -- import data/raw
dotnet user-secrets set "DemoSeed:Password" "<demo password>" --project src/HoopTacToe.Web
dotnet run --project src/HoopTacToe.Web -- seed-demo

# 6. Run
dotnet run --project src/HoopTacToe.Web
```

Open https://localhost:7154 and log in as a demo user (password: the one you seeded, or the one handed over with the
demo package). Health checks: `GET /health` (database and player data) and `GET /health/live` (process only).

### Demo data
`seed-demo` adds the users of the `DemoSeed` section in `appsettings.json` with a match history in every mode, so the
leaderboard shows several ranks (MVP, All-Star, Starter, Rookie). `player_one` and `player_two` have no matches, for
playing live, and `demo_admin` is an administrator. Running it again changes nothing. The script for the supervisor
demo is [docs/DEMO.md](docs/DEMO.md).

The offline package (RAD NFR-K2) is made with `python tools/demo_package.py pack` (writes `dist/demo-package/`,
git-ignored): `HoopTacToe.bak` is a backup of the database and `hooptactoe-dataset.zip` holds `data/raw`. The game
then needs no internet, except for the Easy mode photos (NBA.com and Wikimedia Commons); without them the grid shows
"Photo unavailable".

### Screenshots
`docs/screenshots/` holds every screen at desktop and phone size, made by `tools/screenshots` against a running server
with the demo data (it plays three matches as `player_one` and `player_two`, so restore the demo package afterwards):
`$env:DemoSeed__Password = '<demo password>'; dotnet run --project tools/screenshots`.

### Troubleshooting
| Problem | Fix |
|---|---|
| `docker compose up` fails: "Set MSSQL_SA_PASSWORD" | Create `.env` from `.env.example` (step 1). |
| The container stops right after starting | The SA password is too weak; set a stronger one in `.env` and run `docker compose down -v`, then step 2. |
| "Connection string 'HoopTacToe' is not configured" | Step 3; the app reads user-secrets only in Development (the `https` launch profile used by `dotnet run`). |
| `/health` reports `playerdata` unhealthy, or "The game has no player data yet" | Step 5 (restore or import). |
| "Invalid object name 'Bans'" after an update | `dotnet ef database update -p src/HoopTacToe.Persistence -s src/HoopTacToe.Web`. |
| Browser warns about the certificate | `dotnet dev-certs https --trust` (step 4), then restart the browser. |
| `git clone` fails with "Filename too long" (Windows) | Clone to a shorter path or run `git config --global core.longpaths true`. |
| Port 1433 or 7154 is already in use | Stop the other SQL Server or app, or change the port in `docker-compose.yml` / `launchSettings.json`. |

### Tests
```bash
dotnet build
dotnet test     # starts its own SQL Server containers, so Docker must be running
```

### API tests with Postman
`postman/collections/HoopTacToe API.postman_collection.json` tests the REST API (33 requests with test scripts):
registration and validation, sign-in, anti-forgery, profile, leaderboard, rules such as "player search only during a
Hard match", the admin role and account deletion. It needs the demo data (step 5) and a running app.
1. Import the collection and `postman/environments/HoopTacToe Local.postman_environment.json` (File → Import), or open
   the repository folder in Postman's Local View.
2. Select the **HoopTacToe Local** environment and set `demoPassword` to the demo users' password.
3. Settings → General: turn off *SSL certificate verification* (development certificate).
4. Run the whole collection in order (Run collection): every folder signs in as the user it needs; a run makes 5 of
   the 10 logins allowed per minute. Each run registers a throwaway user and deletes it again at the end.
The game itself runs over SignalR (`/hubs/match`) and is tested by `MatchHubTests` and the browser tests instead.

Open https://localhost:7154 for the web client (single-page app in `src/HoopTacToe.Web/wwwroot`, no build step).

REST API (cookie auth): `GET /api/auth/antiforgery` → send the token as `X-XSRF-TOKEN` on every POST/DELETE;
`POST /api/auth/register|login|logout`, `GET|DELETE /api/me`, `GET /api/profile/{userName}/matches?page=`,
`GET /api/leaderboard/{easy|medium|hard}?page=`, `GET /api/players/search?q=` (only during a Hard match),
`GET /api/match-photos/{matchId}/{row}/{col}` (Easy grid photos, match participants only). Real-time play: SignalR hub `/hubs/match`.

## NBA data
Source: Sumitro Datta, *NBA Stats (1947-present)* — <https://github.com/sumitrodatta/bball-reference-datasets>
(data from Basketball-Reference), pinned to commit `76a70b41ad1c13948f25c62c921ed822e5db7f0e` (2025-26 end of season).
`tools/download_dataset.py` saves these files from `Data/` into `data/raw/` (git-ignored):

| File | Used for |
|---|---|
| `Player Season Info.csv` | player–team–season rows (NBA/BAA only) → franchise stints, career years |
| `Player Career Info.csv` | player names |
| `All-Star Selections.csv` | All-Star flag |
| `Player Totals.csv` | career regular-season games |

`data/franchise_mapping.csv` maps the 74 Basketball-Reference team codes to the 30 current franchises.
`data/nba_person_map.csv` (committed) maps players to NBA.com person ids for headshot photos; rebuild it with
`pip install nba_api==1.12.0` and `python tools/build_person_map.py` (needs internet, ~2 minutes).
`data/commons_photos.csv` (committed) adds Wikimedia Commons photos with author and license for players without an
NBA headshot; rebuild it after the person map with `python tools/build_commons_photos.py` (standard library only, ~1 minute), then
`python tools/crop_portrait_photos.py` (needs `pip install opencv-python numpy pillow`, ~15 minutes the first time), which finds the
player's face in each photo and crops a square portrait around it into `src/HoopTacToe.Web/Portraits/` (served only through the match
photo proxy), writes `data/commons_portraits.csv` for the importer and lists photos without a usable face in
`data/commons_portraits_rejected.csv`. Re-import afterwards.
Commons photos must be shown with their attribution.
The background picture of the sign-in and menu screens (`wwwroot/img/stars.webp`) is a composite of six free-licensed
Commons photos of NBA stars; rebuild it with `pip install "rembg[cpu]" opencv-python pillow numpy` and
`python tools/build_hero_image.py` (first run downloads the ~1 GB segmentation model). Its credits are listed under "Background photos" on those screens (`js/credits.js`).

### Tests, coverage and load test (M8)
`dotnet test` runs everything (Docker must run). Browser tests need Chromium once:
`pwsh tests/HoopTacToe.Integration.Tests/bin/Debug/net10.0/playwright.ps1 install chromium` (otherwise they are skipped).
Coverage: `dotnet test --settings coverage.runsettings --results-directory TestResults`, then
`dotnet tool restore` and `dotnet reportgenerator -reports:"TestResults/**/*.cobertura.xml" -targetdir:TestResults/coverage`.
Load test against a running server (raise the login limit for the run):
`$env:RateLimiting__LoginPermitLimit='100000'; dotnet run -c Release --project src/HoopTacToe.Web`, then
`dotnet run -c Release --project tools/loadtest -- --matches 50 --mode Medium`. Results: [docs/TEST_REPORT.md](docs/TEST_REPORT.md).

### Password reset e-mails
Without a mail server the app writes the e-mails as `.eml` files to `src/HoopTacToe.Web/mail` (Development only). To send
real e-mails with Gmail, turn on 2-Step Verification, create an app password at https://myaccount.google.com/apppasswords
and store both values (never commit them):
`dotnet user-secrets set "Email:UserName" "<address>@gmail.com" --project src/HoopTacToe.Web` and
`dotnet user-secrets set "Email:Password" "<app password>" --project src/HoopTacToe.Web`.
The link in the e-mail uses `PasswordReset:PublicUrl` (default `https://localhost:7154`). When others play over another
address, e.g. a tunnel, set it before starting: `$env:PasswordReset__PublicUrl = 'https://<address>'`.

### Banning users
Admins find users on the Admin page and ban them: the account is deleted and its e-mail address cannot register again.
Outside Development set a secret key of at least 32 characters (`Accounts__BannedEmailKey`) and keep it: with another key
existing bans are no longer recognized.

### Current-season sync (M7)
Get a free key at balldontlie.io and store it (never commit it):
`dotnet user-secrets set "BallDontLie:ApiKey" "<key>" --project src/HoopTacToe.Web` (or the env variable `BallDontLie__ApiKey`).
`dotnet run --project src/HoopTacToe.Web -- check-balldontlie` shows the API's current team of a few players;
`-- sync` runs one sync; it also runs every day at 06:00 UTC. Fallback without a key: `pip install nba_api==1.12.0`,
`python tools/build_current_season.py`, then set `DataSync:Source` to `Csv`.
Make the first administrator with `dotnet run --project src/HoopTacToe.Web -- make-admin <userName>`; admins see an
Admin page in the web client (users, bans, run sync, sync logs).

## Repository layout
```
src/HoopTacToe.Domain          entities, enums, pure rules (references nothing)
src/HoopTacToe.Application     use cases, ports (interfaces), DTOs  → Domain
src/HoopTacToe.Infrastructure  external APIs, importers, clock      → Application, Domain
src/HoopTacToe.Persistence     EF Core, Identity, repositories      → Application, Domain
src/HoopTacToe.Web             ASP.NET Core host, SignalR, wwwroot  → all
tests/                         xUnit test projects (incl. architecture tests)
docs/                          spec, roadmap, decisions, RAD/SDD
data/                          small seed files (raw dataset is not committed)
tools/                         helper scripts
```

See `docs/PROJECT.md` for the specification and `docs/ROADMAP.md` for progress.
