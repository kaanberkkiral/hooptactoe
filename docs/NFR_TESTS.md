# HoopTacToe — Non-functional requirement tests

How each non-functional requirement of the RAD (section 3.3, 28 requirements) is verified, which tests do it and the
result. Automated tests carry the xUnit trait `Category = NFR-<id>`, so one requirement or all of them can be run on
their own (Docker must run for the Integration tests; browser tests need Chromium once, see the README):

```bash
dotnet test --filter "Category=NFR-P1"          # one requirement
dotnet test --filter "Category~NFR"             # every tagged NFR test
dotnet test --filter "Category~NFR-U"           # a group (usability)
```

Method: **A** automated test (unit, integration against SQL Server, or browser with Playwright),
**M** measured by hand with a tool, **R** review of the code or the process.

| NFR | Requirement (short) | Method | How it is verified | Tests | Result |
|---|---|---|---|---|---|
| **U1** | Match search in at most two clicks from the main menu | A (browser) | A signed-in player clicks a mode card and "Find Match" and is on the matchmaking screen (the default mode needs only the second click) | `UsabilityTests.MatchSearch_StartsWithAtMostTwoClicksFromTheMainMenu` | Pass |
| **U2** | Rules, remaining time and both marks always visible in a match | A (browser) | During a question both players see the rules line of the mode, the timer and both marks; Easy, Medium and Hard each show their own rules and times from the configuration | `UsabilityTests.MatchScreen_ShowsRulesTimeAndMarks_AndTakesKeyboardAnswers`, `UsabilityTests.MatchScreen_ShowsTheRulesOfItsOwnMode` (Easy, Hard) | Pass |
| **U3** | X and O differ in shape, not only colour | A (browser) | The marks are the letters X and O and have different colours | `UsabilityTests.MatchScreen_ShowsRulesTimeAndMarks_AndTakesKeyboardAnswers` | Pass |
| **U4** | Usable on desktop and on phones from 360 px | A (browser) | Menu, leaderboard, profile and a running match at 360 × 740 px are not wider than the window (no sideways scrolling); the other player uses a desktop window | `UsabilityTests.Screens_FitA360PixelPhoneWithoutSidewaysScrolling`, `UsabilityTests.MatchScreen_ShowsRulesTimeAndMarks_AndTakesKeyboardAnswers` | Pass |
| **U5** | Options selectable by mouse/touch and keys A–E | A (browser) | Every option shows its key A–E; answering with the keyboard (A, B) is accepted | `UsabilityTests.MatchScreen_ShowsRulesTimeAndMarks_AndTakesKeyboardAnswers`, `BrowserTests.TwoPlayers_StartAnEasyMatch_AnswerAndFinish` | Pass |
| **R1** | Server is authoritative (timers, validation, order, board) | A (unit, integration) | The match engine decides timers, first correct answer, lock-outs and the board with a fake clock; a client cannot act in another player's match | `MatchEngineTests` (19), `MatchHubTests.Hub_RequiresSignIn_AndRejectsOtherPlayersMatches`, `NonFunctionalTests.OpenQuestions_NeverCarryTheAnswer` | Pass |
| **R2** | The correct answer is never sent before a question resolves | A (integration) | Board and open question contain no correct flag, no player id and no player name (Hard sends no options at all); Easy photos come only through the photo proxy | `NonFunctionalTests.OpenQuestions_NeverCarryTheAnswer`, `MatchHubTests.TwoPlayers_AreMatched_PlayAQuestion_AndTheLeaverLoses` | Pass |
| **R3** | Return to the same match within 30 s after a reload or drop | A (integration) | A player's connection closes, the opponent is told "30 s", the player reconnects, rejoins and gets the full state | `MatchHubTests.Disconnecting_StartsTheGracePeriod_AndRejoinSyncsTheState` | Pass |
| **R4** | A failing NBA API does not stop gameplay | A (integration) | A failing source is retried three times, logged, and the old data stays in use | `DataSyncTests.AFailingSource_IsLogged_AndChangesNothing`, `BallDontLieClientTests.GivesUp_AfterThreeRetries` | Pass |
| **R5** | Rating updated exactly once per match | A (integration) | Saving the same result twice changes the ratings once | `MatchPersistenceTests.Create_StoresTheBoard_AndSave_WritesResultAndRatingsOnce`, `MatchRepositoryTests.SaveResult_WritesResultOnce_AndRatingsAreAppliedOnce` | Pass |
| **P1** | Answer result < 300 ms to both players; server processing < 50 ms | A (performance) + M (load test) | Engine processing of a Hard answer on the real dataset (200 runs); in the load test the time from an answer to the result at both players | `PerformanceTests.ServerSideAnswerProcessing_TakesLessThan50Milliseconds`; `tools/loadtest` | Pass: engine median 4–5 ms, p95 ≤ 7.2 ms; load test answer → result median 0.9 ms, max 32 ms |
| **P2** | Board generation < 1 s | A (performance) | 200 boards per mode on the real dataset | `PerformanceTests.BoardGeneration_TakesLessThanOneSecond` | Pass: p99 ≤ 23 ms |
| **P3** | Name resolution < 100 ms over all names | A (performance) | Typo answer with a full fuzzy scan, and name suggestions, over all 4,906 players | `PerformanceTests.NameResolution_TakesLessThan100Milliseconds` | Pass: typo p95 ≤ 31 ms, suggestions p95 ≤ 6.3 ms |
| **P4** | 50 concurrent matches (100 players) on one server | M (load test) | `tools/loadtest` plays 50 real Medium matches over SignalR against the running server (Release build) | `dotnet run -c Release --project tools/loadtest -- --matches 50 --mode Medium` | Pass (2026-12-02): 100 players, 50 matches, 0 errors, CPU peak 63 %, RAM peak 313 MB; earlier runs: 100 Medium and 50 Hard matches, 0 errors ([TEST_REPORT.md](TEST_REPORT.md)) |
| **S1** | Onion architecture, dependencies point inward | A (architecture) | Project references and type dependencies of every layer (NetArchTest) | `ArchitectureTests` (7) | Pass |
| **S2** | NBA data source only through an interface | A (integration) | `INbaDataProvider` lives in Application; configuration picks BALLDONTLIE or the CSV source; Application does not reference Infrastructure | `ImplementationTests.TheNbaDataSource_IsOneInterface_WhoseImplementationComesFromConfiguration`, `CsvRosterProviderTests.ReadsTheNbaApiCsv_AsACurrentRoster` | Pass |
| **S3** | Times, option counts and rating values are configuration | A (integration, unit) | Changing `Game:Medium:AnswerSeconds` and `OptionCount` changes the match; rating points come from options | `NonFunctionalTests.TimesAndOptionCounts_ComeFromConfiguration`, `RatingServiceTests.Values_ComeFromOptions` | Pass |
| **S4** | Game rules covered by automated unit tests | A (unit) | Board lines, ranks, grid generation, answer validation, rating, match engine: no database or network | Domain.Tests (35), Application.Tests (144) | Pass |
| **I1** | C#, ASP.NET Core on the current LTS .NET | A | Every production assembly targets .NET 10 (LTS) | `ImplementationTests.EveryProject_TargetsDotNet10_TheCurrentLts` | Pass |
| **I2** | SignalR for real time; EF Core with SQL Server | A | The match hub is a SignalR hub; Persistence uses the EF Core SQL Server provider; integration tests run against SQL Server | `ImplementationTests.RealTimePlay_UsesSignalR_AndDataAccess_UsesEfCoreWithSqlServer` | Pass |
| **I3** | HTML, CSS, JavaScript client served as static files | A (integration) | The web client and the SignalR library are served by the app without sign-in | `MatchHubTests.TheWebClient_IsServedWithoutSignIn` | Pass |
| **I4** | Shared Git repository; changes reviewed before merge | R | Repository on GitHub, a branch per milestone merged into `main`, CI on every push; the review by the other team member is a team process and is not tested | — | Process |
| **E1** | NBA data over HTTPS/JSON from a free API with career history | A (integration) | The BALLDONTLIE client reads every page and sends the key (fake HTTP server); career history comes from the imported dataset | `BallDontLieClientTests` | Pass |
| **E2** | REST API and a SignalR hub between browser and server | A (integration) | Register, sign in, profile and sign out over REST; a match over the hub with real SignalR clients | `AuthApiTests.Register_Login_Me_Logout`, `MatchHubTests.TwoPlayers_AreMatched_PlayAQuestion_AndTheLeaverLoses`, `NonFunctionalTests.OnlySignInRegistrationAndHealth_AreOpenWithoutSigningIn` | Pass |
| **E3** | Respect the external API's rate limits | A (integration) | Requests are spaced to the free tier (5 per minute) and 429 answers are retried | `BallDontLieClientTests` | Pass |
| **K1** | One web application with migrations, short README install | A + M | Migrations create the schema; the import is idempotent; a fresh clone was installed from the README in about 2 minutes (downloads cached) | `DbContextTests.Migration_SeedsAdminRole`, `DatasetImportTests.Import_IsIdempotent`; README "Install" | Pass |
| **K2** | Source, migrations and a sample data set for an offline demo | M | `tools/demo_package.py pack` makes a database backup and a dataset zip; `restore` was used before every demo and test run | `python tools/demo_package.py pack` / `restore` | Pass |
| **L1** | Only user name, e-mail and password hash; account deletion (KVKK) | A (integration) | The user row holds the e-mail and a password hash, never the password; public profiles show no e-mail; a deleted account is anonymized and cannot sign in; every other endpoint needs sign-in | `NonFunctionalTests.OnlyUserNameEmailAndAPasswordHash_AreStored`, `NonFunctionalTests.OnlySignInRegistrationAndHealth_AreOpenWithoutSigningIn`, `AuthApiTests.DeleteAccount_SignsOutAndBlocksLogin`, `HardeningTests.PublicProfile_ShowsRatingsButNoEmail` | Pass |

## Summary
- 28 requirements: 24 verified by automated tests (P1 also by the load test), 3 measured with tools (P4 load test,
  K1 install, K2 demo package), 1 a process requirement (I4).
- NFR-U2 needed a change: the match screen now shows the rules of its mode under the board (see DECISIONS.md, 2026-12-02).
- Test run of 2026-12-02: all 267 tests pass (Domain 35, Application 125, Integration 107, none skipped); 132 of them carry an NFR tag (Domain 34, Application 50, Integration 48).
- Test run of 2026-12-20: all 312 tests pass (Domain 35, Application 144, Integration 133, none skipped; the 3 performance tests in a separate run without coverage).

## Showing it in a presentation
1. `dotnet test --filter "Category~NFR"`: every NFR test (Docker running).
2. One requirement, e.g. `dotnet test --filter "Category=NFR-R2"` (the answer is never sent) or `"Category=NFR-U4"` (phone width).
3. Without Docker: `dotnet test tests/HoopTacToe.Domain.Tests --filter "Category~NFR"`,
   `dotnet test tests/HoopTacToe.Application.Tests --filter "Category~NFR"` (S4, R1) and `dotnet test tests/HoopTacToe.Integration.Tests --filter "FullyQualifiedName~ImplementationTests|FullyQualifiedName~ArchitectureTests"`
   (I1, I2, S1, S2).
4. P4: start the server with a raised login limit and run the load test (README, "Tests, coverage and load test").
