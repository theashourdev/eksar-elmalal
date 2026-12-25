# اكسر الملل: Architecture

This is the agreed blueprint for the game described in the SRS (`وثيقة-متطلبات-نظام-اكسر-الملل-srs.md`).
It records decisions and the reasons behind them. When a decision changes, change it here first.

**Status:** steps 1 to 3 of 7 are done. Pass & Play can be played from start to finish. See [Build order](#build-order).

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

Controllers and the hub only translate requests into calls to `GameService`. The room screen is one Razor page whose plain
JavaScript modules (`wwwroot/js`, no build step) draw whatever state the server sends. Every command returns the full
`SessionState`, so the client never works out game rules for itself.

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

URLs: `/new` to set up a game, `/r/{roomCode}` to play, and `/results/{publicId}` for the final card. The results link is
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

`Session` in the Domain project is the only place that changes a game. Each method checks the rules first and throws
`GameRuleException` with a `GameError`, leaving the game unchanged, when an action is not allowed. It is not thread safe,
so callers must run one command at a time per session.

| Direction | Messages |
|---|---|
| HTTP POST | Create and join. These set the cookie and need anti-forgery protection. |
| Client to hub | `Sync`, `StartGame`, `SubmitVote`, `Reveal`, `NextRound`, `KickPlayer` |
| Hub to client | `PlayerJoined`, `PlayerLeft`, `RoundStarted`, `VoteProgress`, `RoundRevealed`, `HostChanged`, `SessionFinished` |

- **Reconnecting:** every event carries a version number. After a refresh, a reconnect or a gap in versions, the client
  calls `Sync` and gets a full snapshot, including whether it has already voted.
- **Secrecy:** `VoteProgress` says who has voted, never what they chose. This applies to the host too.
- **No stuck rounds:** a round is revealed when every connected player has voted, or when the host forces it.
- **Host handover:** if the host is gone for 60 seconds, the next player becomes host. If the host leaves, it happens at once.
- **Leaving:** a player who leaves can return to the same seat from the same device. A kicked player cannot. If fewer than
  2 active players are left in a running game, it finishes with the results so far.
- **Pass & Play:** a privacy curtain sits between turns and opens only when pressed and held. A refresh, or switching to another
  app, always returns to the curtain with nothing selected. The group reveals together with a button, so the last voter does
  not see the result alone. It uses plain HTTP (`/api/rooms/{code}`), and the hub will call the same `GameService`.
- **Repeated taps:** commands name the round they are for, so a late or double tap cannot affect the next round.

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
- **Early reveals do not expose voters.** If an anonymous round closes with fewer than 4 votes, its counts are withheld and it
  does not count towards titles. Otherwise a host could reveal after one vote and see what that person chose.
- **Scores must not leak votes.** Points come only from correct guesses in مين يعرف التاني أكتر؟. Everything else earns
  titles based on votes *received*, never on what someone chose.
- **Titles:** نجم السهرة (most votes received), تحت الرادار (fewest), فاهم الكل (most correct guesses), كتاب مفتوح (easiest to
  guess) and صندوق أسرار (hardest to guess). Ties share a title. If everyone ties, nobody gets it.
- **Votes are final** once sent.
- **Joining mid-game** is allowed and takes effect from the next round.
- **Timer:** off by default, with an optional 30 seconds per round. Multi-Device only, because players sharing one phone take turns.
- **Boldness:** three levels. Level 3 is blocked on the server for عيلة, and for مخصص when it includes family. مكس allows it.

## Questions

```
Providers (Bank | Custom | JSON | AI later)
  → validate → normalize Arabic → deduplicate → filter → compose deck → save → play
```

- **One set of rules** (`QuestionRules`) applies to every source.
- **Duplicates** are found by a hash of the normalized text, which ignores tashkeel, punctuation and spelling variants
  such as أ/إ/آ.
- **The deck** takes questions added for this session first, then ones nobody in the room has seen, then the ones seen longest
  ago. It balances the types, avoids the same type twice in a row, gets bolder as it goes, and spreads كسر رتم cards evenly.
  If too few questions match, the game is shorter.
- **The bank** is `src/EksarElmalal.Infrastructure/Seeding/bank.ar-EG.json`. To change it, edit the file and restart. Seeding
  adds new questions, updates changed ones and retires removed ones. It never touches players' questions.
- **The bank file uses the import/export format**, so it is also the reference example for question packs.
- **`{player}`** is replaced with the subject's name. Word these questions without gendered verbs, because the game does not
  know the player's gender: «إيه الأكلة المفضلة عند {player}؟», not «{player} بيحب ياكل إيه؟».
- **Custom questions** are visible only to their creator and the session they are used in. They never enter the bank.
- **AI, later:** it will run while players wait in the lobby and fall back to the bank if it is slow or fails.

## Design

The look comes from خيامية, the appliqué cloth of Egyptian street tents. The cloth is the privacy curtain, and it appears
elsewhere only as a trim. Each question type owns one of its colours, so players can tell what they are playing at a glance.

| Type | Colour |
|---|---|
| مين فيكم؟ | Blue |
| مين يعرف التاني أكتر؟ | Red |
| مواقف واختيارات | Green |
| أه ولا لأ | Saffron |
| كسر رتم | White with the tent trim |

- **Fonts:** Rakkas for the logo, names and winners. Alexandria for everything people read. Both are open source and self-hosted.
- **Player text** always goes through `h()` in `dom.js`, which creates text nodes. Never use `innerHTML`.
- **Styles** live in one file, `site.css`, and there are no inline scripts or style attributes, which keeps the strict CSP possible.

## Performance

- SQL Server is the source of truth. Today each command loads its room and saves it. Step 4 keeps active rooms in memory, so a
  vote will cost one `INSERT` and one small broadcast.
- Commands run one at a time per room, which removes races between voting and revealing.
- The question bank is read once, when a game starts, so it is not cached. `HybridCache` fits here if that ever shows up in measurements.
- The design assumes one server. Running several would also need a SignalR backplane and room affinity.

## Configuration

The `Game` section of `appsettings.json` holds the limits: players, questions, icebreaker spacing, anonymity threshold, vote
time and room code length. The app refuses to start if a value is out of range.

## Security

| Threat | Defence |
|---|---|
| Impersonation | An encrypted, signed `HttpOnly` cookie holds only the visitor's public id. The server works out the player. |
| Lost or leaked cookie keys | The keys are in the `DataProtectionKeys` table, so restarts and deployments do not end games. They are not encrypted there, so treat database access as access to every visitor. |
| Finding other rooms | A room you are not in and a room that does not exist give the same answer |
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
- [x] **2. Game engine:** state machine, deck composer, scoring, all tested without a UI
- [x] **3. Pass & Play:** visitor cookie and the first playable screens
- [ ] **4. Multi-Device:** SignalR, reconnecting, host handover
- [ ] **5. Custom questions** and JSON import/export
- [ ] **6. Hardening:** CSP, rate limits, load test, cleanup job, hotspot option
- [ ] **7. AI question provider,** later
