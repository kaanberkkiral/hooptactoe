# HoopTacToe — demo script

About 10 minutes for the supervisor demo (week 13) and the final presentation. One laptop runs the server and
player 1; a second browser window (or a phone on the same network, see below) is player 2.

## Before the demo (the day before and 15 minutes before)
1. `docker compose up -d sqlserver`, then reset the data:
   `python tools/demo_package.py restore dist/demo-package/HoopTacToe.bak` (rehearsal matches are gone again).
2. `dotnet run -c Release --project src/HoopTacToe.Web --launch-profile https`; check https://localhost:7154/health
   shows `Healthy`.
3. Window 1 (normal): log in as `player_one`. Window 2 (private/incognito, so the cookies are separate): log in as
   `player_two`. Both have rating 800 in every mode, so they are matched at once.
4. Check the internet connection for the Easy photos. Without internet, play Medium and Hard; Easy shows
   "Photo unavailable" in place of each photo.
5. Keep [docs/TEST_REPORT.md](TEST_REPORT.md) and the GitHub Actions summary open for the testing questions.

Demo users (password handed over with the demo package): `buzzerbeater` (Medium MVP), `fadeaway` (All-Star),
`pickandroll` (Starter), `rookie_rex`, `benchwarmer`, `courtside` (Rookies), `player_one`, `player_two` (no matches),
`demo_admin` (administrator).

## Script
| Time | What to show | Say |
|---|---|---|
| 0:00 | Register page: submit a short password and a taken user name (`buzzerbeater`) | Server-side validation, errors next to each field (UC-01). |
| 0:45 | Menu in window 1: the three mode cards | Easy = photos + 4 options, Medium = 5 options, Hard = typed name. |
| 1:15 | Both windows: Easy → Find Match | Matchmaking by rating; the window widens by 50 every 15 s. |
| 1:45 | Countdown, coin flip, the picker chooses a cell | The server decides everything: timers, coin, first correct answer. |
| 2:15 | Answer one question right in one window and wrong in the other | A wrong answer locks you out; the first correct answer claims the cell. Photo credits for Commons pictures. |
| 3:15 | Leave this match from window 2 (Leave match → confirm) | Leaving is a forfeit: result screen with the rating change and the rank. |
| 3:45 | Both windows: Hard → Find Match; type a fitting player with a small typo (e.g. "Lebron Jams" for a LAL × CLE cell) | Fuzzy matching accepts small typos; suggestions while typing; any valid player counts; a wrong answer costs 2 s. |
| 5:00 | Close window 2's tab during the match (keep the private window open) and open https://localhost:7154 again within 30 s | Window 1 shows "Waiting for player_two to reconnect…"; the match continues where it was. |
| 6:00 | Play on to a line or an early draw | Early draw when nobody can still make a line. |
| 7:00 | Leaderboard (Medium tab), then a profile (`buzzerbeater`) | Ranks from the rating, 50 points per star; match history with rating changes. |
| 8:00 | Log in as `demo_admin` → Admin | Current-season sync from BALLDONTLIE (daily at 06:00 UTC), its log; e.g. LeBron James → PHI. Do not start a sync live: the free API tier needs about 17 minutes. |
| 8:45 | https://localhost:7154/health | Health checks for the database and the player data. |
| 9:00 | TEST_REPORT.md / GitHub Actions | Unit, integration and browser tests in CI, coverage, load test with 100 concurrent matches. |

## A phone as player 2
Kestrel listens on localhost only. To use a phone on the same Wi-Fi, run the server with
`--urls "https://0.0.0.0:7154"` and open `https://<laptop IP>:7154` on the phone; the phone will warn about the
development certificate, which is acceptable for a demo. A second browser window is the safer choice.

## If something goes wrong
| Problem | Fix |
|---|---|
| A player stays on "Searching for an opponent…" | Cancel and Find Match again in both windows; both must pick the same mode. |
| Photos do not load | Internet is down or the photo host is slow: continue with Medium/Hard. |
| "This match is over" after a reload | The match ended while the page was away (more than 30 s = forfeit); start a new one. |
| Wrong data after rehearsals | Stop the server, restore the demo package (step 1), start again. |
