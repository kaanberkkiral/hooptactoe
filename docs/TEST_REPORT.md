# HoopTacToe — Test report

Numbers for the thesis (test counts, coverage and performance measured again on 20 December 2026; load test from milestone M8, 27 October 2026). How to reproduce them is in the README
("Tests, coverage and load test"). CI repeats the test run and the coverage on every push and writes the coverage
summary to the job page.

## 1. Automated tests

| Project | Tests | What it covers |
|---|---|---|
| HoopTacToe.Domain.Tests | 35 | Board lines, win check, early draw, rank table |
| HoopTacToe.Application.Tests | 144 | Game rules: grid generation, options, answer validation (typos, namesakes, ambiguity), rating, match engine (timers, races, disconnects), matchmaking, accounts, sync matching, demo seed planning |
| HoopTacToe.Integration.Tests | 133 | SQL Server (Testcontainers): repositories, import, sync, REST API, SignalR hub with real clients, security headers, photo proxy, demo seed; real dataset checks; performance tests; non-functional requirement checks; 8 browser tests (Playwright, Chromium) |
| **Total** | **312** | all passing, none skipped (CI requires the dataset and the browser) |

The tests for the 28 non-functional requirements of the RAD (132 of these tests carry an NFR tag) and their results are listed in [NFR_TESTS.md](NFR_TESTS.md).

Game rules are plain C# with unit tests (RAD NFR-S4, SC-8); timer rules use a fake clock; the match engine is a pure
state machine, so races (two correct answers, answer vs. deadline) are tested step by step.

## 2. Code coverage

Measured on 20 December 2026 (`main` after password reset and bans). Microsoft Code Coverage (Cobertura) over all three test projects, the five production assemblies, EF migrations
excluded. The three performance tests run in a separate pass without the coverage instrumentation (it slows the timed code
down), so the coverage run holds 309 of the 312 tests.

| Assembly | Line coverage |
|---|---|
| HoopTacToe.Domain | 93.5 % |
| HoopTacToe.Application | 92.3 % |
| HoopTacToe.Infrastructure | 72.5 % |
| HoopTacToe.Persistence | 96.6 % |
| HoopTacToe.Web | 89.1 % |
| **Total** | **88.9 %** of 4,742 coverable lines; branch coverage 83.3 % (1,286 of 1,543); method coverage 96.1 % |

The lowest part, Infrastructure, is mostly the daily scheduler loops, the SMTP connection and the server commands run by hand
(`check-balldontlie`, `make-admin`); the game rules (Domain, Application) are above 90 %.
(End of M8, 27 October 2026, 248 tests: 89.1 % lines, 84.1 % branches.)

## 3. Performance requirements (RAD 3.3)

Measured by `PerformanceTests` on the real dataset (4,906 players, 435 franchise pairs), 200 runs each, on the
development machine (16 cores). The tests fail if a requirement is missed.

| Requirement | Measurement | Median | p95 | p99 | Target |
|---|---|---|---|---|---|
| NFR-P2 board generation | Easy grid | 4.5 ms | 7.5 ms | 8.6 ms | < 1 s |
| | Medium grid | 7.5 ms | 9.0 ms | 10.0 ms | < 1 s |
| | Hard grid | < 0.1 ms | < 0.1 ms | < 0.1 ms | < 1 s |
| NFR-P3 name resolution | Hard answer with a typo (full fuzzy scan) | 7.8 ms | 25.2 ms | 28.4 ms | < 100 ms |
| | Hard answer, exact name | < 0.1 ms | < 0.1 ms | < 0.1 ms | < 100 ms |
| | Suggestions while typing | 1.7 ms | 2.6 ms | 3.0 ms | < 100 ms |
| NFR-P1 server processing | One Hard answer in the match engine (validation + state change) | 2.4 ms | 3.5 ms | 4.5 ms | < 50 ms |

Measured on 20 December 2026, without the coverage instrumentation. With it switched on (first run that day) the typo
case took a median of 69.2 ms and a p95 of 114.1 ms and the test failed, so performance numbers are only taken from plain runs.

A length pre-filter before the fuzzy comparison (a Levenshtein ratio is at most 2·min/(a+b)) lowered the engine's
median for a typo answer from 17.7 ms to 3.8 ms without changing any result.

## 4. Load test (NFR-P1, NFR-P4)

`tools/loadtest`: 2·N simulated players register, sign in, join one queue and play N matches to the end over SignalR
(WebSockets) against the server in Release mode with SQL Server in Docker, all on the development machine.
Bots pick random cells and answer after 1–4 s (Medium: a random option; Hard: a name with a typo, so every answer
runs the full fuzzy scan). "Answer → result" is the time from sending an answer until the result arrives at the
answering player (AnswerRejected or CellClaimed) and, for claimed cells, at the opponent.

| Run | Players | Answers | Answer → result, answerer (median / p95 / p99 / max) | Answer → result, opponent (median / p95 / max) | Errors | Server CPU peak / RAM peak |
|---|---|---|---|---|---|---|
| 50 concurrent Medium matches | 100 | 714 | 0.9 / 1.7 / 2.8 / 32.9 ms | 1.0 / 2.5 / 14.0 ms | 0 | 60 % / 283 MB |
| 100 concurrent Medium matches | 200 | 1,309 | 1.0 / 1.9 / 3.1 / 26.2 ms | 1.1 / 1.9 / 4.0 ms | 0 | 34 % / 374 MB |
| 50 concurrent Hard matches (typo answers) | 100 | 554 | 10.8 / 18.2 / 47.4 / 269.3 ms | 12.6 / 44.6 / 44.6 ms | 0 | 5 % / 381 MB |

CPU is the share of all 16 cores; the peaks are short (match creation), the averages stayed under 3 %.
All matches ended normally (line, draw or early draw); no connection was lost and no call failed.
Queue → MatchFound took about 2 s in the Medium runs because 50–100 boards are created one after the other when all
bots join at the same moment; with players arriving at normal intervals a match starts at once (RAD: within 60 s).

Result: a single server handles twice the required 50 concurrent matches; the slowest answer result in any run
(269 ms) is still inside the 300 ms target, which is measured on the same machine, so network time is not included.

## 5. Manual and browser tests

- Playwright (CI): register with a validation error, log in, menu, leaderboard; two players start an Easy match,
  see the photos on all nine cells, pick, answer with the keyboard, one leaves → "YOU WIN" / "YOU LOSE".
- Manual play-through in the built-in browser against a bot (M6): Easy, Medium and Hard; page reload during a
  question (rejoin); opponent disconnect → 30 s pause → forfeit win; leaderboard, profile, account delete; phone width.
- Current-season sync against the real BALLDONTLIE API (M7): 7,513 source players, 4,681 matched, 208 stints and
  60 new players over two runs; second run idempotent.
