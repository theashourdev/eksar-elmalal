# اكسر الملل: Architecture

This is the agreed blueprint for the game described in the SRS (`وثيقة-متطلبات-نظام-اكسر-الملل-srs.md`).
It records decisions and the reasons behind them. When a decision changes, change it here first.
[FEATURES.md](FEATURES.md) goes through each feature: what it does, how it works, and which files to open.

**Status:** steps 1 to 6 of 7 are done. Both modes can be played from start to finish, with the built-in questions or your own. See [Build order](#build-order).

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
| `EksarElmalal.Application` | Use cases, question sources and pipeline, interfaces | Domain, Contracts |
| `EksarElmalal.Infrastructure` | EF Core, seeding, cleanup job | Application |
| `EksarElmalal.Web` | MVC views, `GameHub`, identity, security | Infrastructure |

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

URLs: `/new` to set up a game, `/r/{roomCode}` to play, `/questions` for your own questions, and `/results/{publicId}` for the final card. The results link is
meant to be shared, so that page only ever contains what players already saw at reveal.

## Database

| Table | Purpose | Key constraint |
|---|---|---|
| `Visitors` | Anonymous browser or device | Unique `PublicId` |
| `Sessions` | Settings, status, `HostSeat`, question mix and added question ids, `RowVersion` | `RoomCode` unique among active sessions only |
| `Players` | Nickname, seat, `ControllerVisitorId` | Unique nickname and unique seat per session |
| `Questions` | Text, options, type, vibes, boldness, source | Unique content hash per owner |
| `Rounds` | The deck, with a copy of each question | Unique `(SessionId, RoundNo)` |
| `Votes` | Target player or option index, never both | Unique `(RoundId, VoterPlayerId)` |
| `SeenQuestions` | Avoids repeats across sessions | Key `(VisitorId, QuestionId)` |
| `SessionSummaries` | The final card, saved when the game ends. The results page reads only this. | Key `SessionId` |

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
| HTTP POST | Every action, in both modes: create, join, add a question, start, vote, reveal, next, settings, remove, end |
| Hub to client | `State` with the whole room after any change, and `Removed` when a device no longer belongs to it |

**The hub takes no commands.** The first design sent votes and host actions through it. Keeping them on the HTTP API means one
command path for both modes, where validation, authorization and anti-forgery already work, and it leaves nothing on the hub to
flood. Votes still reach every phone in milliseconds (see [Performance](#performance)).

- **Reconnecting:** every push is a complete snapshot with an increasing version, and the hub sends one on each connect. A client
  that missed something is correct again after the next message, and ignores anything older than what it has.
- **Other clients** must send a SignalR ping every 5 seconds, as `live.js` does. The server drops a phone after 15 silent seconds, and
  the .NET client's default ping is exactly that long.
- **Secrecy:** the state says who has voted, never what they chose. It is the same for everyone in the room, host included.
- **No stuck rounds:** a round is revealed when every connected player has voted, or when the host forces it.
- **Connection status:** `RoomRegistry` tracks live connections in memory. A drop shorter than 8 seconds counts as connected. After a
  server restart, devices reconnect and fill it again.
- **Things that happen without a command:** `RoomMonitor` checks twice a second for a finished countdown, a changed connection or
  an absent host.
- **Redrawing:** updates arrive while people are choosing. `room.js` gives each screen a key made of everything it shows and
  redraws only when the key changes. When you add something to a screen, add it to the key.
- **Host handover:** if the host is gone for 60 seconds, the next player becomes host. If the host leaves, it happens at once.
- **Leaving:** a player who leaves can return to the same seat from the same device. A kicked player cannot. If fewer than
  2 active players are left in a running game, it finishes with the results so far.
- **Pass & Play:** a privacy curtain sits between turns and opens only when pressed and held. A refresh, or switching to another
  app, always returns to the curtain with nothing selected. The group reveals together with a button, so the last voter does
  not see the result alone.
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
Written, imported or generated → tidy and validate (QuestionDraft) → save
Sources (bank | host's own | added in the room | AI later) → DeckBuilder → DeckComposer → rounds
```

- **One set of rules** (`QuestionRules`) applies to every source. A `Question` can only be made from a `QuestionDraft`, which
  cannot exist unless it passed them.
- **To add a source**, implement `IQuestionSourceProvider` and register it in `InfrastructureSetup`. Filtering, duplicates,
  repeats, balance and order then work the same for its questions.
- **Duplicates** are found by a hash of the normalized text, which ignores tashkeel, punctuation and spelling variants
  such as أ/إ/آ.
- **The deck** takes questions added in the room first, then the host's own up to half of what is left, then ones nobody in the
  room has seen, then the ones seen longest ago. It balances the types, avoids the same type twice in a row, gets bolder as it
  goes, and spreads كسر رتم cards evenly. If too few questions match, the game is shorter.
- **The bank** is `src/EksarElmalal.Infrastructure/Seeding/bank.ar-EG.json`. To change it, edit the file and restart. Seeding
  adds new questions, updates changed ones and retires removed ones. It never touches players' questions.
- **The bank file uses the import/export format**, so it is also the reference example for question packs.
- **`{player}`** is replaced with the subject's name. People can type `{الاسم}` instead. Word these
  questions without gendered verbs, because the game does not know the player's gender: «إيه الأكلة المفضلة عند {player}؟», not «{player} بيحب ياكل إيه؟».
- **Own questions** (`/questions`) are listed only for their creator and never enter the bank. They belong to the visitor cookie, so
  clearing the browser loses them unless they were exported. People who have some choose at setup between the bank, their own or
  both. The choice stays with whoever created the room, so a later host's questions never appear uninvited.
- **Adding a question in a room** is open to every player, before or during the game. During the game it replaces a random round
  nobody has seen, and only makes the game longer when no such round is left. Opened rounds never change. The room sees how many
  were added, not what they say. The question takes the session's vibes and boldness and is also kept in the writer's own list.
- **Import and export** use the same JSON format as the bank. An import adds everything or nothing, names the first question that is
  wrong, and skips questions the person already has. `wwwroot/samples/questions.example.json` is the example people download.
- **AI, later:** it will run while players wait in the lobby and fall back to the bank if it is slow or fails.

## Design

An evening on a Cairo rooftop, lettered like an old Egyptian film poster. The home page is the sunset over the rooftops, the sky behind the
game gets darker with every question, and the final card is a film poster with نجم السهرة in top billing.

- **The cloth means "hidden".** خيامية, the appliqué cloth of Egyptian street tents, is the curtain between two players and covers the votes
  until the reveal. A strip of it marks كسر رتم, and an error page shows it torn. Do not use it as plain decoration.
- **Stitches mean "chosen".** A dashed line sewn inside the edge marks what a player picked, and the patches that name a type.
- **Each question type owns a colour and a shape**, so it can be recognized at a glance, also by someone who cannot tell the colours apart:

  | Type | Colour | Shape |
  |---|---|---|
  | مين فيكم؟ | Sky blue | A person in a star |
  | مين يعرف التاني أكتر؟ | Coral | An eye |
  | مواقف واختيارات | Mint | Four diamonds |
  | أه ولا لأ | Amber | Two halves |
  | كسر رتم | Lilac | A bolt |

- **Text on a colour is always ink** (`--night`). Every accent is bright enough for that, with a contrast of at least 6:1.
- **Fonts:** Marhey for the logo, names and winners, Alexandria for everything people read, Martian Mono for room codes, seconds and counts. All
  are open source and self-hosted, so the CSP needs no outside address.
- **Player text** always goes through `h()` in `dom.js`, which creates text nodes. Never use `innerHTML`.
- **Styles** live in one file, `site.css`, and there are no inline scripts or style attributes, which keeps the strict CSP possible. Values that
  change while playing, such as the time left, are set from scripts as CSS variables.
- **Never let anything make the page wider than the phone.** It moves the buttons out of reach. To paint past an edge, use a shadow or a border image.
- **Motion** is short and answers something: a player arriving, the bars and winner at the reveal, a button waiting for its reply, the curtain. Nobody
  ever waits for an animation to read a result. It is all off for people who ask
  their device for less motion.

## Performance

- SQL Server is the source of truth, and each command loads its room and saves it. Keeping active rooms in memory was planned but
  is not needed at the measured speed, and it would add a second copy of the truth to keep correct.
- Measured on one 4-core laptop that also ran the database and the simulated phones, with a Release build and no network delay.
  Everyone votes within 4 seconds of seeing a question. The time is from sending a vote until every phone in the room has it:

  | Load | Median | 95% within | Slowest |
  |---|---|---|---|
  | 1 room, 10 phones | 12 ms | 30 ms | 30 ms |
  | 30 rooms, 240 phones | 8 ms | 25 ms | 42 ms |
  | 100 rooms, 800 phones | 15 ms | 102 ms | 364 ms |

  None of these runs had a failed request or a dropped connection. When the same 30 rooms all voted within 0.4 seconds, the
  laptop was saturated and the median rose to 429 ms.
- **Measure again on the real host**, where the database is a network hop away. Raise the per-address limits there for the test
  (`RateLimits__AddressCreationsPerTenMinutes`, `RateLimits__AddressBurst` and `RateLimits__AddressRequestsPerSecond`), because
  every simulated phone has the same address:

  ```
  dotnet run -c Release --project tests/EksarElmalal.LoadTest -- https://your-site 30 8
  ```

- Commands run one at a time per room, which removes races between voting and revealing.
- The question bank is read once, when a game starts, so it is not cached. `HybridCache` fits here if that ever shows up in measurements.
- The design assumes one server. Running several would also need a SignalR backplane and room affinity.

## Configuration

Everything is in `appsettings.json`, and any value can be set with an environment variable such as `Game__MaxPlayers`. The app refuses
to start if a value is out of range.

| Section | Holds |
|---|---|
| `Game` | Limits on players, questions and room codes, the anonymity threshold, vote time |
| `RateLimits` | How much one visitor and one address may do |
| `Cleanup` | How long data is kept |
| `Proxy` | Which reverse proxies to believe |
| `Hotspot` | Playing on a local network without internet |

## Security

| Threat | Defence |
|---|---|
| Impersonation | An encrypted, signed `HttpOnly` cookie holds only the visitor's public id. The server works out the player. |
| Lost or leaked cookie keys | The keys are in the `DataProtectionKeys` table, so restarts and deployments do not end games. They are not encrypted there, so treat database access as access to every visitor. |
| Finding other rooms | A one-phone room looks the same as one that does not exist. Anyone with the code of a multi-device room can see the host's nickname and ask to join, so guessing is limited: 60 wrong codes in 10 minutes from one address, at about one in a million that a given guess finds one of 1,000 open rooms. Right codes never count. |
| Staying after removal | A removed device is cut off from pushes at once, and cannot rejoin |
| Acting for others | Each command checks that this visitor controls that player. Host commands also check the host seat. |
| Database keys in URLs | See [Ids in URLs](#ids-in-urls) |
| SQL injection | EF Core with parameters only |
| XSS | User text is inserted as text, never as HTML. A strict CSP allows only our own files, with no inline script or style. |
| CSRF | Anti-forgery tokens on forms and API calls. The hub only sends, and the `SameSite=Lax` cookie keeps other sites from opening it. |
| Flooding | Rate limits per visitor and per address on every request except static files, a separate one for anything that creates data, and at most 10 live connections per visitor. The hub accepts no calls. |
| Faked addresses | `X-Forwarded-For` is believed only from the proxies listed in `Proxy:Trusted` |
| Oversized requests | 64 KB for any request, 4 KB for game commands and 4 MB for an import, refused before they are read |
| Other sites and search engines | The site cannot be framed, room codes are not sent as referrers, and only the home page may be indexed |
| Malicious imports | 2 MB, 500 questions per person, and length limits. Unknown fields or values reject the whole file. |
| Misleading text | Invisible and direction-changing characters are removed from names and questions |
| Reaching someone else's questions | Every query for own questions includes the owner from the cookie. A stranger's id behaves like a missing one. |

## Cleanup

`DataCleanup` runs a minute after the start and then every hour. The `Cleanup` section sets the limits.

| Data | Rule |
|---|---|
| Idle lobby | Closed after 2 hours |
| Idle game | Closed after 6 hours, without a final card |
| Individual votes | Deleted 24 hours after the game ends. The final card stays. |
| Session, players, rounds and final card | Deleted after 30 days |
| Visitors and their own questions | Deleted 200 days after their cookie was last renewed. The cookie lasts 180, so nobody could still reach them. |

## Hosting

**Hosted links are the main way to play.** One public HTTPS server, with players joining by link, QR code or room code.

| Setting | Development | Host |
|---|---|---|
| `ConnectionStrings:Game` | LocalDB | Set as the environment variable `ConnectionStrings__Game`. Never commit it. |
| `Database:MigrateOnStartup` | `true` | `false`. Apply the script below during deployment. |
| `Database:SeedOnStartup` | `true` | `true` |
| `Proxy:Trusted` | Empty | The address or range of the reverse proxy, if there is one, for example `Proxy__Trusted__0=10.0.0.0/8` |
| `AllowedHosts` | `*` | Your domain |

```
dotnet ef migrations script --idempotent -p src/EksarElmalal.Infrastructure -s src/EksarElmalal.Web -o migrate.sql
dotnet publish src/EksarElmalal.Web -c Release
```

**Check the proxy setting after the first deployment.** Without it, every player behind a proxy shares one rate limit and QR codes can
start with `http`. The log warns once if it sees a forwarded address it does not trust. IIS on its own needs no setting. On platforms that
do not publish their proxy's address, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` instead, but only if the app cannot be reached
except through the proxy.

If the host does not offer the .NET 10 runtime, add `--self-contained -r win-x64` (or `linux-x64`) to the publish command.

### Playing on a hotspot, without internet

A secondary, advanced option. Turn on the laptop's hotspot, or put the laptop and the phones on the same Wi-Fi, and run:

```
dotnet run --project src/EksarElmalal.Web --launch-profile hotspot
```

The log shows the address to open. Windows may ask to allow the app through the firewall: accept for private networks. Opening
`localhost` on the laptop goes to that same address, so the QR code works on the phones. If it picks the wrong network, set
`Hotspot__Address`.

- **It allows plain HTTP**, because there is no certificate for a local address. In return it refuses anyone outside the local
  network. Never turn it on for a public site.
- **Some conveniences need HTTPS**, so sharing by button and keeping the screen awake are missing. The code and QR still work.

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
- [x] **4. Multi-Device:** SignalR, reconnecting, host handover
- [x] **5. Custom questions** and JSON import/export
- [x] **6. Hardening:** CSP, rate limits, load test, cleanup job, hotspot option
- [ ] **7. AI question provider,** later
