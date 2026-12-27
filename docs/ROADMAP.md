# Roadmap

Legend: `[ ]` todo · `[~]` in progress · `[x]` done. This file is updated at the end of every work session.
Target: feature-complete by **mid December 2026** (demo in week 13), polish + thesis until 2 Jan 2027.

## Done (before implementation)
- [x] Proposal + Gantt chart (2 Oct)
- [x] RAD with UML diagrams and UI mockups (16 Oct) — `docs/design/RAD_*.pdf`, mockups HTML
- [x] Game rules, rating/rank scheme, data source and architecture decided (20 Oct) — see DECISIONS.md
- [x] Franchise mapping file (`data/franchise_mapping.csv`)
- [x] SDD with Onion architecture, component/deployment/ER diagrams (26 Oct, due 30 Oct) — `docs/design/SDD_*.pdf`

## M0 — Repository skeleton  (week of 26 Oct)
- [x] `git init`, `.gitignore` (VisualStudio + `data/raw/` + `docs/.docs_index.sqlite`), `.editorconfig`, `global.json` (installed LTS SDK), `README.md`
- [x] Solution `HoopTacToe.sln` with 5 src projects (Domain, Application, Infrastructure, Persistence, Web) and correct project references (Onion)
- [x] Test projects: `HoopTacToe.Domain.Tests`, `HoopTacToe.Application.Tests`, `HoopTacToe.Integration.Tests`
- [x] `Directory.Build.props` (nullable, implicit usings, warnings as errors for src) + `Directory.Packages.props` (central package versions)
- [x] `AddApplication / AddInfrastructure / AddPersistence` extension stubs, Program.cs wiring, `/health` endpoint
- [x] Architecture test: Domain/Application must not reference outer projects or EF/ASP.NET (simple reflection test or NetArchTest)
- [x] `docker-compose.yml` with SQL Server 2022 for development; connection string via user-secrets
- [x] GitHub Actions: build + test on push (only if the user has a GitHub repo — ask) — `.github/workflows/ci.yml`, green on m0-skeleton
- [x] `dotnet build` and `dotnet test` green

## M1 — Domain + Persistence
- [x] BaseEntity, entities and enums from PROJECT.md §6; AppUser : IdentityUser<int>
- [x] DbContext, Fluent configurations, indexes/unique keys, soft-delete filter, audit timestamps (SaveChanges interceptor)
- [x] Identity setup + Admin role seed; repositories + UnitOfWork implementing Application ports
- [x] Initial migration; DB created from docker SQL Server
- [x] Repository integration tests (SQL Server container or LocalDB)

## M2 — NBA data import
- [x] Download dataset to `data/raw/` (document the exact files/URLs in README)
- [x] `tools/` script → `data/nba_person_map.csv` (BbrefId → NBA person id)
- [x] `IDatasetImporter` (CSV): filters (NBA/BAA, regular season, skip nTM/TOT), franchise mapping, PlayerTeams aggregation, CareerGames, IsAllStar, IsWellKnown, PhotoUrl
- [x] Import command; idempotent re-run
- [x] Data tests: LeBron/Payton/Garnett stints; ~1,241 well-known players; all 435 pairs ≥3 well-known candidates
- [x] In-memory `PlayerIndex` (player→franchises, normalized names, valid pairs) loaded at start-up

## M3 — Game core (pure, unit-tested)
- [x] `BoardLines` (8 lines), win check, early-draw check
- [x] `IGridGenerator` per mode (6 distinct franchises, every cell solvable; Easy: well-known + photo target) — note: 1,029 well-known players have a photo (NBA CDN + Wikimedia Commons); weakest pair NOP–UTA has 3 Easy candidates (use `PlayerIndex.FranchisePair.WellKnownWithPhotoCount`); show Commons attribution with the photo (M5/M6)
- [x] `IOptionBuilder` (1 correct + distractors not valid for the cell)
- [x] `IAnswerValidator` + `INameMatcher` (FuzzySharp; normalize accents/punctuation; ambiguity handling)
- [x] `IRatingService` (+20/+5/−15, 1000 threshold, floor) and `RankTable` — also set `Rating.FloorReached` (not done by `RatingRepository.ApplyResultAsync` in M1)
- [x] Options classes bound from appsettings

## M4 — Accounts and REST
- [x] Register/login/logout with Identity cookie; lockout; validation
- [x] `/api/me`, profile + match history, leaderboard per mode, player search (Hard)
- [x] Ratings rows created per mode at registration (800)
- [x] Integration tests with WebApplicationFactory

## M5 — Real-time match engine
- [x] MatchmakingService (per-mode queues, rating window widening)
- [x] MatchRegistry + MatchSession (channel loop, state machine, timers via IClock)
- [x] Countdown, server coin flip, picking (5 s / random), question open, simultaneous answers, lock/unlock, Hard penalty, neutral cells, picker rules
- [x] Win/early draw, persistence of results + rating in one transaction (idempotent) — `RatingChange` (points + FloorReached) stored via `RatingUpdate`
- [x] Disconnect grace 30 s, Rejoin/StateSync, forfeit, abandoned
- [x] MatchHub with authorization checks and rate limiting
- [x] Restrict `GET /api/players/search` to users in a running Hard match (open to any signed-in user since M4)
- [x] Engine unit tests with fake clock (races: two correct answers, answer vs deadline)

## M6 — Web client
- [x] Shared CSS theme from mockups; layout + navigation
- [x] Login / register / main menu / matchmaking screens
- [x] Match screen: board, countdown, coin-flip animation, pick timer, Easy/Medium/Hard question panels, keyboard A–E, penalty UI, reconnect banner
- [x] Result screen with rating delta + rank badge; leaderboard; profile/history
- [x] Rank badges (CSS/SVG), responsive check

## M7 — Current-season sync + admin
- [x] BALLDONTLIE client (key check day one) with retry/rate-limit; fallback CSV path
- [x] IDataSyncService + DataSyncHostedService (daily) + SyncLogs; index swap
- [x] Admin page/endpoints: run sync, view logs

## M8 — Hardening and tests
- [x] Security headers, HSTS, anti-forgery where needed, global exception handler, structured logging
- [x] Start-up recovery (Running → Cancelled), graceful shutdown
- [x] Load test: 50 concurrent simulated matches (SignalR client script)
- [x] Test report numbers for the thesis (coverage, test counts)

## M9 — Demo and delivery
- [x] Demo seed (users with various ranks), demo script
- [x] README install guide (< 15 min), screenshots for thesis/poster
- [x] Tag `v1.0`

## Session log
<!-- Append one line per session: date — what was done — what is next -->
- 2026-10-26 — M0: repo + git (main, m0-skeleton), .NET 10 solution with 5 Onion projects + 3 test projects, CPM, DI stubs, /health + /health/live, architecture tests, docker SQL Server 2022 + user-secrets, CI workflow; build + 14 tests green — next: push to GitHub (confirm CI), then M1 Domain + Persistence
- 2026-10-26 — M0 merged to main. M1: Domain entities/enums, Application ports + IClock, EF Core DbContext with Fluent configs, soft-delete filter, audit interceptor, Identity core + Admin role seed, repositories + UnitOfWork, InitialCreate migration applied to docker DB, 15 Testcontainers repository tests; Microsoft packages bumped to 10.0.14 (Pkcs CVE pin); 30 tests green — next: M2 NBA data import
- 2026-10-26 — M1 merged to main; SDK 10.0.403. M2: dataset download script (pinned commit), nba_api person map with photo check (99.4 % matched, 1,776 with photo), NameNormalizer, CSV importer + `import` command (4,906 players, 13,215 stints, 1,241 well known, idempotent), PlayerIndex loaded at start-up + /health player-data check; 57 tests green, CI downloads the dataset — next: M3 game core
- 2026-10-27 — M2 pushed, CI green (57 tests, none skipped). Added Wikimedia Commons as second photo source (tools/build_commons_photos.py, attribution columns + migration CommonsPhotoAttribution): 3,174 players with photo, 1,029 well known; 59 tests green — next: merge M2, then M3 game core
- 2026-10-27 — M2 merged to main. M3: BoardLines (8 lines, early draw) + RankTable in Domain; GameOptions/RatingOptions bound and validated at start-up; RatingService (+20/+5/−15, 1000 threshold and floor, FloorReached); GridGenerator (6 franchises, ≥3 candidates per cell, Easy well-known + photo); OptionBuilder; AnswerValidator + FuzzySharp INameMatcher (typos, namesakes, ambiguity without penalty); 136 tests green incl. 300 real-data grids — next: M4 accounts and REST
- 2026-10-27 — M3 merged to main. M4: Identity cookie auth (HttpOnly/Secure/Strict, 401/403 instead of redirects), anti-forgery header filter, login rate limit + lockout, register (field errors, 3 ratings at 800 in one transaction), /api/me + delete (anonymize), match history, leaderboard (≥1 match, own position), Hard player search; HTTPS launch profile default; 169 tests green — next: M5 real-time match engine
- 2026-10-27 — M4 merged to main. M5: pure MatchEngine state machine + MatchSession channel loop (timers as tokened inputs), MatchRegistry, MatchmakingService (±50, +50/15 s), MatchFactory/MatchResultService (one transaction, idempotent, FloorReached), start-up recovery, typed MatchHub (connection tracking, rate limit), player search gated to Hard matches; 200 tests green incl. two real SignalR clients — next: M6 web client
- 2026-10-27 — M5 merged to main. M6: SPA web client (theme from mockups, login/register/menu/queue/match/result/leaderboard/profile, coin flip, Hard suggestions, keyboard A–E, rank badges), Easy photos on every grid cell through a server photo proxy (no name leak), activeMatchId rejoin, timer lengths in MatchState, vendored SignalR 10.0.11; played Easy/Medium/Hard vs a bot in the browser, mobile width checked; 203 tests green — next: M7 current-season sync + admin
- 2026-10-27 — M6 merged to main. M7: BALLDONTLIE client (5/min spacing, 3 retries) + nba_api CSV fallback, RosterMatcher (skip anything uncertain), DataSyncService (one transaction, SyncLogs, index reload), daily 06:00 UTC, admin endpoints + page, make-admin / check-balldontlie / sync commands; key check done (all 5 checked players on their current team, LeBron → PHI confirmed by the user); real sync: 207 stints, 60 new 2026 draftees, rerun idempotent; Jr./III suffix matching fix; 225 tests green — next: M8 hardening and tests
- 2026-10-27 — M7 merged to main. M8: security headers (CSP), ProblemDetails errors, JSON logs in production, graceful shutdown cancels matches, public profile endpoint, NFR-P1..P3 performance tests (+ fuzzy length pre-filter), load test tool (50/100 Medium, 50 Hard matches: 0 errors, answer results ≤ 269 ms), 2 Playwright browser tests in CI, Microsoft Code Coverage + ReportGenerator, docs/TEST_REPORT.md; 237 tests green, 89.1 % line coverage — next: M9 demo and delivery
- 2026-10-28 — M8 merged to main. M9: seed-demo command (9 demo users, 156 matches through the real match/rating services: Medium MVP, All-Star, Starter, Rookies), dev DB cleaned of test users, offline demo package (tools/demo_package.py: DB backup + dataset zip in dist/), "Photo unavailable" placeholder, Playwright screenshot tool + 27 screenshots, queue/match-found race fixed, phone board headers, README install guide (fresh clone ~2 min with cached downloads), docs/DEMO.md; 248 tests (one performance test exceeded its limit once in the full local run under load, passes alone) — next: tag v1.0
- 2026-10-28 — M9 merged to main and tagged v1.0 (all milestones M0–M9 done).
- 2026-12-02 — Postman API tests merged to main. NFR tests: all 28 RAD non-functional requirements mapped in docs/NFR_TESTS.md; new browser tests for U1–U5, integration tests for R2, S2, S3, I1, I2, L1 and endpoint access, NFR tags on existing tests; rules line on the match screen (NFR-U2); load test 50 Medium matches, 0 errors; 267 tests green
- 2026-12-13 — Frontend polish: background picture of six NBA stars (Commons cut-outs, tools/build_hero_image.py, credits on screen) on the sign-in screens and menu; mode colours/icons, leaderboard medals, profile result bars, queue ball spinner, win confetti, sticky top bar; 8 browser tests green
- 2026-12-13 — Background cut-outs redone with rembg (BiRefNet) for clean heads and edges; picture also on leaderboard and profile; 27 screenshots in docs/screenshots refreshed; 8 browser tests green
- 2026-12-13 — Arena stage behind the players (spotlights, parquet floor with court lines); screenshots refreshed again; 8 browser tests green
- 2026-12-13 — Easy shows cropped face portraits for Commons photos (631 of 1,454; 760 Easy candidates, every pair ≥ 3); rating points (win/draw/loss) on the Play screen
- 2026-12-17 — Forgot password (e-mailed link, Gmail SMTP) and admin user list with bans (branch account-recovery-and-bans): migration AddBans, admin page with users and bans; 312 tests (Domain 35, Application 144, Integration 133)
