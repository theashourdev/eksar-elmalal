# اكسر الملل: Architecture

This is the agreed blueprint for the game described in the SRS (`وثيقة-متطلبات-نظام-اكسر-الملل-srs.md`).
It records decisions and the reasons behind them. When a decision changes, change it here first.

**Status:** step 1 of 7 is done. See [Build order](#build-order).

## Running it

You need the .NET 10 SDK and SQL Server LocalDB. Run these from the repository root:

```
dotnet tool restore
dotnet run --project src/EksarElmalal.Web --launch-profile http
dotnet test
```

In development the app creates the `EksarElmalal` database, applies migrations and loads the question bank
on its first start. Tests create their own throwaway database and drop it afterwards.

## Solution layout

| Project | Holds | May depend on |
|---|---|---|
| `EksarElmalal.Domain` | Game rules, state machine, vote visibility, scoring | Nothing |
| `EksarElmalal.Contracts` | DTOs, hub events, question pack format. A mobile client can reuse it. | Nothing |
| `EksarElmalal.Application` | Use cases, question pipeline, interfaces | Domain, Contracts |
| `EksarElmalal.Infrastructure` | EF Core, caching, question providers, seeding, cleanup job | Application |
| `EksarElmalal.Web` | MVC views, `GameHub`, identity, rate limiting, headers | Infrastructure |

Controllers and the hub only translate requests. The room screen will be one Razor page whose plain JavaScript
modules draw whatever state the server sends.

## Ids in URLs

Database keys never leave the server. Anything a client can see uses one of these:

| Identifier | Example | Used for |
|---|---|---|
| Public id | `K7M2QX9WTB4H` | Results links, players and questions in payloads |
| Room code | 6 characters | Joining an active room |

- **Random, not a hash of the key.** Hashing or encoding a sequential key can be reversed, because an attacker can
  simply try 1, 2, 3 and so on. A public id is 12 random characters (60 bits), stored in its own unique column.
- **Easy to read aloud.** The letters I, L, O and U are not used, and lower case input is accepted.
- **Not a permission.** An unguessable id does not replace access checks. Every command still checks who is asking.
- **Enforced.** There is no `{id}` catch-all route, and a test fails if a contract exposes a non-string id.

Planned URLs: `/r/{roomCode}` to join and play, and `/results/{publicId}` for the final card. The results link is
meant to be shared, so that page only ever contains what players already saw at reveal.

## Database

| Table | Purpose | Key constraint |
|---|---|---|
| `Visitors` | Anonymous browser or device | Unique `PublicId` |
| `Sessions` | Settings, status, `HostSeat`, `RowVersion` | `RoomCode` unique among active sessions only |
| `Players` | Nickname, seat, `ControllerVisitorId` | Unique nickname and unique seat per session |
| `Questions` | Text, options, type, vibes, boldness, source | Unique content hash per owner |
| `Rounds` | The deck, with a copy of each question | Unique `(SessionId, RoundNo)` |
| `Votes` | Target player or option index, never both | Unique `(RoundId, VoterPlayerId)` |
| `SeenQuestions` | Avoids repeats across sessions | Key `(VisitorId, QuestionId)` |
| `SessionSummaries` | Final results kept after votes are deleted | Key `SessionId` |

- **Rounds copy their question**, so editing or deleting a question cannot change a past round.
- **The unique index on `Votes` is the last guard against double voting**, whatever the application code does.
- **`HostSeat` is a seat number, not a foreign key.** Handing over the host is then a single atomic update.
- **`ControllerVisitorId` is the device that acts for a player.** In Pass & Play one device controls everyone. The same
  column allows hybrid rooms, where one phone in a multi-device game plays for two people.

### Which SQL Server

The app only uses SQL Server 2019 features (compatibility level 150), so SQL Server 2019 or later and Azure SQL both work.

Development uses LocalDB. The `.\SQLEXPRESS` instance on the original development machine is SQL Server 2012, which is
out of support, so do not use it for this project.

## Game flow

```
Session: Lobby → InProgress → Finished
           └──────────┴─────→ Abandoned
Round:   Pending → Voting → Revealed
```

| Direction | Messages |
|---|---|
| HTTP POST | Create and join. These set the cookie and need anti-forgery protection. |
| Client to hub | `Sync`, `StartGame`, `SubmitVote`, `Reveal`, `NextRound`, `KickPlayer` |
| Hub to client | `PlayerJoined`, `PlayerLeft`, `RoundStarted`, `VoteProgress`, `RoundRevealed`, `HostChanged`, `SessionFinished` |

- **Reconnecting:** every event carries a version number. After a refresh, a reconnect or a gap in versions, the client
  calls `Sync` and gets a full snapshot, including whether it has already voted.
- **Secrecy:** `VoteProgress` says who has voted, never what they chose. This applies to the host too.
- **No stuck rounds:** a round is revealed when every connected player has voted, or when the host forces it.
- **Host handover:** if the host is gone for 60 seconds, the next player becomes host.
- **Pass & Play:** a privacy curtain sits between turns, and a refresh always returns to the curtain.

## Game rules

| Question type | How it plays | Votes at reveal |
|---|---|---|
| مين فيكم؟ | Vote for a player. Voting for yourself is allowed. | Counts only |
| مين يعرف التاني أكتر؟ | One player answers about themselves and the others guess. The subject rotates. | Names shown, needed for scoring |
| مواقف واختيارات | Pick one of 2 to 4 options | **Host option.** Counts only unless the host turns names on. |
| أه ولا لأ | Yes or no | Counts only |
| كسر رتم | A quick dare or prompt | No vote, no points |

- **The host option cannot expose past votes.** Visibility is decided when voting opens and is stored on the round.
  Changing the setting affects later rounds only, and players see the current policy before they vote.
- **Small groups get a warning.** With 2 voters, anyone can work out the other vote from the counts, and with 3 it is often
  possible. Below 4 voters the game still shows counts only, but tells players before voting that choices can be guessed.
- **Scores must not leak votes.** Points come only from correct guesses in مين يعرف التاني أكتر؟. Everything else earns
  titles based on votes *received*, never on what someone chose.
- **Votes are final** once sent.
- **Joining mid-game** is allowed and takes effect from the next round.
- **Timer:** off by default, with an optional 30 seconds.
- **Boldness:** three levels. Level 3 is blocked for عيلة on the server.

## Questions

```
Providers (Bank | Custom | JSON | AI later)
  → validate → normalize Arabic → deduplicate → filter → compose deck → save → play
```

- **One set of rules** (`QuestionRules`) applies to every source.
- **Duplicates** are found by a hash of the normalized text, which ignores tashkeel, punctuation and spelling variants
  such as أ/إ/آ.
- **The bank** is `src/EksarElmalal.Infrastructure/Seeding/bank.ar-EG.json`. To change it, edit the file and restart. Seeding
  adds new questions, updates changed ones and retires removed ones. It never touches players' questions.
- **The bank file uses the import/export format**, so it is also the reference example for question packs.
- **`{player}`** is replaced with the subject's name. Word these questions without gendered verbs, because the game does not
  know the player's gender: «إيه الأكلة المفضلة عند {player}؟», not «{player} بيحب ياكل إيه؟».
- **Custom questions** are visible only to their creator and the session they are used in. They never enter the bank.
- **AI, later:** it will run while players wait in the lobby and fall back to the bank if it is slow or fails.

## Performance

- SQL Server is the source of truth, and active rooms are also held in memory. A vote costs one `INSERT` and one small broadcast.
- Commands run one at a time per room, which removes races between voting and revealing.
- The question bank is cached with `HybridCache`, which can add Redis later.
- The design assumes one server. Running several would also need a SignalR backplane and room affinity.

## Security

| Threat | Defence |
|---|---|
| Impersonation | An encrypted, signed `HttpOnly` cookie holds only the visitor's public id. The server works out the player. |
| Acting for others | Each command checks that this visitor controls that player. Host commands also check the host seat. |
| Database keys in URLs | See [Ids in URLs](#ids-in-urls) |
| SQL injection | EF Core with parameters only |
| XSS | User text is inserted as text, never as HTML, with a strict CSP |
| CSRF | Anti-forgery tokens on forms, and an `Origin` check on hub connections |
| Flooding | ASP.NET Core rate limiting for HTTP, plus a hub filter, because the built-in limiter does not cover individual hub calls |
| Malicious imports | Size, count and length limits. Unknown fields or values reject the whole file. |

## Cleanup

An hourly background job. All limits will be configurable.

| Data | Rule |
|---|---|
| Idle lobby | Closed after 2 hours |
| Idle game | Closed after 6 hours |
| Individual votes | Deleted 24 hours after the session ends, summary kept |
| Session and summary | Deleted after 30 days |

## Hosting

**Hosted links are the main way to play.** One public HTTPS server, with players joining by link, QR code or room code.

| Setting | Development | Host |
|---|---|---|
| `ConnectionStrings:Game` | LocalDB | Set as the environment variable `ConnectionStrings__Game`. Never commit it. |
| `Database:MigrateOnStartup` | `true` | `false`. Apply the script below during deployment. |
| `Database:SeedOnStartup` | `true` | `true` |

```
dotnet ef migrations script --idempotent -p src/EksarElmalal.Infrastructure -s src/EksarElmalal.Web -o migrate.sql
dotnet publish src/EksarElmalal.Web -c Release
```

If the host does not offer the .NET 10 runtime, add `--self-contained -r win-x64` (or `linux-x64`) to the publish command.

**Windows hotspot is a secondary, advanced option**, for playing without internet. It will be off by default, behind its own
setting. It runs over plain HTTP, where `Secure` cookies do not work, so that setting is the only one allowed to relax
cookie security. All scripts and fonts are self-hosted, so the game itself works offline.

### Switching .NET version

No project file names a version. To move to another one, for example .NET 11, change these together:

1. `TargetFramework` in `Directory.Build.props`
2. `DotNetPackageVersion` in `Directory.Packages.props`
3. The SDK version in `global.json`
4. `dotnet-ef`, with `dotnet tool update dotnet-ef --version <same as 2>`

## Build order

- [x] **1. Foundation:** solution, database, public ids, seeded question bank
- [ ] **2. Game engine:** state machine, deck composer, scoring, all tested without a UI
- [ ] **3. Pass & Play:** visitor cookie and the first playable screens
- [ ] **4. Multi-Device:** SignalR, reconnecting, host handover
- [ ] **5. Custom questions** and JSON import/export
- [ ] **6. Hardening:** CSP, rate limits, load test, cleanup job, hotspot option
- [ ] **7. AI question provider,** later
