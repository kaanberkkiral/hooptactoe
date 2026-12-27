# HoopTacToe — Project specification (for implementation)

Status: requirements (RAD, 16 Oct 2026) and design (SDD, 30 Oct 2026) are done; see `docs/design/`.
Where this file and the RAD/mockups disagree, **this file wins** (rules were refined after the RAD).

## 1. Game in one paragraph
Two matched players see the same 3×3 board. Rows and columns are 6 different current NBA franchises. Each cell is a question:
"name a player who played for both the row team and the column team". Both players answer the same question **at the same time**;
the **first correct answer received by the server** claims the cell with that player's mark (X/O). First to complete a row,
column or diagonal wins. Three difficulty modes, each with its own matchmaking queue and its own rating.

## 2. Modes
| Mode | Board shows | Answer input | Valid answers | Time | Wrong answer |
|---|---|---|---|---|---|
| Easy | every cell shows its target player's photo on the grid from the start; the question shows only names | 4 options (names) | exactly 1 among options | 10 s | player locked for this question; if **both** are wrong, both unlocked and may try again |
| Medium | no photo | 5 options | exactly 1 among options | 10 s | same as Easy |
| Hard | no photo | free text with suggestions (FuzzySharp) | **any** player who played for both | 20 s | 2 s submit penalty; player can keep typing/searching but cannot submit |

- Easy: players guess who is in the photo and pick the full name, so they learn well-known players' names. The photo is never shown with the name before the cell is resolved; afterwards the cell shows the mark and the name.
- Easy targets: only **well-known** players (≥1 All-Star selection — NBA or ABA, replaced selections count — OR ≥500 career NBA/BAA regular-season games) **with a photo**.
- Medium/Hard: no well-known filter (Medium target may be any valid player; still prefer players with ≥1 season to avoid junk).
- Distractor options must NOT be valid for the cell (ideally played for exactly one of the two teams, to make them plausible). They never share a name with a valid player, all options have distinct names, and in **Easy** the distractors are well-known players too (no photo needed).
- Every cell of a generated grid has at least `MinCandidatesPerCell` (default **3**) valid answers; in Easy these must be well-known players with a photo.
- Hard answers: the **full name** is required; accents, punctuation, case and word order are ignored and small typos are accepted (the name with the fewest typing mistakes, at most `NameMaxTypos`, default 2, and one in names under ten letters; a missing, extra or wrong letter and two swapped letters are one mistake each). Namesakes count as one name (correct if any of them played for both teams).
  **Ambiguous** answers get **no penalty** (the client asks for a more specific name): two names are equally close, the text is only part of a name (e.g. a surname alone), or it is empty.
- The same NBA player may be the answer for several cells.
- All durations, option counts, penalty and rating values are configuration (`GameOptions`, `RatingOptions`).

## 3. Match flow (server state machine)
`Queued → Matched → Countdown(5 s) → CoinFlip → Picking → QuestionOpen → (CellClaimed | CellNeutral) → Picking … → Finished | Abandoned | Cancelled`
1. Matchmaking per mode; pair players with closest rating (widen the window with wait time: ±50 at the start, +50 every 15 s, no upper limit; a pair fits when the difference is within the wider window of the two, the longer-waiting player first). On pairing assign X/O randomly, generate + persist the board, send `MatchFound`.
2. 5 s countdown, then **coin flip** decided on the server: client animation shows a coin with each player's name and mark at low opacity, spins, lands on the winner → winner is the first **picker**. The first pick request follows after `CoinFlipSeconds` (3 s) for the animation.
3. **Picking:** the picker has 5 s to choose an unresolved cell; otherwise a random unresolved cell opens.
4. **QuestionOpen:** both answer simultaneously (rules in §2). Inputs are processed strictly in server receive order.
5. Resolution: claimed → the **claimer** picks next. Neutral (timeout) → the player who did **not** pick the previous cell picks next.
6. After each resolution: win check (8 lines), then **early draw** (neither player can still complete any line; a line is still possible for a mark if none of its cells is owned by the opponent — neutral cells block both).
7. Disconnect: 30 s grace (pause new questions; on reconnect send full `StateSync`). An open question runs to its deadline (the other player can still answer); a pending pick waits. After 30 s or explicit leave → forfeit, opponent wins — also before the first question (countdown, coin flip). Both gone → Abandoned, no rating change. A user counts as disconnected when their last connection (tab) closes. When the server stops, running matches are cancelled (no rating change) and both players get MatchFinished; matches left Running by a crash are marked Cancelled at start-up.
8. Finished: persist cells, attempts, result and rating changes in **one transaction**, idempotent (status Running→Finished guard).

## 4. Rating and ranks (per mode)
- Start at **800**. Win **+20**, draw **+5** (¼ of a win), loss **−15** — but a loss costs points **only when rating > 1000**, and once a player has reached 1000 (`FloorReached`) the rating never goes below 1000.
  - Below 1000 and never reached it: loss = 0 change. Reaching ≥1000 sets FloorReached = true permanently.
- Ranks, 50 points per star:
  - Rookie 1★ 800–849, 2★ 850–899, 3★ 900–949, 4★ 950–999
  - Starter 1000–1249, All-Star 1250–1499, All-NBA 1500–1749, MVP 1750–1999, Hall of Fame 2000–2249 (each 1★–5★)
  - GOAT 2250+ (no stars). Higher ranks get flashier badges (CSS/SVG, made by us).
- Elo was considered; fixed points for now. Keep `IRatingService` swappable.

## 5. NBA data
**Source:** "NBA Stats (1947-present)" by Sumitro Datta — GitHub `sumitrodatta/bball-reference-datasets` (also on Kaggle), Basketball-Reference based. Cite it in the thesis.
- Main file: `Player Season Info.csv` (columns incl. season, lg, player, player_id, age, team, pos, experience). One row per player-season-team.
  - Keep `lg` ∈ {NBA, BAA}; drop ABA. Regular season only. Skip aggregate rows `2TM`, `3TM`, `4TM`, `5TM`, `TOT`.
- Also used: `Player Career Info.csv` (career span), `All-Star Selections.csv` (IsAllStar), `Player Totals.csv` (games → CareerGames).
- Raw CSVs go to `data/raw/` (git-ignored). Importer: `IDatasetImporter` in Infrastructure, run by a CLI flag/command (e.g. `dotnet run --project src/HoopTacToe.Web -- import data/raw`). Idempotent upserts.
- **Franchises:** `data/franchise_mapping.csv` maps Basketball-Reference team abbreviations (74 codes) to the 30 current franchises; rows with empty franchise_code are defunct teams → ignore those stints. Seed `Teams` (30) and `TeamAliases` from it.
- `PlayerTeams` = one row per (player, franchise) with first/last season. Validation question: "has rows for both franchises?"
- **Photos:** NBA CDN headshot `https://cdn.nba.com/headshots/nba/latest/1040x760/{nbaPersonId}.png`. Map BbrefId → NBA person id by normalized name; resolve duplicates with career years. Do it with a one-off script in `tools/` (Python `nba_api` static players list works offline-ish; ~93 % unique name matches in our test) that writes `data/nba_person_map.csv`, which the importer reads. Players without a CDN headshot fall back to a **Wikimedia Commons** photo: Wikidata links the Basketball-Reference id (P2685) to an image (P18); `tools/build_commons_photos.py` writes `data/commons_photos.csv` with a thumbnail URL, author, license and file page (only CC BY, CC BY-SA, CC0, public domain). `tools/crop_portrait_photos.py` then finds the player's face (two OpenCV face detectors and an eye check must agree) and crops a square head-and-shoulders portrait into `src/HoopTacToe.Web/Portraits/{bbrefId}.webp`, listed in `data/commons_portraits.csv` (source `portrait:{file}`, license marked "cropped"), which the importer reads; the match photo proxy serves these files, never as static files. Photos without one clear, sharp face are left out, so those players have no photo. The NBA CDN photo always wins. Commons photos must be shown with their attribution (author, license, link to the file page). Players with neither photo are never Easy targets.
  The client never gets the real photo address (Commons file names and NBA ids reveal the player): grid photos are served by the server at `/api/match-photos/{matchId}/{row}/{col}` to the two players of the running match; the Commons file page link is sent only after the cell is resolved.
- Sanity checks (write tests): LeBron James → CLE, MIA, LAL; Gary Payton → OKC (as SEA), MIL, LAL, BOS, MIA; Kevin Garnett → MIN, BOS, BKN (as BRK). Expected: ~1,241 well-known players; all 435 franchise pairs have ≥3 well-known candidates.
- **Current season:** BALLDONTLIE API (free key; verify current-team data on day one). Fallback: `nba_api` CommonAllPlayers run locally to produce a CSV. Sync runs daily (`DataSyncHostedService`) or by admin; one transaction; writes `SyncLogs`; rebuilds the in-memory index.
  - Source by `DataSync:Source`: `BallDontLie` (key in `BallDontLie:ApiKey`, user-secrets/env; free tier 5 requests/min, all players ever, ~55 pages) or `Csv` (`tools/build_current_season.py` → `data/current_season.csv`, this season's rosters with NBA.com person ids).
  - Matching (anything uncertain is skipped and logged, because a wrong stint makes a wrong answer valid): NBA.com person id → the id a previous sync gave a new player → exact normalized name among players active last season or this one (or a unique name overall); several candidates → skipped; a close spelling (fuzzy ≥ 90) of a known name → skipped.
  - From an all-time list (BALLDONTLIE free) only players active last season or this one get a stint, and only for a franchise they have not played for; new players only if drafted in the last two drafts. From a current-roster list every row renews the stint and any newcomer is added.
  - New players get a synthetic id (`bdl-{id}` / `nba-{personId}`), are not well known and have no photo (never Easy targets, valid in Medium/Hard). Seasons use the season end year; a season starts in August.
  - Daily at `DataSync:DailyAtUtc` (06:00 UTC); one sync at a time; running matches keep their snapshot. Server commands: `check-balldontlie`, `sync`, `make-admin <userName>` (the first admin is made on the server, never through the web).
- At start-up Application loads into memory: player→franchise set, normalized names (for fuzzy search), valid franchise pairs (+ well-known counts) for fast grid generation.

## 6. Data model (EF Core, code-first; all entities : BaseEntity {Id, CreatedAt, UpdatedAt, DeletedAt?} except AppUser : IdentityUser<int>)
- AppUser (IsActive) + Identity roles (`Admin` role, no separate Admins table)
- Teams (Code UK, Name, Abbreviation) · TeamAliases (TeamId, BbrefCode, HistoricalName, FromSeason, ToSeason)
- Players (BbrefId UK, NbaPersonId?, FullName, NormalizedName, PhotoUrl?, PhotoAuthor?, PhotoLicense?, PhotoLicenseUrl?, PhotoSourceUrl? (Commons attribution), FromYear, ToYear, CareerGames, IsAllStar, IsWellKnown)
- PlayerTeams (PlayerId, TeamId, FromSeason, ToSeason; UK PlayerId+TeamId)
- Matches (Mode, Status, EndReason?, FirstPickerParticipantId?, StartedAt, EndedAt?)
- MatchParticipants (MatchId, UserId, Mark, Result?, RatingBefore, RatingAfter?)
- BoardTeams (MatchId, TeamId, Axis Row/Column, Position 0–2)
- Cells (MatchId, Row, Col, State, TargetPlayerId?, PickedByParticipantId?, ClaimedByParticipantId?, OpenOrder?, OpenedAt?, ResolvedAt?; UK MatchId+Row+Col)
- QuestionOptions (CellId, PlayerId, OptionKey A–E, IsCorrect)
- AnswerAttempts (CellId, ParticipantId, SelectedPlayerId?, SubmittedText?, ReceivedAt, Outcome)
- Ratings (UserId, Mode, Points, Wins, Draws, Losses, FloorReached; UK UserId+Mode)
- SyncLogs (StartedAt, FinishedAt?, Trigger, Status, PlayersUpdated, StintsAdded, Error?)
- Bans (UserId, UserName, EmailHash UK (HMAC, never the address), Reason?, BannedByUserId)
- Enums stored as tinyint. Soft-delete global filter on DeletedAt.

## 7. Real-time engine
- `IMatchRegistry` (singleton) holds `MatchSession`s. Each session has a `System.Threading.Channels` queue; **all** inputs for that match (hub calls, timer callbacks) are posted there and processed one at a time → no locks inside a match, deterministic ordering.
- Every question has a sequence number; inputs for an old question are ignored. Timers use `IClock` (fake in tests).
- Matchmaking: one queue per mode in `MatchmakingService`, guarded by a lock; enqueue/cancel/pair are atomic.

### SignalR `MatchHub` (`/hubs/match`, [Authorize]; user identity from the connection, never from parameters)
Client → server: `JoinQueue(mode)`, `CancelQueue()`, `PickCell(matchId, questionSeq, row, col)`, `SubmitAnswer(matchId, questionSeq, answer)` (answer = option key A–E, or the typed name in Hard), `LeaveMatch(matchId)`, `Rejoin(matchId)`
Server → client: `QueueStatus(waitSeconds)`, `MatchFound(matchState)` (board with Easy grid photos, timer lengths), `CoinFlip(firstPickerUserId)`, `PickRequested(pickerUserId, questionSeq, deadline)`,
`QuestionOpened(questionSeq, cell, options (key + name), deadline)`, `AnswerRejected(reason: wrong|ambiguous|locked|penalty|late)`, `PenaltyStarted(until)`, `PlayersUnlocked()`,
`CellClaimed(cell, mark, claimedByUserName, answer)`, `CellNeutral(cell, answer?)` (Easy/Medium reveal the target), `OpponentDisconnected(graceSeconds)`, `OpponentReconnected()`, `StateSync(matchState)`,
`MatchFinished(result, winningLine?, oldRating, newRating, rank)`
Hub calls return whether the input was accepted for processing (`JoinQueue` returns Queued / AlreadyQueued / InMatch / NoPlayerData / ServerBusy); invalid moves are ignored by the server. Hub calls are rate limited per connection.

### REST
`POST /api/auth/register` · `POST /api/auth/login` · `POST /api/auth/logout` · `GET|DELETE /api/me` · `GET /api/profile/{username}` (ratings and ranks, no e-mail) · `GET /api/profile/{username}/matches?page=` ·
`GET /api/leaderboard/{mode}?page=` · `GET /api/players/search?q=` (Hard mode suggestions; only for a player in a running Hard match) ·
`POST /api/auth/password/forgot` (always 202) · `POST /api/auth/password/open` (link token → form token) · `POST /api/auth/password/reset` ·
`GET /api/admin/users?q=&page=` · `GET|POST /api/admin/bans` (Admin role) · `POST /api/admin/sync` · `GET /api/admin/sync-logs` (Admin role) · `GET /health`

## 8. Security
Identity (PBKDF2 hashes, password ≥ 8 — length is the only password rule, lockout 5 tries / 5 min), cookie HttpOnly + Secure + SameSite=Strict, HTTPS + HSTS,
[Authorize] everywhere except register/login/password reset/health, rate limiting on login, password reset and hub calls, server-side validation, no secrets in git,
only username/e-mail/password hash stored (KVKK). Account delete anonymizes match history.
- Every response carries Content-Security-Policy (only own scripts/styles/images/connections, no inline scripts, no framing), X-Content-Type-Options, X-Frame-Options, Referrer-Policy and Permissions-Policy. Unexpected errors return a ProblemDetails with a trace id and no stack trace outside Development; production logs are JSON.
- User names: 3–20 characters, letters, digits, `_ . -`, unique ignoring case; `deleted-…` is reserved. Login with user name or e-mail; wrong credentials get one generic message.
- Anti-forgery: every POST/PUT/PATCH/DELETE needs header `X-XSRF-TOKEN` with the token from `GET /api/auth/antiforgery` (fetch again after login/logout — the token is bound to the user).
- Account delete: name becomes `deleted-{id}`, e-mail and password hash cleared, account inactive and locked, ratings deleted; others' history shows "Deleted player".
- Forgotten password: the user enters the e-mail address and gets a link by e-mail. The link works for 300 s; opening it starts another 300 s to save the new password (typed twice). Both times are configuration (`PasswordReset`). The answer never says whether an address has an account. Tokens are encrypted, bound to user, step and security stamp, and stop working after one successful reset, which also lifts a lockout and ends all sessions. The link address is configured (`PasswordReset:PublicUrl`), never taken from the request.
- Ban (Admin): a running match is forfeited, the account is deleted like an account delete, and its e-mail address can never register again. Only a keyed hash (HMAC-SHA256, secret `Accounts:BannedEmailKey`) of the address is kept, so it cannot be read back and a ban cannot be undone. Administrators cannot be banned.
- Account delete and ban during a match: the match ends as a forfeit first, so the opponent gets the win.
- Leaderboard lists only players with at least one finished match in that mode (order: points, wins, user name) plus the caller's own position.

## 9. Web client (wwwroot, vanilla JS + `@microsoft/signalr` client)
Screens (see `docs/design/hooptactoe_mockups.html` for look & feel — dark navy theme, orange accent, X blue / O orange):
login, register, forgot password, new password (from the e-mailed link), main menu (mode select + ratings/ranks), matchmaking (timer, cancel), match (countdown, **coin flip**, board with team logos/abbreviations,
picker indicator + 5 s pick timer, question panel per mode, timers, penalty state), result (old→new rating, rank badge), leaderboard (tab per mode), profile/history, admin (users and bans, data sync).
Mockups predate: coin flip, winner-picks-next, Hard penalty, rank names, 800 start rating, Easy photos on every cell → follow this spec. Marks differ by shape and color; options selectable with keys A–E (or 1–5).
Single-page client in `src/HoopTacToe.Web/wwwroot` (hash routes, ES modules, no build step; `lib/signalr` is the vendored @microsoft/signalr 10.0.11). User text is inserted as text, never HTML. Teams are shown as abbreviation + name (no logos). UI language: English. `GET /api/me` returns `activeMatchId`, so a reloaded page rejoins its match.

## 10. Non-functional targets
50 concurrent matches on one server; answer round-trip < 300 ms on LAN; game works if BALLDONTLIE is down; runs on Windows or Linux; README setup < 15 min.

## 11. Team ownership
- Kaan Berk Kıral implements the whole system (all milestones M0–M9), including the backend tasks originally assigned to Mert (Domain, Persistence, data import, grid generation, answer validation, win checks), plus web client, SignalR, rating/ranks, tests and documents.
- Mert Volkan: project documents and reviews (no implementation milestones assigned).

## 12. Course deadlines
Implementation weeks 7–12 (Nov – mid Dec 2026) · demo to supervisor in week 13 · thesis + source code **2 Jan 2027** · presentation + poster 8 Jan 2027.
